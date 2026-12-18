using AspireWorkspace.Control.Abstractions;
using AspireWorkspace.Control.Workspace;
using AspireWorkspace.Tool.Trust;

namespace AspireWorkspace.Tool.Cli;

/// <summary>The ambient dependencies of the commands; replaced in tests.</summary>
internal sealed record WorkspaceCliContext(
    Func<WorkspaceSettings> LoadSettings,
    TextWriter Out,
    TextWriter Error,
    TextReader In,
    ICaTrustStore TrustStore,
    Func<DateTimeOffset> Now,
    IAppHostProcesses? AppHostProcesses = null,
    Func<string>? CurrentDirectory = null,
    TimeSpan? ReadyTimeout = null)
{
    public IAppHostProcesses Processes => AppHostProcesses ?? new SystemAppHostProcesses();

    public string WorkingDirectory => (CurrentDirectory ?? Directory.GetCurrentDirectory)();

    public TimeSpan UpReadyTimeout => ReadyTimeout ?? TimeSpan.FromSeconds(90);

    public static WorkspaceCliContext CreateDefault() => new(
        WorkspaceSettings.Load,
        Console.Out,
        Console.Error,
        Console.In,
        OperatingSystem.IsWindows() ? new WindowsCurrentUserCaTrustStore() : new UnsupportedCaTrustStore(),
        () => DateTimeOffset.UtcNow);
}
