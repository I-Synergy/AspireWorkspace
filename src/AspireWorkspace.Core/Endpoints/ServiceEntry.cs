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
    /// <summary>The most references an entry can carry; further ones are dropped.</summary>
    public const int MaxReferences = 32;

    /// <summary>
    /// The names of the workspace services this service declares it calls (<c>ReferenceWorkspace</c>). Informational only: it feeds the
    /// workspace map and is never used for routing. Absent in entries written by older versions, which reads as empty.
    /// </summary>
    public IReadOnlyList<string> References { get; init; } = [];

    /// <summary>
    /// Cleans an untrusted reference list: drops <see langword="null"/>, invalid and duplicate names and keeps at most <see cref="MaxReferences"/>.
    /// </summary>
    /// <param name="references">The candidate names; may be <see langword="null"/>.</param>
    public static IReadOnlyList<string> NormalizeReferences(IEnumerable<string?>? references) =>
        references is null
            ? []
            : references.Where(ServiceName.IsValid).Select(r => r!).Distinct(StringComparer.Ordinal).Take(MaxReferences).ToList();

    /// <summary>The preferred endpoint: the first <c>https</c> one, otherwise the first one.</summary>
    public EndpointInfo? PreferredEndpoint =>
        Endpoints.FirstOrDefault(e => string.Equals(e.Scheme, "https", StringComparison.OrdinalIgnoreCase)) ?? Endpoints.FirstOrDefault();
}
