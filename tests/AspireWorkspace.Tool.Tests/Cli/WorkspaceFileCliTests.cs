using System.Text.Json;
using AspireWorkspace.Control.Abstractions;
using AspireWorkspace.Control.Gateway;
using AspireWorkspace.Control.Workspace;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Tool.Cli;

[TestClass]
public sealed class WorkspaceFileCliTests
{
    private sealed class FakeProcesses(string endpointDirectory) : IAppHostProcesses
    {
        public List<string> Started { get; } = [];

        public HashSet<int> Alive { get; } = [];

        private readonly Dictionary<int, string> _names = [];

        public (int Pid, DateTime StartUtc) Start(string projectPath)
        {
            Started.Add(projectPath);
            var pid = 60000 + Started.Count;
            Alive.Add(pid);
            var name = Path.GetFileNameWithoutExtension(projectPath).Replace(".AppHost", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
            _names[pid] = name;
            new EndpointDirectoryWriter(endpointDirectory).Write(new ServiceEntry(name, Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:1")]));
            return (pid, DateTime.UtcNow);
        }

        public bool IsAlive(int pid, DateTime startUtc) => Alive.Contains(pid);

        public void Kill(int pid)
        {
            Alive.Remove(pid);
            if (_names.TryGetValue(pid, out var name))
            {
                new EndpointDirectoryWriter(endpointDirectory).Remove(name, Environment.ProcessId); // a stopped AppHost no longer publishes its service
            }
        }
    }

    private sealed class FakeGateway(WorkspaceSettings settings) : IGatewayProcess
    {
        public int Started { get; set; }

        public bool FailToStart { get; set; }

        public List<int> Killed { get; } = [];

        public HashSet<int> Alive { get; } = [];

        public (int Pid, DateTime StartUtc) Start()
        {
            Started++;
            if (FailToStart)
            {
                return (70000 + Started, DateTime.UtcNow); // never alive, never ready
            }

            Alive.Add(70000 + Started);
            Directory.CreateDirectory(settings.RootPath);
            File.WriteAllText(GatewayLock.InfoPath(settings), JsonSerializer.Serialize(new GatewayLockInfo(Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), settings.GatewayPort)));
            return (70000 + Started, DateTime.UtcNow);
        }

        public bool IsAlive(int pid, DateTime startUtc) => Alive.Contains(pid);

        public void Kill(int pid)
        {
            Killed.Add(pid);
            Alive.Remove(pid);
            File.Delete(GatewayLock.InfoPath(settings));
        }
    }

    private sealed class Harness : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Harness()
        {
            Settings = WorkspaceSettings.Resolve(n => n == WorkspaceSettings.DirectoryVariable ? _temp.Combine("data", "endpoints") : null, _temp.Combine("data"));
            Repo = _temp.Combine("repo");
            Directory.CreateDirectory(Repo);
            Processes = new FakeProcesses(Settings.DirectoryPath);
            Gateway = new FakeGateway(Settings);
            Out = new StringWriter();
            Error = new StringWriter();
            Context = new WorkspaceCliContext(() => Settings, Out, Error, new StringReader(string.Empty), new FakeTrustStore(true), () => DateTimeOffset.UtcNow,
                Processes, () => Repo, TimeSpan.FromMilliseconds(300), Gateway, TimeSpan.FromMilliseconds(300));
        }

        public WorkspaceSettings Settings { get; }

        public string Repo { get; }

        public FakeProcesses Processes { get; }

        public FakeGateway Gateway { get; }

        public StringWriter Out { get; }

        public StringWriter Error { get; }

        public WorkspaceCliContext Context { get; }

        public string AppHost(string folder, string project)
        {
            var dir = Path.Combine(_temp.Path, folder);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, project + ".csproj"), "<Project Sdk=\"Aspire.AppHost.Sdk/13.0.0\"/>");
            return dir;
        }

        public Task<int> RunAsync(params string[] args) => WorkspaceCli.RunAsync(args, Context);

