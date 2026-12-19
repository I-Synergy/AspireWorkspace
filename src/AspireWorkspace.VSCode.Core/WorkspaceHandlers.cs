using System.Text.Json;
using AspireWorkspace.Control;
using AspireWorkspace.Control.Doctor;
using AspireWorkspace.Control.Map;
using AspireWorkspace.Control.Services;
using AspireWorkspace.VSCode.Protocol;

namespace AspireWorkspace.VSCode;

/// <summary>
/// The read-only queries of the sidecar, plus the one write it owns: <c>settings.json</c> (port, domain).
/// Everything that changes system state (trust, init, start, stop) is the CLI, run by the extension in a visible terminal.
/// </summary>
internal sealed class WorkspaceHandlers(Func<WorkspaceSettings> loadSettings, Func<DateTimeOffset> now, SettingsEditor settingsEditor)
{
    public static WorkspaceHandlers ForProcess() => new(WorkspaceSettings.Load, () => DateTimeOffset.UtcNow, SettingsEditor.ForProcess());

    public IReadOnlyDictionary<string, RpcHandler> Create()
    {
        var handlers = new Dictionary<string, RpcHandler>(StringComparer.Ordinal)
        {
            ["status"] = (_, _) => Task.FromResult<object?>(StatusReport.Create(loadSettings())),
            ["services"] = (p, _) => Task.FromResult<object?>(ServiceList.Read(loadSettings(), WorkspaceFileHandlers.ScopeOf(p))),
            ["doctor"] = DoctorAsync,
            ["map.get"] = async (p, ct) => await MapBuilder.BuildAsync(loadSettings(), WorkspaceFileHandlers.ScopeOf(p), ct).ConfigureAwait(false),
            ["settings.get"] = (_, _) => Task.FromResult<object?>(settingsEditor.Read(loadSettings())),
            ["settings.set"] = SetSettingsAsync,
        };
        foreach (var (name, handler) in new WorkspaceFileHandlers(loadSettings).Create())
        {
            handlers[name] = handler;
        }

        return handlers;
    }

    private async Task<object?> DoctorAsync(JsonElement parameters, CancellationToken cancellationToken)
    {
        var checks = await new DoctorRunner(loadSettings(), now(), WorkspaceFileHandlers.ScopeOf(parameters)).RunAsync(cancellationToken).ConfigureAwait(false);
        return DoctorReport.Create(checks);
    }

    private Task<object?> SetSettingsAsync(JsonElement parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? domain = null;
        int? port = null;
        if (parameters.ValueKind == JsonValueKind.Object)
        {
            if (parameters.TryGetProperty("domain", out var d) && d.ValueKind == JsonValueKind.String)
            {
                domain = d.GetString();
            }

            if (parameters.TryGetProperty("port", out var p))
            {
                port = p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var value)
                    ? value
                    : throw new ArgumentException("port must be an integer.");
            }
        }

        if (domain is null && port is null)
        {
            throw new ArgumentException("Give a domain and/or a port.");
        }

        var effective = loadSettings();
        settingsEditor.Write(effective, domain, port);
        return Task.FromResult<object?>(settingsEditor.Read(loadSettings()));
    }
}
