using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;

namespace GpuiKit.Extensions;

/// <summary>Contract for compiled plugins: one public class implementing this, found in the plugin assembly.</summary>
public interface IGkExtension
{
    /// <summary>Called once when the extension is loaded.</summary>
    void Activate(ExtensionContext context);

    /// <summary>Called before unload; release anything that would keep the plugin's types alive.</summary>
    void Deactivate();
}

/// <summary>An extension manifest (<c>extension.json</c>). Unknown fields are ignored.</summary>
public sealed class ExtensionManifest
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";

    [JsonPropertyName("name")] public string? Name { get; init; }

    [JsonPropertyName("version")] public string Version { get; init; } = "0.0.0";

    /// <summary>"script" (a .csx entry) or "assembly" (a .dll entry implementing <see cref="IGkExtension"/>).</summary>
    [JsonPropertyName("kind")] public string Kind { get; init; } = "script";

    [JsonPropertyName("entry")] public string Entry { get; init; } = "";

    /// <summary>Capabilities requested; the host decides what to grant.</summary>
    [JsonPropertyName("capabilities")] public List<string> Capabilities { get; init; } = new();

    public static ExtensionManifest Parse(string json)
    {
        var m = JsonSerializer.Deserialize<ExtensionManifest>(json) ?? throw new JsonException("Empty manifest.");
        if (string.IsNullOrWhiteSpace(m.Id)) throw new JsonException("Manifest 'id' is required.");
        if (string.IsNullOrWhiteSpace(m.Entry)) throw new JsonException("Manifest 'entry' is required.");
        if (m.Kind is not ("script" or "assembly")) throw new JsonException($"Manifest 'kind' must be 'script' or 'assembly', got '{m.Kind}'.");
        var unknown = m.Capabilities.Where(c => !CapabilityNames.All.Contains(c)).ToList();
        if (unknown.Count > 0) throw new JsonException($"Unknown capabilities: {string.Join(", ", unknown)}.");
        return m;
    }
}

/// <summary>Globals visible to a .csx script as top-level identifiers.</summary>
public sealed class ScriptGlobals
{
    public ScriptGlobals(ExtensionContext context) => Context = context;

    public ExtensionContext Context { get; }

    public IHostApi Host => Context.Host;

    public IFileSystemCapability? Fs => Context.FileSystem;

    public IClipboardCapability? Clipboard => Context.Clipboard;

    public IProcessCapability? Process => Context.Process;

    public IHttpCapability? Http => Context.Http;
}

/// <summary>A loaded extension. Dispose to deactivate and (for assemblies) unload.</summary>
public sealed class LoadedExtension : IDisposable
{
    private AssemblyLoadContext? _alc;
    private IGkExtension? _instance;
    private readonly WeakReference? _alcRef;

    internal LoadedExtension(ExtensionManifest manifest, ExtensionContext context, object? scriptResult, AssemblyLoadContext? alc, IGkExtension? instance)
    {
        Manifest = manifest;
        Context = context;
        ScriptResult = scriptResult;
        _alc = alc;
        _instance = instance;
        _alcRef = alc is null ? null : new WeakReference(alc, trackResurrection: true);
    }

    public ExtensionManifest Manifest { get; }

    public ExtensionContext Context { get; }

    /// <summary>The value of the script's final expression (scripts only).</summary>
    public object? ScriptResult { get; }

    public bool IsDisposed { get; private set; }

    /// <summary>For tests: whether the collectible load context has actually been garbage collected.</summary>
    public bool IsUnloaded => _alcRef is { IsAlive: false };

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        try { _instance?.Deactivate(); }
        finally
        {
            _alc?.Unload();
            // Drop strong references: an object of a plugin type or the context itself would keep the load context alive forever.
            _instance = null;
            _alc = null;
        }
    }
}

/// <summary>
/// Loads extensions from a folder containing <c>extension.json</c>. Scripts run through Roslyn scripting; assemblies load into a
/// collectible <see cref="AssemblyLoadContext"/>. Capabilities come from <see cref="ICapabilityProvider"/>; the host chooses what to grant.
/// This is NOT a sandbox (see <see cref="CapabilityNames"/>).
/// </summary>
public sealed class ExtensionHost
{
    private readonly IHostApi _host;
    private readonly ICapabilityProvider _provider;

    public ExtensionHost(IHostApi host, ICapabilityProvider provider)
    {
        _host = host;
        _provider = provider;
    }

