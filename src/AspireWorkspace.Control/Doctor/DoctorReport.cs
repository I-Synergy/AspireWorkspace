using System.Text.Json;
using System.Text.Json.Serialization;

namespace AspireWorkspace.Control.Doctor;

/// <summary>The machine-readable form of a <c>doctor</c> run: the contract behind <c>aspire-workspace doctor --json</c>.</summary>
/// <remarks>
/// Additive changes keep <see cref="CurrentSchemaVersion"/>; anything that renames, removes or reinterprets a field bumps it.
/// Consumers must treat an unknown schema version as "unknown", never as healthy.
/// </remarks>
internal sealed record DoctorReport(int SchemaVersion, bool Ok, IReadOnlyList<DoctorReportCheck> Checks)
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static DoctorReport Create(IReadOnlyList<DoctorCheck> checks) => new(
        CurrentSchemaVersion,
        checks.All(c => c.Status != DoctorStatus.Failed),
        [.. checks.Select(c => new DoctorReportCheck(c.Id, c.Name, c.Status, c.Detail, c.Fix))]);

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);
}

/// <summary>One check in a <see cref="DoctorReport"/>.</summary>
internal sealed record DoctorReportCheck(string Id, string Name, DoctorStatus Status, string Detail, string? Fix);
