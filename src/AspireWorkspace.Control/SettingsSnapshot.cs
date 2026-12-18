namespace AspireWorkspace.Control;

/// <summary>The effective workspace settings plus where each value comes from, so a UI can say "overridden by an environment variable".</summary>
/// <param name="Domain">Effective domain.</param>
/// <param name="Port">Effective gateway port.</param>
/// <param name="CrlPort">Effective CRL port.</param>
/// <param name="FileDomain">Domain stored in <c>settings.json</c>, if any.</param>
/// <param name="FilePort">Port stored in <c>settings.json</c>, if any.</param>
/// <param name="DomainOverriddenByEnvironment"><c>ASPIRE_WORKSPACE_DOMAIN</c> is set and wins over the file.</param>
/// <param name="PortOverriddenByEnvironment"><c>ASPIRE_WORKSPACE_PORT</c> is set and wins over the file.</param>
/// <param name="FilePath">Location of <c>settings.json</c>.</param>
internal sealed record SettingsSnapshot(
    string Domain,
    int Port,
    int CrlPort,
    string? FileDomain,
    int? FilePort,
    bool DomainOverriddenByEnvironment,
    bool PortOverriddenByEnvironment,
    string FilePath);