    public async Task<LoadedExtension> LoadAsync(string directory, CancellationToken cancellationToken = default)
    {
        var manifestPath = Path.Combine(directory, "extension.json");
        var manifest = ExtensionManifest.Parse(await File.ReadAllTextAsync(manifestPath, cancellationToken));
        var entry = Path.GetFullPath(Path.Combine(directory, manifest.Entry));
        // An entry outside its own folder is a path-traversal smell even though this is not a sandbox.
        if (!entry.StartsWith(Path.GetFullPath(directory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Extension '{manifest.Id}' entry '{manifest.Entry}' escapes its directory.");
        }

        var granted = manifest.Capabilities.Where(c => _provider.IsGranted(manifest.Id, c)).ToHashSet();
        var context = new ExtensionContext(
            manifest.Id,
            _host,
            granted.Contains(CapabilityNames.FileSystem) ? _provider.FileSystem : null,
            granted.Contains(CapabilityNames.Clipboard) ? _provider.Clipboard : null,
            granted.Contains(CapabilityNames.Process) ? _provider.Process : null,
            granted.Contains(CapabilityNames.Http) ? _provider.Http : null);

        return manifest.Kind == "script"
            ? await RunScriptAsync(manifest, context, entry, cancellationToken)
            : LoadAssembly(manifest, context, entry);
    }

    private static async Task<LoadedExtension> RunScriptAsync(ExtensionManifest manifest, ExtensionContext context, string path, CancellationToken ct)
    {
        var options = ScriptOptions.Default
            .WithReferences(typeof(ExtensionContext).Assembly, typeof(object).Assembly, typeof(Enumerable).Assembly)
            .WithImports("System", "System.Linq", "System.Collections.Generic", "System.Threading.Tasks", "GpuiKit.Extensions");
        var code = await File.ReadAllTextAsync(path, ct);
        var state = await CSharpScript.RunAsync(code, options, new ScriptGlobals(context), typeof(ScriptGlobals), ct);
        return new LoadedExtension(manifest, context, state.ReturnValue, null, null);
    }

    private static LoadedExtension LoadAssembly(ExtensionManifest manifest, ExtensionContext context, string path)
    {
        var alc = new PluginLoadContext(path);
        try
        {
            // Load via stream so the file is not locked and can be rebuilt/replaced while the host runs.
            using var stream = File.OpenRead(path);
            var assembly = alc.LoadFromStream(stream);
            var type = assembly.GetExportedTypes().FirstOrDefault(t => typeof(IGkExtension).IsAssignableFrom(t) && !t.IsAbstract)
                ?? throw new InvalidOperationException($"Assembly '{manifest.Entry}' has no public class implementing {nameof(IGkExtension)}.");
            var instance = (IGkExtension)Activator.CreateInstance(type)!;
            instance.Activate(context);
            return new LoadedExtension(manifest, context, null, alc, instance);
        }
        catch
        {
            alc.Unload();
            throw;
        }
    }

    /// <summary>Resolves the plugin's own dependencies from its folder; shared contract types come from the host's context.</summary>
    private sealed class PluginLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginPath);
        }

        protected override Assembly? Load(AssemblyName name)
        {
            // The contract assembly must be the host's copy so IGkExtension casts succeed.
            if (name.Name == typeof(IGkExtension).Assembly.GetName().Name) return null;
            var path = _resolver.ResolveAssemblyToPath(name);
            return path is null ? null : LoadFromAssemblyPath(path);
        }
    }
}

/// <summary>Supplies capability implementations and decides grants. The host owns this; extensions never see it.</summary>
public interface ICapabilityProvider
{
    bool IsGranted(string extensionId, string capability);

    IFileSystemCapability? FileSystem { get; }

    IClipboardCapability? Clipboard { get; }

    IProcessCapability? Process { get; }

    IHttpCapability? Http { get; }
}

/// <summary>Grants an explicit allow-list per extension id. Capabilities must also have an implementation, else they are absent.</summary>
public sealed class AllowListCapabilityProvider : ICapabilityProvider
{
    private readonly Dictionary<string, HashSet<string>> _grants;

    public AllowListCapabilityProvider(
        IReadOnlyDictionary<string, IReadOnlyCollection<string>> grants,
        IFileSystemCapability? fileSystem = null,
        IClipboardCapability? clipboard = null,
        IProcessCapability? process = null,
        IHttpCapability? http = null)
    {
        _grants = grants.ToDictionary(kv => kv.Key, kv => kv.Value.ToHashSet());
        FileSystem = fileSystem;
        Clipboard = clipboard;
        Process = process;
        Http = http;
    }

    public IFileSystemCapability? FileSystem { get; }

    public IClipboardCapability? Clipboard { get; }

    public IProcessCapability? Process { get; }

    public IHttpCapability? Http { get; }

    public bool IsGranted(string extensionId, string capability) =>
        _grants.TryGetValue(extensionId, out var set) && set.Contains(capability);
}
