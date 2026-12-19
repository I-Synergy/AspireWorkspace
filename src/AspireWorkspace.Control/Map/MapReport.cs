namespace AspireWorkspace.Control.Map;

/// <summary>The data behind the VS Code workspace map: gateway, AppHosts, services, declared references and (when the gateway answers) traffic.</summary>
/// <param name="SchemaVersion">Version of this shape; the extension fails closed on one it does not know.</param>
/// <param name="Gateway">The gateway state.</param>
/// <param name="AppHosts">The live AppHost processes with the services each one published.</param>
/// <param name="Services">Every live service entry; the newest of a name is active, older ones are fallbacks.</param>
/// <param name="TrafficAvailable"><see langword="true"/> when the counters of a running gateway were read; otherwise no service carries traffic.</param>
/// <param name="WindowSeconds">The window the traffic numbers cover, when <paramref name="TrafficAvailable"/>.</param>
internal sealed record MapReport(
    int SchemaVersion,
    MapGateway Gateway,
    IReadOnlyList<MapAppHost> AppHosts,
    IReadOnlyList<MapService> Services,
    bool TrafficAvailable,
    int? WindowSeconds)
{
    public const int CurrentSchemaVersion = 1;
}

internal sealed record MapGateway(bool Running, int? Pid, int? Port, string Domain);

internal sealed record MapAppHost(int Pid, DateTime StartUtc, IReadOnlyList<string> Services);

/// <param name="Name">The service name.</param>
/// <param name="AppHostPid">The AppHost that published it.</param>
/// <param name="Https">The https endpoint, if any.</param>
/// <param name="Http">The http endpoint, if any.</param>
/// <param name="StableUrl">The stable gateway URL.</param>
/// <param name="Active"><see langword="true"/> for the entry the gateway routes to (the newest of the name).</param>
/// <param name="References">The service names this entry declares it calls; informational, they may not be running.</param>
/// <param name="Traffic">Gateway counters; only ever set on the active entry.</param>
internal sealed record MapService(
    string Name,
    int AppHostPid,
    string? Https,
    string? Http,
    string StableUrl,
    bool Active,
    IReadOnlyList<string> References,
    MapTraffic? Traffic);

internal sealed record MapTraffic(int Requests, int Errors, double PerSecond, double ErrorRate);
