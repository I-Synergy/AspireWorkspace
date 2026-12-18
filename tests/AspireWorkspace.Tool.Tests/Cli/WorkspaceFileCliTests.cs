using System.Text.Json;
using AspireWorkspace.Control.Abstractions;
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

        public (int Pid, DateTime StartUtc) Start(string projectPath)
        {
            Started.Add(projectPath);
            var pid = 60000 + Started.Count;
            Alive.Add(pid);
            var name = Path.GetFileNameWithoutExtension(projectPath).Replace(".AppHost", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
            new EndpointDirectoryWriter(endpointDirectory).Write(new ServiceEntry(name, Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:1")]));
            return (pid, DateTime.UtcNow);
        }

        public bool IsAlive(int pid, DateTime startUtc) => Alive.Contains(pid);

        public void Kill(int pid) => Alive.Remove(pid);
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
            Out = new StringWriter();
            Error = new StringWriter();
            Context = new WorkspaceCliContext(() => Settings, Out, Error, new StringReader(string.Empty), new FakeTrustStore(true), () => DateTimeOffset.UtcNow,
                Processes, () => Repo, TimeSpan.FromMilliseconds(300));
        }

        public WorkspaceSettings Settings { get; }

        public string Repo { get; }

        public FakeProcesses Processes { get; }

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
        StringAssert.Contains(h.Out.ToString(), "identity: started");

        Assert.AreEqual(0, await h.RunAsync("up"));
        Assert.HasCount(2, h.Processes.Started, "a second up reuses what is running");
        StringAssert.Contains(h.Out.ToString(), "already running");

        Assert.AreEqual(0, await h.RunAsync("down"));
        Assert.IsEmpty(h.Processes.Alive);
    }

    [TestMethod]
    public async Task Up_WithoutAFile_SaysHowToCreateOne()
    {
        using var h = new Harness();

        Assert.AreEqual(1, await h.RunAsync("up"));
        StringAssert.Contains(h.Error.ToString(), "aspire-workspace add");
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
