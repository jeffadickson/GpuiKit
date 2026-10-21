namespace GpuiKit.Extensions;

// Capabilities are the only host services an extension is handed. They are a CONVENTION, not a security boundary:
// .NET has no in-process sandbox, so a script or plugin can still call System.IO, System.Diagnostics.Process, etc. directly.
// Do not run untrusted code on the strength of these interfaces. Treat extensions as trusted code that is asked to behave.

/// <summary>Names of the capabilities a manifest may request.</summary>
public static class CapabilityNames
{
    public const string FileSystem = "fs";
    public const string Clipboard = "clipboard";
    public const string Process = "process";
    public const string Http = "http";

    public static readonly IReadOnlyList<string> All = new[] { FileSystem, Clipboard, Process, Http };
}

public interface IFileSystemCapability
{
    string ReadAllText(string path);

    void WriteAllText(string path, string contents);

    bool Exists(string path);

    IReadOnlyList<string> List(string directory);
}

public interface IClipboardCapability
{
    Task<string?> GetTextAsync();

    Task SetTextAsync(string text);
}

public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

public interface IProcessCapability
{
    Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default);
}

public interface IHttpCapability
{
    Task<string> GetStringAsync(string url, CancellationToken cancellationToken = default);
}

/// <summary>Host services that are always available (no permission needed).</summary>
public interface IHostApi
{
    /// <summary>Writes a line to the host's extension log.</summary>
    void Log(string message);

    /// <summary>Shows a transient notification (the host decides how).</summary>
    void Notify(string title, string? message = null);
}

/// <summary>
/// What an extension receives. Capabilities the extension did not request (or the user did not grant) are
/// <c>null</c> — extensions must check. Granting is enforced only by simply not handing the object over.
/// </summary>
public sealed class ExtensionContext
{
    public ExtensionContext(
        string extensionId,
        IHostApi host,
        IFileSystemCapability? fileSystem = null,
        IClipboardCapability? clipboard = null,
        IProcessCapability? process = null,
        IHttpCapability? http = null)
    {
        ExtensionId = extensionId;
        Host = host;
        FileSystem = fileSystem;
        Clipboard = clipboard;
        Process = process;
        Http = http;
    }

    public string ExtensionId { get; }

    public IHostApi Host { get; }

    public IFileSystemCapability? FileSystem { get; }

    public IClipboardCapability? Clipboard { get; }

    public IProcessCapability? Process { get; }

    public IHttpCapability? Http { get; }

    /// <summary>Throws a clear error if the capability was not granted.</summary>
    public T Require<T>(T? capability, string name) where T : class =>
        capability ?? throw new CapabilityDeniedException(ExtensionId, name);
}

public sealed class CapabilityDeniedException : Exception
{
    public CapabilityDeniedException(string extensionId, string capability)
        : base($"Extension '{extensionId}' was not granted the '{capability}' capability.")
    {
        ExtensionId = extensionId;
        Capability = capability;
    }

    public string ExtensionId { get; }

    public string Capability { get; }
}
