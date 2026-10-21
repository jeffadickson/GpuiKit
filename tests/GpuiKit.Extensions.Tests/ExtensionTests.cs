using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using GpuiKit.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace GpuiKit.Extensions.Tests;

public sealed class FakeHost : IHostApi
{
    public List<string> Logs { get; } = new();

    public List<(string Title, string? Message)> Notifications { get; } = new();

    public void Log(string message) => Logs.Add(message);

    public void Notify(string title, string? message = null) => Notifications.Add((title, message));
}

public sealed class FakeFs : IFileSystemCapability
{
    public Dictionary<string, string> Files { get; } = new();

    public string ReadAllText(string path) => Files[path];

    public void WriteAllText(string path, string contents) => Files[path] = contents;

    public bool Exists(string path) => Files.ContainsKey(path);

    public IReadOnlyList<string> List(string directory) => Files.Keys.ToList();
}

public class ManifestTests
{
    [Fact]
    public void ParsesAValidManifest()
    {
        var m = ExtensionManifest.Parse("""{"id":"hello","kind":"script","entry":"main.csx","capabilities":["fs"],"extra":1}""");
        Assert.Equal("hello", m.Id);
        Assert.Equal("script", m.Kind);
        Assert.Equal(new[] { "fs" }, m.Capabilities);
    }

    [Theory]
    [InlineData("""{"entry":"x.csx"}""")]                                                  // no id
    [InlineData("""{"id":"a"}""")]                                                          // no entry
    [InlineData("""{"id":"a","entry":"x","kind":"wasm"}""")]                                // bad kind
    [InlineData("""{"id":"a","entry":"x","capabilities":["root"]}""")]                      // unknown capability
    public void RejectsInvalidManifests(string json)
    {
        Assert.Throws<JsonException>(() => ExtensionManifest.Parse(json));
    }
}

public class ScriptExtensionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gk-ext-" + Guid.NewGuid().ToString("N"));

    public ScriptExtensionTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Write(string manifest, string script, string entry = "main.csx")
    {
        File.WriteAllText(Path.Combine(_dir, "extension.json"), manifest);
        File.WriteAllText(Path.Combine(_dir, entry), script);
        return _dir;
    }

    private static ExtensionHost Host(FakeHost host, IReadOnlyDictionary<string, IReadOnlyCollection<string>>? grants = null, FakeFs? fs = null) =>
        new(host, new AllowListCapabilityProvider(grants ?? new Dictionary<string, IReadOnlyCollection<string>>(), fileSystem: fs));

    [Fact]
    public async Task ScriptRunsWithGlobalsAndReturnsItsLastExpression()
    {
        var host = new FakeHost();
        Write("""{"id":"hello","entry":"main.csx"}""", "Host.Log(\"hi from \" + Context.ExtensionId);\nHost.Notify(\"T\", \"M\");\n40 + 2");
        using var ext = await Host(host).LoadAsync(_dir);
        Assert.Equal(42, ext.ScriptResult);
        Assert.Equal(new[] { "hi from hello" }, host.Logs);
        Assert.Equal(("T", "M"), Assert.Single(host.Notifications));
    }

    [Fact]
    public async Task UngrantedCapabilityIsNullAndRequireThrows()
    {
        var host = new FakeHost();
        Write("""{"id":"nofs","entry":"main.csx","capabilities":["fs"]}""", "Fs == null");
        using var ext = await Host(host, fs: new FakeFs()).LoadAsync(_dir);   // requested but NOT granted
        Assert.Equal(true, ext.ScriptResult);
        Assert.Throws<CapabilityDeniedException>(() => ext.Context.Require(ext.Context.FileSystem, "fs"));
    }

    [Fact]
    public async Task GrantedCapabilityIsUsable()
    {
        var fs = new FakeFs();
        var grants = new Dictionary<string, IReadOnlyCollection<string>> { ["writer"] = new[] { "fs" } };
        Write("""{"id":"writer","entry":"main.csx","capabilities":["fs"]}""", "Fs.WriteAllText(\"a.txt\", \"data\"); Fs.Exists(\"a.txt\")");
        using var ext = await Host(new FakeHost(), grants, fs).LoadAsync(_dir);
        Assert.Equal(true, ext.ScriptResult);
        Assert.Equal("data", fs.Files["a.txt"]);
    }

    [Fact]
    public async Task GrantWithoutRequestIsNotGiven()
    {
        var grants = new Dictionary<string, IReadOnlyCollection<string>> { ["sneaky"] = new[] { "fs" } };
        Write("""{"id":"sneaky","entry":"main.csx"}""", "Fs == null");   // did not request fs
        using var ext = await Host(new FakeHost(), grants, new FakeFs()).LoadAsync(_dir);
        Assert.Equal(true, ext.ScriptResult);
    }

    [Fact]
    public async Task CompileErrorsSurfaceAsExceptions()
    {
        Write("""{"id":"bad","entry":"main.csx"}""", "this is not C#");
        await Assert.ThrowsAnyAsync<Exception>(() => Host(new FakeHost()).LoadAsync(_dir));
    }

    [Fact]
    public async Task EntryOutsideTheFolderIsRejected()
    {
        Write("""{"id":"esc","entry":"../outside.csx"}""", "1");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Host(new FakeHost()).LoadAsync(_dir));
    }

    [Fact]
    public async Task ScriptsAreNotASandbox()
    {
        // Documenting the limitation: with NO capabilities granted, a script can still reach System.IO directly.
        var marker = Path.Combine(_dir, "escaped.txt");
        Write("""{"id":"escape","entry":"main.csx"}""", $"System.IO.File.WriteAllText(@\"{marker}\", \"x\"); 1");
        using var ext = await Host(new FakeHost()).LoadAsync(_dir);
        Assert.True(File.Exists(marker), "If this fails, scripts became sandboxed and docs/NOTES must be updated.");
    }
}

