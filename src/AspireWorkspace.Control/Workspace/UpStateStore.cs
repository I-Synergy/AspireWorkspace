using System.Text.Json;

namespace AspireWorkspace.Control.Workspace;

/// <summary>Remembers which AppHosts <c>up</c> started, in <c>up-state.json</c> in the workspace data root.</summary>
internal sealed class UpStateStore(string path)
{
    public static UpStateStore For(WorkspaceSettings settings) => new(Path.Combine(settings.RootPath, "up-state.json"));

    public IReadOnlyList<UpRecord> Read()
    {
        try
        {
            if (!File.Exists(path))
            {
                return [];
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var records = new List<UpRecord>();
            foreach (var item in document.RootElement.GetProperty("records").EnumerateArray())
            {
                records.Add(new UpRecord(
                    item.GetProperty("workspaceFile").GetString()!,
                    item.GetProperty("name").GetString()!,
                    item.GetProperty("pid").GetInt32(),
                    item.GetProperty("startUtc").GetDateTime().ToUniversalTime(),
                    item.TryGetProperty("appHostPid", out var appHostPid) ? appHostPid.GetInt32() : 0,
                    item.TryGetProperty("appHostStartUtc", out var appHostStart) ? appHostStart.GetDateTime().ToUniversalTime() : default));
            }

            return records;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    public void Write(IEnumerable<UpRecord> records)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("records");
            foreach (var record in records)
            {
                writer.WriteStartObject();
                writer.WriteString("workspaceFile", record.WorkspaceFile);
                writer.WriteString("name", record.Name);
                writer.WriteNumber("pid", record.Pid);
                writer.WriteString("startUtc", record.StartUtc);
                writer.WriteNumber("appHostPid", record.AppHostPid);
                writer.WriteString("appHostStartUtc", record.AppHostStartUtc);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, stream.ToArray());
        File.Move(temp, path, overwrite: true);
    }
}
