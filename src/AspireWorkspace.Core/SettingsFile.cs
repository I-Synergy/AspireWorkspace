namespace AspireWorkspace;

/// <summary>Shape of <c>settings.json</c>.</summary>
internal sealed record SettingsFile(string? Domain, int? Port, int? CrlPort = null);
