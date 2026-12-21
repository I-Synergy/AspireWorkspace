using System.Text.Json;
using AspireWorkspace.Control.Abstractions;
using AspireWorkspace.Control.Gateway;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Workspace;

/// <summary>
/// Pretends to start the gateway: "starting" it writes <c>gateway.json</c> under the test process, which is what a running gateway looks like to
/// <see cref="GatewayLock.ReadRunning"/>.
/// </summary>
internal sealed class FakeGatewayProcess(WorkspaceSettings settings) : IGatewayProcess
{
    private int _next = 70000;

    public int Started { get; private set; }

    public List<int> Killed { get; } = [];

    public HashSet<int> Alive { get; } = [];

    /// <summary>The process "exits" at once, like a gateway whose port is taken.</summary>
    public bool ExitImmediately { get; set; }

    /// <summary>The process stays alive but never reports ready.</summary>
    public bool NeverReady { get; set; }

    public (int Pid, DateTime StartUtc) Start()
    {
        Started++;
        var pid = _next++;
        if (!ExitImmediately)
        {
            Alive.Add(pid);
        }

        if (!ExitImmediately && !NeverReady)
        {
            WriteRunning();
        }

        return (pid, DateTime.UtcNow);
    }

    /// <summary>Makes <see cref="GatewayLock.ReadRunning"/> see a gateway, as if the user had started one by hand.</summary>
    public void WriteRunning()
    {
        Directory.CreateDirectory(settings.RootPath);
        File.WriteAllText(GatewayLock.InfoPath(settings), JsonSerializer.Serialize(new GatewayLockInfo(Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), settings.GatewayPort)));
    }

    public bool IsAlive(int pid, DateTime startUtc) => Alive.Contains(pid);

    public void Kill(int pid)
    {
        Killed.Add(pid);
        Alive.Remove(pid);
        File.Delete(GatewayLock.InfoPath(settings));
    }
}
