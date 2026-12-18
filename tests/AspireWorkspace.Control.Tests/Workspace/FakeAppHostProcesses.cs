using AspireWorkspace.Control.Abstractions;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Workspace;

/// <summary>Pretends to start AppHosts: "starting" one publishes its service in the endpoint directory under the current process id.</summary>
internal sealed class FakeAppHostProcesses(string endpointDirectory, bool publishOnStart = true) : IAppHostProcesses
{
    private int _next = 50000;

    public List<string> Started { get; } = [];

    public HashSet<int> Alive { get; } = [];

    public List<int> Killed { get; } = [];

    public (int Pid, DateTime StartUtc) Start(string projectPath)
    {
        Started.Add(projectPath);
        var pid = _next++;
        Alive.Add(pid);
        if (publishOnStart)
        {
            var name = Path.GetFileNameWithoutExtension(projectPath).Replace(".AppHost", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
            // the entry belongs to the test process so that the liveness check treats it as a live AppHost
            new EndpointDirectoryWriter(endpointDirectory).Write(new ServiceEntry(name, Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:1")]));
        }

        return (pid, DateTime.UtcNow);
    }

    public bool IsAlive(int pid, DateTime startUtc) => Alive.Contains(pid);

    public void Kill(int pid)
    {
        Killed.Add(pid);
        Alive.Remove(pid);
    }
}
