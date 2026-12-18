using System.Text.Json;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Gateway;

/// <summary>Single-instance guard: an exclusively opened lock file plus a small info file for <c>stop</c>, <c>list</c> and <c>doctor</c>.</summary>
internal sealed class GatewayLock : IDisposable
{
    private readonly FileStream _lock;
    private readonly string _infoPath;

    private GatewayLock(FileStream lockStream, string infoPath)
    {
        _lock = lockStream;
        _infoPath = infoPath;
    }

    public static string InfoPath(WorkspaceSettings settings) => Path.Combine(settings.RootPath, "gateway.json");

    /// <summary>Tries to become the single gateway of this workspace.</summary>
    public static GatewayLock? TryAcquire(WorkspaceSettings settings, int port)
    {
        DirectoryPermissions.Create(settings.RootPath);
        var lockPath = Path.Combine(settings.RootPath, "gateway.lock");
        FileStream stream;
        try
        {
            stream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            return null;
        }

        var info = new GatewayLockInfo(Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), port);
        File.WriteAllText(InfoPath(settings), JsonSerializer.Serialize(info));
        return new GatewayLock(stream, InfoPath(settings));
    }

    /// <summary>Reads the info of a running gateway; <see langword="null"/> when none is alive.</summary>
    public static GatewayLockInfo? ReadRunning(WorkspaceSettings settings)
    {
        try
        {
            var info = JsonSerializer.Deserialize<GatewayLockInfo>(File.ReadAllText(InfoPath(settings)));
            return info is not null && ProcessLiveness.IsAlive(info.Pid, info.StartUtc) ? info : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        try
        {
            File.Delete(_infoPath);
        }
        catch (IOException)
        {
        }

        _lock.Dispose();
    }
}
