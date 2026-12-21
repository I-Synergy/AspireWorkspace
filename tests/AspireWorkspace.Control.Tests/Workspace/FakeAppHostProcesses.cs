using AspireWorkspace.Control.Abstractions;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Workspace;

/// <summary>Pretends to start AppHosts: "starting" one publishes its service in the endpoint directory under the current process id.</summary>
internal sealed class FakeAppHostProcesses(string endpointDirectory, bool publishOnStart = true) : IAppHostProcesses
{
    private int _next = 50000;

    public List<string> Started { get; } = [];

    public HashSet<int> Alive { get; } = [];

    /// <summary>The AppHost processes that published a service. In reality this is not the process that was started (see <see cref="UpRecord.AppHostPid"/>); the fake publishes as the test process.</summary>
    public HashSet<int> AppHostAlive { get; } = [];

    public List<int> Killed { get; } = [];

    /// <summary>Runs at the start of every <see cref="Start"/>, before anything is published.</summary>
    public Action<string>? OnStart { get; set; }

    /// <summary>Projects whose process "exits" at once, like an AppHost that fails to build.</summary>
    public HashSet<string> ExitImmediately { get; } = [];

    public (int Pid, DateTime StartUtc) Start(string projectPath)
    {
        OnStart?.Invoke(projectPath);
        Started.Add(projectPath);
        var pid = _next++;
        if (ExitImmediately.Any(e => projectPath.Contains(e, StringComparison.OrdinalIgnoreCase)))
        {
            return (pid, DateTime.UtcNow);
        }

        Alive.Add(pid);
        if (publishOnStart)
        {
            var name = Path.GetFileNameWithoutExtension(projectPath).Replace(".AppHost", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
            // the entry belongs to the test process so that the liveness check treats it as a live AppHost
            AppHostAlive.Add(Environment.ProcessId);
            new EndpointDirectoryWriter(endpointDirectory).Write(new ServiceEntry(name, Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:1")]));
        }

        return (pid, DateTime.UtcNow);
    }

    public bool IsAlive(int pid, DateTime startUtc) => Alive.Contains(pid) || AppHostAlive.Contains(pid);

    public void Kill(int pid)
    {
        Killed.Add(pid);
        Alive.Remove(pid);
        AppHostAlive.Remove(pid);
    }
}
