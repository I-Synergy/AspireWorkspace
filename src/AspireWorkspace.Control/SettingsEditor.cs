using System.Text.Json;
using System.Text.Json.Nodes;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control;

/// <summary>
/// Reads and edits <c>settings.json</c>, the file all AppHosts, the gateway and the tools of one workspace share.
/// Unknown keys are preserved, the write is atomic, and nothing but this file is touched.
/// </summary>
internal sealed class SettingsEditor(Func<string, string?> getEnvironmentVariable)
{
    public static SettingsEditor ForProcess() => new(Environment.GetEnvironmentVariable);

    public SettingsSnapshot Read(WorkspaceSettings effective)
    {
        var (domain, port) = ReadFile(effective.SettingsFilePath);
        return new SettingsSnapshot(
            effective.Domain,
            effective.GatewayPort,
            effective.CrlPort,
            domain,
            port,
            !string.IsNullOrWhiteSpace(getEnvironmentVariable(WorkspaceSettings.DomainVariable)),
            !string.IsNullOrWhiteSpace(getEnvironmentVariable(WorkspaceSettings.PortVariable)),
            effective.SettingsFilePath);
    }

    /// <summary>Sets the given values (<see langword="null"/> leaves a value as it is) and returns the new effective settings.</summary>
    /// <exception cref="ArgumentException">A value is not a valid domain or port.</exception>
    public void Write(WorkspaceSettings effective, string? domain, int? port)
    {
        var cleanDomain = domain is null ? null : NormalizeDomain(domain);
        if (port is { } p && p is < 1 or > 65535)
        {
            throw new ArgumentException($"'{port}' is not a valid port (1-65535).", nameof(port));
        }

        if (cleanDomain is null && port is null)
        {
            return;
        }

        var path = effective.SettingsFilePath;
        var root = ReadObject(path);
        if (cleanDomain is not null)
        {
            root["domain"] = cleanDomain;
        }

        if (port is not null)
        {
            root["port"] = port;
        }

        DirectoryPermissions.Create(effective.RootPath);
        var temp = Path.Combine(effective.RootPath, $".settings.{Guid.NewGuid():N}.tmp");
        File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Lower-cases and validates a domain: dot separated DNS labels of <c>[a-z0-9-]</c>.</summary>
    /// <exception cref="ArgumentException">The domain is not valid.</exception>
    public static string NormalizeDomain(string domain)
    {
        var value = domain.Trim().TrimStart('.').ToLowerInvariant();
        if (value.Length is 0 or > 253 || value.Split('.').Any(label => !ServiceName.IsValid(label)))
        {
            throw new ArgumentException($"'{domain}' is not a valid domain (dot separated labels of a-z, 0-9 and '-').", nameof(domain));
        }

        return value;
    }

    private static JsonObject ReadObject(string path)
    {
        try
        {
            if (File.Exists(path) &&
                JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) is JsonObject existing)
            {
                return existing;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"settings.json at {path} cannot be read ({ex.Message}); fix or remove it first.", ex);
        }

        return [];
    }

    private static (string? Domain, int? Port) ReadFile(string path)
    {
        try
        {
            var root = ReadObject(path);
            return (root["domain"]?.GetValue<string>(), root["port"] is { } p ? p.GetValue<int>() : null);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or InvalidCastException)
        {
            return (null, null);
        }
    }
}
