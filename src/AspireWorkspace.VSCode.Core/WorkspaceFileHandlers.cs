using System.Text.Json;
using AspireWorkspace.Control.Workspace;
using AspireWorkspace.Endpoints;
using AspireWorkspace.VSCode.Protocol;

namespace AspireWorkspace.VSCode;

/// <summary>
/// The sidecar side of the workspace file: reading it, finding AppHost projects in a folder and editing the list.
/// It never starts or stops anything; <c>up</c> and <c>down</c> are the CLI, run by the extension in a visible terminal.
/// </summary>
internal sealed class WorkspaceFileHandlers(Func<WorkspaceSettings> loadSettings)
{
    public IReadOnlyDictionary<string, RpcHandler> Create() => new Dictionary<string, RpcHandler>(StringComparer.Ordinal)
    {
        ["workspace.get"] = (p, _) => Run(() => Get(p)),
        ["workspace.candidates"] = (p, _) => Run(() => Candidates(p)),
        ["workspace.add"] = (p, _) => Run(() => Add(p)),
        ["workspace.remove"] = (p, _) => Run(() => Remove(p)),
    };

    /// <summary>The scope (names of the listed AppHosts) for an optional <c>file</c> parameter; <see langword="null"/> means everything.</summary>
    public static IReadOnlySet<string>? ScopeOf(JsonElement parameters)
    {
        var file = Optional(parameters, "file");
        if (file is null)
        {
            return null;
        }

        try
        {
            return WorkspaceFileStore.Read(file).Names;
        }
        catch (WorkspaceFileException ex)
        {
            throw new RpcException(RpcErrorCodes.InvalidParams, ex.Message);
        }
    }

    private static Task<object?> Run(Func<object?> action)
    {
        try
        {
            return Task.FromResult(action());
        }
        catch (WorkspaceFileException ex)
        {
            throw new RpcException(RpcErrorCodes.InvalidParams, ex.Message);
        }
    }

    private object Get(JsonElement parameters)
    {
        var folder = Required(parameters, "folder");
        var path = WorkspaceFileStore.Find(folder);
        if (path is null)
        {
            return new { filePath = (string?)null, appHosts = Array.Empty<object>() };
        }

        var file = WorkspaceFileStore.Read(path);
        var live = new EndpointDirectoryReader(loadSettings().DirectoryPath).ReadLiveByName();
        return new
        {
            filePath = file.FilePath,
            appHosts = file.AppHosts.Select(a => new { name = a.Name, path = a.Path, shared = a.Shared, running = live.ContainsKey(a.Name) }).ToArray(),
        };
    }

    private static object Candidates(JsonElement parameters) =>
        AppHostProjectFinder.Find(Required(parameters, "folder"))
            .Select(project => new { project, suggestedName = AppHostProjectFinder.SuggestName(project) })
            .ToArray();

    private static object Add(JsonElement parameters)
    {
        var updated = WorkspaceFileEditor.Add(Required(parameters, "file"), Required(parameters, "project"), Optional(parameters, "name"));
        return new { filePath = updated.FilePath, added = updated.AppHosts[^1].Name };
    }

    private static object Remove(JsonElement parameters)
    {
        var updated = WorkspaceFileEditor.Remove(Required(parameters, "file"), Required(parameters, "name"));
        return new { filePath = updated.FilePath };
    }

    private static string Required(JsonElement parameters, string key) =>
        Optional(parameters, key) ?? throw new ArgumentException($"'{key}' is required.");

    private static string? Optional(JsonElement parameters, string key) =>
        parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;
}
