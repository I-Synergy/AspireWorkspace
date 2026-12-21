using System.Text.Json;

namespace AspireWorkspace.Control.Workspace;

/// <summary>Remembers the gateway <c>up</c> started, in <c>up-gateway.json</c> in the workspace data root. A gateway the user started is never recorded.</summary>
internal sealed class UpGatewayStore(string path)
{
    public static UpGatewayStore For(WorkspaceSettings settings) => new(Path.Combine(settings.RootPath, "up-gateway.json"));

    public UpGatewayRecord? Read()
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return new UpGatewayRecord(
                document.RootElement.GetProperty("pid").GetInt32(),
                document.RootElement.GetProperty("startUtc").GetDateTime().ToUniversalTime());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    public void Write(UpGatewayRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new { pid = record.Pid, startUtc = record.StartUtc }));
        File.Move(temp, path, overwrite: true);
    }

    public void Clear()
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // nothing to forget, or it cannot be removed now; Read() ignores a stale record whose process is gone
        }
    }
}
