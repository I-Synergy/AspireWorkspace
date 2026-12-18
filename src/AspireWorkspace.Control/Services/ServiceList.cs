using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Services;

/// <summary>The projection behind <c>aspire-workspace list</c>: every live entry, newest first per name, names ordered.</summary>
internal static class ServiceList
{
    /// <param name="settings">The workspace settings.</param>
    /// <param name="scope">When given, only services with these names (the AppHosts of a workspace file).</param>
    public static IReadOnlyList<ListRow> Read(WorkspaceSettings settings, IReadOnlySet<string>? scope = null)
    {
        var byName = new EndpointDirectoryReader(settings.DirectoryPath).ReadLiveByName()
            .Where(p => scope is null || scope.Contains(p.Key))
            .ToDictionary(p => p.Key, p => p.Value);
        return
        [
            .. byName.OrderBy(p => p.Key, StringComparer.Ordinal)
                .SelectMany(p => p.Value.Select((entry, index) => new ListRow(
                    entry.Name,
                    entry.Endpoints.FirstOrDefault(e => e.Scheme == "https")?.Url,
                    entry.Endpoints.FirstOrDefault(e => e.Scheme == "http")?.Url,
                    settings.StableUrl(entry.Name),
                    entry.AppHostPid,
                    entry.UpdatedUtc,
                    index == 0))),
        ];
    }
}