        public void Dispose() => _temp.Dispose();
    }

    [TestMethod]
    public async Task Add_Up_Down_RoundTrip_StopsOnlyWhatItStarted()
    {
        using var h = new Harness();
        var consumer = h.AppHost("repo/Consumer.AppHost", "Consumer.AppHost");
        var identity = h.AppHost("identity/Identity.AppHost", "Identity.AppHost");

        Assert.AreEqual(0, await h.RunAsync("add", consumer));
        Assert.AreEqual(0, await h.RunAsync("add", identity));
        Assert.IsTrue(File.Exists(Path.Combine(h.Repo, WorkspaceFile.DefaultFileName)));

        Assert.AreEqual(0, await h.RunAsync("up"));
        Assert.HasCount(2, h.Processes.Started);
        Assert.AreEqual(1, h.Gateway.Started, "up starts the gateway when none runs");
        StringAssert.Contains(h.Out.ToString(), "identity: started");

        Assert.AreEqual(0, await h.RunAsync("up"));
        Assert.HasCount(2, h.Processes.Started, "a second up reuses what is running");
        Assert.AreEqual(1, h.Gateway.Started, "a second up reuses the running gateway");
        StringAssert.Contains(h.Out.ToString(), "already running");

        Assert.AreEqual(0, await h.RunAsync("down"));
        Assert.IsEmpty(h.Processes.Alive);
        Assert.HasCount(1, h.Gateway.Killed, "down stops the gateway that up started");
    }

    [TestMethod]
    public async Task Up_WithoutAFile_StartsOnlyTheGateway_AndSaysHowToAddAnAppHost()
    {
        using var h = new Harness();

        Assert.AreEqual(0, await h.RunAsync("up"));
        Assert.AreEqual(1, h.Gateway.Started);
        Assert.IsEmpty(h.Processes.Started);
        StringAssert.Contains(h.Out.ToString(), "aspire-workspace add");

        Assert.AreEqual(0, await h.RunAsync("down"));
        Assert.HasCount(1, h.Gateway.Killed);
    }

    [TestMethod]
    public async Task Up_StopsBeforeTheAppHosts_WhenTheGatewayCannotStart()
    {
        using var h = new Harness();
        var consumer = h.AppHost("repo/Consumer.AppHost", "Consumer.AppHost");
        Assert.AreEqual(0, await h.RunAsync("add", consumer));
        h.Gateway.FailToStart = true;

        Assert.AreEqual(1, await h.RunAsync("up"));
        Assert.IsEmpty(h.Processes.Started, "no AppHost starts without a gateway");
    }

    [TestMethod]
    public async Task Down_KeepsAGatewayTheUserStarted()
    {
        using var h = new Harness();
        var consumer = h.AppHost("repo/Consumer.AppHost", "Consumer.AppHost");
        Assert.AreEqual(0, await h.RunAsync("add", consumer));
        h.Gateway.Start(); // the user started it by hand, before 'up'
        h.Gateway.Started = 0;

        Assert.AreEqual(0, await h.RunAsync("up"));
        Assert.AreEqual(0, h.Gateway.Started);
        Assert.AreEqual(0, await h.RunAsync("down"));
        Assert.IsEmpty(h.Gateway.Killed);
        StringAssert.Contains(h.Out.ToString(), "not started by 'up'");
    }

    [TestMethod]
    public async Task ListAndDoctor_WithFile_OnlyConsiderTheListedAppHosts()
    {
        using var h = new Harness();
        var writer = new EndpointDirectoryWriter(h.Settings.DirectoryPath);
        foreach (var name in new[] { "mine", "unrelated" })
        {
            writer.Write(new ServiceEntry(name, Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:1")]));
        }

        var file = Path.Combine(h.Repo, WorkspaceFile.DefaultFileName);
        File.WriteAllText(file, "{\"version\":1,\"appHosts\":[{\"name\":\"mine\",\"path\":\"x\"},{\"name\":\"notrunning\",\"path\":\"y\"}]}");

        Assert.AreEqual(0, await h.RunAsync("list", "--json", "--file", file));
        using var rows = JsonDocument.Parse(h.Out.ToString());
        CollectionAssert.AreEqual(new[] { "mine" }, rows.RootElement.EnumerateArray().Select(r => r.GetProperty("name").GetString()).ToArray());

        h.Out.GetStringBuilder().Clear();
        await h.RunAsync("doctor", "--file", file);
        var doctor = h.Out.ToString();
        StringAssert.Contains(doctor, "Service notrunning");
        Assert.DoesNotContain("unrelated", doctor);
    }

    [TestMethod]
    public async Task Add_Fails_ForAFolderWithoutAnAppHost()
    {
        using var h = new Harness();
        Directory.CreateDirectory(Path.Combine(h.Repo, "empty"));

        Assert.AreEqual(1, await h.RunAsync("add", "empty"));
        StringAssert.Contains(h.Error.ToString(), "No Aspire AppHost project");
    }
}
