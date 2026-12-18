using AspireWorkspace.Endpoints;
using Yarp.ReverseProxy.Configuration;

namespace AspireWorkspace.Tool.Gateway;

/// <summary>The YARP routes and clusters derived from the live directory entries.</summary>
internal sealed record RouteTable(IReadOnlyList<RouteConfig> Routes, IReadOnlyList<ClusterConfig> Clusters, IReadOnlyList<string> Skipped)
{
    public const string FirstAlphabetical = "FirstAlphabetical";

    /// <summary>A stable text form used to detect changes.</summary>
    public string Signature => string.Join(";", Clusters.OrderBy(c => c.ClusterId, StringComparer.Ordinal)
        .Select(c => c.ClusterId + "=" + string.Join(",", c.Destinations!.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => d.Value.Address))));

    public IReadOnlyList<string> ServiceNames => Clusters.Select(c => c.ClusterId).OrderBy(n => n, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Builds the table. Per service the newest live entry is destination <c>d000</c>; older live entries follow as fallbacks
    /// (<c>FirstAlphabetical</c> balancing plus passive health checks moves to them when the newest fails). Only loopback destinations are accepted.
    /// </summary>
    public static RouteTable Build(IReadOnlyDictionary<string, IReadOnlyList<ServiceEntry>> liveByName, string domain)
    {
        var routes = new List<RouteConfig>();
        var clusters = new List<ClusterConfig>();
        var skipped = new List<string>();

        foreach (var (name, entries) in liveByName.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var destinations = new Dictionary<string, DestinationConfig>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                var endpoint = entry.PreferredEndpoint;
                if (endpoint is null || !Uri.TryCreate(endpoint.Url, UriKind.Absolute, out var uri))
                {
                    skipped.Add($"{name} (pid {entry.AppHostPid}): no usable endpoint");
                    continue;
                }

                if (!LoopbackAddress.IsLoopback(uri))
                {
                    skipped.Add($"{name} (pid {entry.AppHostPid}): destination '{uri.Host}' is not loopback");
                    continue;
                }

                destinations[$"d{destinations.Count:D3}"] = new DestinationConfig { Address = uri.GetLeftPart(UriPartial.Authority) };
            }

            if (destinations.Count == 0)
            {
                continue;
            }

            routes.Add(new RouteConfig
            {
                RouteId = name,
                ClusterId = name,
                Match = new RouteMatch { Hosts = [$"{name}.{domain}"], Path = "{**catch-all}" },
                // Keep the public host name so backends build links and issuers from the stable URL, not from localhost:<port>.
                Transforms = [new Dictionary<string, string> { ["RequestHeaderOriginalHost"] = "true" }],
            });
            clusters.Add(new ClusterConfig
            {
                ClusterId = name,
                LoadBalancingPolicy = FirstAlphabetical,
                HealthCheck = new HealthCheckConfig
                {
                    Passive = new PassiveHealthCheckConfig { Enabled = true, Policy = "TransportFailureRate", ReactivationPeriod = TimeSpan.FromSeconds(15) },
                },
                Destinations = destinations,
            });
        }

        return new RouteTable(routes, clusters, skipped);
    }
}
