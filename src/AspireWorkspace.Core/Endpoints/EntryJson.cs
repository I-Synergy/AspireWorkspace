using System.Text.Json;

namespace AspireWorkspace.Endpoints;

internal static class EntryJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
}