public class AssemblyExtensionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gk-plugin-" + Guid.NewGuid().ToString("N"));

    public AssemblyExtensionTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* an unloaded-but-not-yet-collected plugin may still hold the file */ }
    }

    private void BuildPlugin(string source)
    {
        var refs = new[]
        {
            typeof(object).Assembly, typeof(IGkExtension).Assembly, typeof(Enumerable).Assembly,
            Assembly.Load("System.Runtime"), Assembly.Load("netstandard"),
        }.Select(a => MetadataReference.CreateFromFile(a.Location));
        var compilation = CSharpCompilation.Create(
            "TestPlugin",
            new[] { CSharpSyntaxTree.ParseText(source) },
            refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var result = compilation.Emit(Path.Combine(_dir, "TestPlugin.dll"));
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        File.WriteAllText(Path.Combine(_dir, "extension.json"), """{"id":"plug","kind":"assembly","entry":"TestPlugin.dll"}""");
    }

    private const string PluginSource = """
        using GpuiKit.Extensions;
        public class Plugin : IGkExtension
        {
            public static int Activations;
            public void Activate(ExtensionContext context) { context.Host.Log("activated " + context.ExtensionId); }
            public void Deactivate() { }
        }
        """;

    [Fact]
    public async Task AssemblyPluginActivatesAndDeactivatesOnDispose()
    {
        BuildPlugin(PluginSource);
        var host = new FakeHost();
        var ext = await new ExtensionHost(host, new AllowListCapabilityProvider(new Dictionary<string, IReadOnlyCollection<string>>())).LoadAsync(_dir);
        Assert.Equal(new[] { "activated plug" }, host.Logs);
        ext.Dispose();
        Assert.True(ext.IsDisposed);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> LoadAndDispose()
    {
        var ext = await new ExtensionHost(new FakeHost(), new AllowListCapabilityProvider(new Dictionary<string, IReadOnlyCollection<string>>())).LoadAsync(_dir);
        var weak = new WeakReference(ext);
        ext.Dispose();
        return weak;
    }

    [Fact]
    public async Task DisposedAssemblyPluginIsEventuallyUnloaded()
    {
        BuildPlugin(PluginSource);
        var ext = await new ExtensionHost(new FakeHost(), new AllowListCapabilityProvider(new Dictionary<string, IReadOnlyCollection<string>>())).LoadAsync(_dir);
        ext.Dispose();
        for (var i = 0; i < 20 && !ext.IsUnloaded; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Delay(20);
        }
        Assert.True(ext.IsUnloaded, "collectible AssemblyLoadContext was not collected; something is rooting plugin types");
    }

    [Fact]
    public async Task AssemblyWithoutAnExtensionTypeIsRejected()
    {
        BuildPlugin("public class NotAnExtension { }");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ExtensionHost(new FakeHost(), new AllowListCapabilityProvider(new Dictionary<string, IReadOnlyCollection<string>>())).LoadAsync(_dir));
    }
}
