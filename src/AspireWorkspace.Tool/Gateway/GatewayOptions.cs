using System.Security.Cryptography.X509Certificates;

namespace AspireWorkspace.Tool.Gateway;

/// <summary>Everything the gateway needs to run.</summary>
/// <param name="Settings">The workspace settings (domain, directory).</param>
/// <param name="Port">The port to listen on; 0 picks a free port (tests).</param>
/// <param name="Certificate">The server certificate; <see langword="null"/> serves plain HTTP (tests only).</param>
/// <param name="CrlPort">Loopback HTTP port that serves <c>ca.crl</c>, or <see langword="null"/> for none.</param>
/// <param name="CrlPath">The CRL file to serve.</param>
/// <param name="IncludeIPv6">Also listen on <c>::1</c>.</param>
/// <param name="ReloadDebounce">Delay between a file event and the reload.</param>
/// <param name="PollInterval">Interval of the liveness poll that notices dead AppHosts.</param>
internal sealed record GatewayOptions(
    WorkspaceSettings Settings,
    int Port,
    X509Certificate2? Certificate,
    int? CrlPort,
    string? CrlPath,
    bool IncludeIPv6 = true,
    TimeSpan? ReloadDebounce = null,
    TimeSpan? PollInterval = null);
