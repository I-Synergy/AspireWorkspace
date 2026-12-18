namespace AspireWorkspace.Endpoints;

/// <summary>
/// One published service of one AppHost process, stored as <c>&lt;name&gt;/&lt;appHostPid&gt;.json</c>.
/// </summary>
/// <param name="Name">The service name (a DNS label).</param>
/// <param name="AppHostPid">The process id of the AppHost that published the entry.</param>
/// <param name="AppHostStart">The start time (UTC) of that process; guards against pid reuse.</param>
/// <param name="UpdatedUtc">When the entry was last written (UTC).</param>
/// <param name="Endpoints">The direct endpoints of the service.</param>
public sealed record ServiceEntry(string Name, int AppHostPid, DateTime AppHostStart, DateTime UpdatedUtc, IReadOnlyList<EndpointInfo> Endpoints)
{
    /// <summary>The preferred endpoint: the first <c>https</c> one, otherwise the first one.</summary>
    public EndpointInfo? PreferredEndpoint =>
        Endpoints.FirstOrDefault(e => string.Equals(e.Scheme, "https", StringComparison.OrdinalIgnoreCase)) ?? Endpoints.FirstOrDefault();
}
