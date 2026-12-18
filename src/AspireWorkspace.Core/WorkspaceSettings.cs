using System.Text.Json;

namespace AspireWorkspace;

/// <summary>
/// The resolved per-machine configuration of the workspace: stable domain, gateway port and the locations
/// of the endpoint directory and the certificate store.
/// </summary>
/// <remarks>
/// Precedence per value: environment variable, then <c>settings.json</c> (next to the endpoint directory), then default.
/// The directory itself is resolved from <c>ASPIRE_WORKSPACE_DIR</c> or the per-user default only, because the
/// settings file lives next to it.
/// </remarks>
public sealed record WorkspaceSettings
{
    /// <summary>Environment variable that overrides <see cref="Domain"/>.</summary>
    public const string DomainVariable = "ASPIRE_WORKSPACE_DOMAIN";

    /// <summary>Environment variable that overrides <see cref="GatewayPort"/>.</summary>
    public const string PortVariable = "ASPIRE_WORKSPACE_PORT";

    /// <summary>Environment variable that overrides <see cref="DirectoryPath"/>.</summary>
    public const string DirectoryVariable = "ASPIRE_WORKSPACE_DIR";

    /// <summary>Environment variable that overrides <see cref="CrlPort"/>.</summary>
    public const string CrlPortVariable = "ASPIRE_WORKSPACE_CRL_PORT";

    /// <summary>Default CRL port.</summary>
    public const int DefaultCrlPort = 18443;

    /// <summary>Default stable domain.</summary>
    public const string DefaultDomain = "dev.localhost";

    /// <summary>Default gateway port.</summary>
    public const int DefaultGatewayPort = 443;

    /// <summary>The domain under which every service is reachable as <c>&lt;service&gt;.&lt;domain&gt;</c>.</summary>
    public required string Domain { get; init; }

    /// <summary>The port the gateway listens on (loopback only).</summary>
    public required int GatewayPort { get; init; }

    /// <summary>
    /// The loopback HTTP port on which the gateway serves the (empty) CA revocation list. The URL is baked into the leaf
    /// certificate so that Windows Schannel clients can complete revocation checks.
    /// </summary>
    public int CrlPort { get; init; } = DefaultCrlPort;

    /// <summary>The endpoint directory in which AppHosts publish their services.</summary>
    public required string DirectoryPath { get; init; }

    /// <summary>The workspace data root: the parent of <see cref="DirectoryPath"/>.</summary>
    public string RootPath => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(DirectoryPath)) ?? DirectoryPath;

    /// <summary>The directory that holds the CA and the leaf certificate.</summary>
    public string CertificatesPath => Path.Combine(RootPath, "certs");

    /// <summary>The optional settings file, next to the endpoint directory.</summary>
    public string SettingsFilePath => Path.Combine(RootPath, "settings.json");

    /// <summary>Resolves the settings from the real process environment.</summary>
    public static WorkspaceSettings Load() => Resolve(Environment.GetEnvironmentVariable, DefaultRootPath());

    /// <summary>Resolves the settings from the supplied environment lookup and default data root.</summary>
    /// <param name="getEnvironmentVariable">Looks up an environment variable; returns <see langword="null"/> when unset.</param>
    /// <param name="defaultRoot">The data root used when <c>ASPIRE_WORKSPACE_DIR</c> is not set.</param>
    public static WorkspaceSettings Resolve(Func<string, string?> getEnvironmentVariable, string defaultRoot)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultRoot);

        var directory = NullIfBlank(getEnvironmentVariable(DirectoryVariable)) ?? Path.Combine(defaultRoot, "endpoints");
        directory = Path.GetFullPath(directory);

        var provisional = new WorkspaceSettings { Domain = DefaultDomain, GatewayPort = DefaultGatewayPort, DirectoryPath = directory };
        var file = ReadFile(provisional.SettingsFilePath);

        var domain = NullIfBlank(getEnvironmentVariable(DomainVariable)) ?? NullIfBlank(file?.Domain) ?? DefaultDomain;
        var port = ParsePort(getEnvironmentVariable(PortVariable)) ?? (file?.Port is { } p && IsPort(p) ? p : (int?)null) ?? DefaultGatewayPort;

        var crlPort = ParsePort(getEnvironmentVariable(CrlPortVariable)) ?? (file?.CrlPort is { } c && IsPort(c) ? c : (int?)null) ?? DefaultCrlPort;

        return provisional with { Domain = domain.Trim().TrimStart('.').ToLowerInvariant(), GatewayPort = port, CrlPort = crlPort };
    }

    /// <summary>The per-user default data root: <c>%LOCALAPPDATA%\AspireWorkspace</c> on Windows, the XDG data home elsewhere.</summary>
    public static string DefaultRootPath()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AspireWorkspace");
        }

        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var home = !string.IsNullOrWhiteSpace(xdg) && Path.IsPathRooted(xdg)
            ? xdg
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        return Path.Combine(home, "aspire-workspace");
    }

    /// <summary>Builds the stable URL of a service, omitting the port when it is 443.</summary>
    /// <param name="serviceName">The service name.</param>
    public string StableUrl(string serviceName) => AspireWorkspace.StableUrl.Build(serviceName, Domain, GatewayPort);

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static bool IsPort(int value) => value is > 0 and <= 65535;

    private static int? ParsePort(string? value) =>
        int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port) && IsPort(port) ? port : null;

    private static SettingsFile? ReadFile(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<SettingsFile>(File.ReadAllText(path), SettingsFileContext.Options) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
