using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Services;

/// <summary>The projection behind <c>aspire-workspace list</c>: every live entry, newest first per name, names ordered.</summary>
internal static class ServiceList
{
    public static IReadOnlyList<ListRow> Read(WorkspaceSettings settings)
    {
        var byName = new EndpointDirectoryReader(settings.DirectoryPath).ReadLiveByName();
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
