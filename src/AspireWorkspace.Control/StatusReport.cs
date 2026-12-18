using System.Text.Json;
using AspireWorkspace.Certificates;
using AspireWorkspace.Control.Gateway;

namespace AspireWorkspace.Control;

/// <summary>The machine-readable gateway and workspace state: the contract behind <c>aspire-workspace status --json</c>.</summary>
/// <remarks>
/// Read-only snapshot (no probing of the network, no writes). Additive changes keep <see cref="CurrentSchemaVersion"/>;
/// renaming, removing or reinterpreting a field bumps it. Consumers must treat an unknown schema version as "unknown".
/// </remarks>
internal sealed record StatusReport(
    int SchemaVersion,
    string Domain,
    int Port,
    int CrlPort,
    string Directory,
    StatusGateway Gateway,
    StatusCa Ca)
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static StatusReport Create(WorkspaceSettings settings)
    {
        var running = GatewayLock.ReadRunning(settings);
        var store = new WorkspaceCertificateStore(settings.CertificatesPath);
        var certificates = store.Inspect(settings.Domain, settings.CrlPort);
        return new StatusReport(
            CurrentSchemaVersion,
            settings.Domain,
            settings.GatewayPort,
            settings.CrlPort,
            settings.DirectoryPath,
            new StatusGateway(running is not null, running?.Pid, running?.Port, running is null ? null : DateTime.SpecifyKind(running.StartUtc, DateTimeKind.Utc)),
            new StatusCa(certificates.CaExists, certificates.CaNotAfter, SystemTrust.IsTrusted(store)));
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);
}

/// <summary>The gateway process, from its liveness-checked lock file.</summary>
internal sealed record StatusGateway(bool Running, int? Pid, int? Port, DateTime? StartUtc);

/// <summary>The workspace CA. <c>Trusted</c> is <see langword="null"/> when there is no certificate to check.</summary>
internal sealed record StatusCa(bool Exists, DateTimeOffset? NotAfter, bool? Trusted);
