using AspireWorkspace.Tool.Trust;

namespace AspireWorkspace.Tool.Cli;

/// <summary>The ambient dependencies of the commands; replaced in tests.</summary>
internal sealed record WorkspaceCliContext(
    Func<WorkspaceSettings> LoadSettings,
    TextWriter Out,
    TextWriter Error,
    TextReader In,
    ICaTrustStore TrustStore,
    Func<DateTimeOffset> Now)
{
    public static WorkspaceCliContext CreateDefault() => new(
        WorkspaceSettings.Load,
        Console.Out,
        Console.Error,
        Console.In,
        OperatingSystem.IsWindows() ? new WindowsCurrentUserCaTrustStore() : new UnsupportedCaTrustStore(),
        () => DateTimeOffset.UtcNow);
}
