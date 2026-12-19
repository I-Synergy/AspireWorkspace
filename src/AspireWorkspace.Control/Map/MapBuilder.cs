using AspireWorkspace.Control.Gateway;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Map;

/// <summary>Builds the <see cref="MapReport"/>. Read-only: it reads the endpoint directory, the gateway lock and the gateway's counters.</summary>
internal static class MapBuilder
{
    /// <summary>Reads the counters of the gateway running on the given port.</summary>
    internal delegate Task<GatewayStats?> StatsReader(WorkspaceSettings settings, int port, CancellationToken cancellationToken);

    public static Task<MapReport> BuildAsync(WorkspaceSettings settings, IReadOnlySet<string>? scope, CancellationToken cancellationToken) =>
        BuildAsync(settings, scope, GatewayStatsClient.ReadAsync, cancellationToken);

    public static async Task<MapReport> BuildAsync(WorkspaceSettings settings, IReadOnlySet<string>? scope, StatsReader readStats, CancellationToken cancellationToken)
    {
        var running = GatewayLock.ReadRunning(settings);
        var stats = running is null ? null : await readStats(settings, running.Port, cancellationToken).ConfigureAwait(false);

        var byName = new EndpointDirectoryReader(settings.DirectoryPath).ReadLiveByName()
            .Where(p => scope is null || scope.Contains(p.Key))
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToList();

        var services = new List<MapService>();
        foreach (var (name, entries) in byName)
        {
            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                var active = index == 0;
                MapTraffic? traffic = null;
                if (active)
                {
                    stats?.Services.TryGetValue(name, out traffic);
                }

                services.Add(new MapService(
                    name,
                    entry.AppHostPid,
                    entry.Endpoints.FirstOrDefault(e => e.Scheme == "https")?.Url,
                    entry.Endpoints.FirstOrDefault(e => e.Scheme == "http")?.Url,
                    settings.StableUrl(name),
                    active,
                    entry.References,
                    traffic));
            }
        }

        var appHosts = byName
            .SelectMany(p => p.Value)
            .GroupBy(e => (e.AppHostPid, e.AppHostStart))
            .OrderBy(g => g.Key.AppHostPid)
            .Select(g => new MapAppHost(g.Key.AppHostPid, DateTime.SpecifyKind(g.Key.AppHostStart, DateTimeKind.Utc), g.Select(e => e.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList()))
            .ToList();

        return new MapReport(
            MapReport.CurrentSchemaVersion,
            new MapGateway(running is not null, running?.Pid, running?.Port, settings.Domain),
            appHosts,
            services,
            stats is not null,
            stats?.WindowSeconds);
    }
}
