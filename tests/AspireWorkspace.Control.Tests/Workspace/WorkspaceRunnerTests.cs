using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Workspace;

[TestClass]
public sealed class WorkspaceRunnerTests
{
    private sealed class Rig : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Rig(bool publishOnStart = true)
        {
            Settings = WorkspaceSettings.Resolve(n => n == WorkspaceSettings.DirectoryVariable ? _temp.Combine("data", "endpoints") : null, _temp.Path);
            Processes = new FakeAppHostProcesses(Settings.DirectoryPath, publishOnStart);
            State = UpStateStore.For(Settings);
            Runner = new WorkspaceRunner(Settings, Processes, State, TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(20));
        }

        public WorkspaceSettings Settings { get; }

        public FakeAppHostProcesses Processes { get; }

        public UpStateStore State { get; }

        public WorkspaceRunner Runner { get; }

        public WorkspaceFile File(string project, params string[] names)
        {
            var folder = _temp.Combine(project);
            Directory.CreateDirectory(folder);
            var path = _temp.Combine(project, WorkspaceFile.DefaultFileName);
            var hosts = names.Select(n =>
            {
                var dir = _temp.Combine("apphosts", n);
                Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(Path.Combine(dir, char.ToUpperInvariant(n[0]) + n[1..] + ".AppHost.csproj"), "<Project Sdk=\"Aspire.AppHost.Sdk/13.0.0\"/>");
                return new WorkspaceAppHost(n, Path.GetRelativePath(folder, dir).Replace('\\', '/'));
            }).ToList();
            return new WorkspaceFile(path, hosts);
        }

        public void Dispose() => _temp.Dispose();
    }

    [TestMethod]
    public async Task Up_StartsMissingAppHosts_AndReusesRunningOnes()
    {
        using var rig = new Rig();
        var consumer = rig.File("consumer", "consumer", "identity");
        var other = rig.File("other", "identity");

        var first = await rig.Runner.UpAsync(other, CancellationToken.None);
        var second = await rig.Runner.UpAsync(consumer, CancellationToken.None);

        Assert.AreEqual(UpOutcome.Started, first[0].Outcome);
        CollectionAssert.AreEqual(new[] { UpOutcome.Started, UpOutcome.Reused }, second.Select(r => r.Outcome).ToArray());
        Assert.HasCount(2, rig.Processes.Started, "identity must run once, consumer once");
    }

    [TestMethod]
    public async Task Up_StartsOneAppHostAtATime_TheNextOnlyAfterTheFirstPublished()
    {
        using var rig = new Rig();
        var file = rig.File("p", "consumer", "identity");
        var firstWasPublishedWhenTheSecondStarted = false;
        rig.Processes.OnStart = project =>
        {
            if (project.Contains("Identity", StringComparison.OrdinalIgnoreCase))
            {
                firstWasPublishedWhenTheSecondStarted = new EndpointDirectoryReader(rig.Settings.DirectoryPath).ReadLiveByName().ContainsKey("consumer");
            }
        };

        var results = await rig.Runner.UpAsync(file, CancellationToken.None);

        Assert.IsTrue(firstWasPublishedWhenTheSecondStarted, "two AppHosts that build the same projects must not build at the same time");
        CollectionAssert.AreEqual(new[] { UpOutcome.Started, UpOutcome.Started }, results.Select(r => r.Outcome).ToArray());
    }

    [TestMethod]
    public async Task Up_ReportsFailed_WhenAnAppHostExitsBeforePublishing_AndStillTriesTheNext()
    {
        using var rig = new Rig();
        rig.Processes.ExitImmediately.Add("Consumer");
        var results = await rig.Runner.UpAsync(rig.File("p", "consumer", "identity"), CancellationToken.None);

        Assert.AreEqual(UpOutcome.Failed, results[0].Outcome);
        StringAssert.Contains(results[0].Detail, "exited");
        Assert.AreEqual(UpOutcome.Started, results[1].Outcome);
    }

    [TestMethod]
    public async Task Up_WaitsOnlyAsLongAsTheAppHostRuns_SoABuildErrorIsReportedAtOnce()
    {
        using var rig = new Rig();
        rig.Processes.ExitImmediately.Add("Api");
        var started = System.Diagnostics.Stopwatch.StartNew();

        var results = await rig.Runner.UpAsync(rig.File("p", "api"), CancellationToken.None);

        Assert.AreEqual(UpOutcome.Failed, results[0].Outcome);
        Assert.IsLessThan(250, started.ElapsedMilliseconds, "no waiting for the ready timeout (300 ms in this rig) when the process is already gone");
    }

    [TestMethod]
    public async Task Up_ReportsNotReady_WhenTheServiceNeverAppears()
    {
        using var rig = new Rig(publishOnStart: false);
        var results = await rig.Runner.UpAsync(rig.File("p", "api"), CancellationToken.None);

        Assert.AreEqual(UpOutcome.StartedNotReady, results[0].Outcome);
    }

    [TestMethod]
    public async Task Up_ReportsAMissingProject_AsFailed_WithoutStartingAnything()
    {
        using var rig = new Rig();
        var file = rig.File("p", "api") with { AppHosts = [new WorkspaceAppHost("api", "does/not/exist")] };

        var results = await rig.Runner.UpAsync(file, CancellationToken.None);

        Assert.AreEqual(UpOutcome.Failed, results[0].Outcome);
        Assert.IsEmpty(rig.Processes.Started);
    }

    [TestMethod]
    public async Task Down_StopsOnlyWhatThisFileStarted_AndNamesOtherUsers()
    {
        using var rig = new Rig();
        var iSynergy = rig.File("isynergy", "identity");
        var consumer = rig.File("consumer", "consumer", "identity");

        await rig.Runner.UpAsync(iSynergy, CancellationToken.None);   // starts identity
        await rig.Runner.UpAsync(consumer, CancellationToken.None);   // starts consumer, reuses identity

        var downConsumer = rig.Runner.Down(consumer);
        Assert.AreEqual(DownOutcome.Stopped, downConsumer.Single(r => r.Name == "consumer").Outcome);
        var identityKept = downConsumer.Single(r => r.Name == "identity");
        Assert.AreEqual(DownOutcome.Kept, identityKept.Outcome, "consumer reused identity, so it must not stop it");
        CollectionAssert.AreEqual(new[] { iSynergy.FilePath }, identityKept.UsedBy.ToArray());
        Assert.HasCount(1, rig.Processes.Killed.Where(pid => pid != Environment.ProcessId).ToList(), "one launcher process stopped (the fake AppHost process is always the test process)");

        var downOwner = rig.Runner.Down(iSynergy);
        Assert.AreEqual(DownOutcome.Stopped, downOwner[0].Outcome);
        Assert.HasCount(2, rig.Processes.Killed.Where(pid => pid != Environment.ProcessId).ToList());
        Assert.IsEmpty(rig.State.Read());
    }

    [TestMethod]
    public async Task Down_MentionsOtherProjectsThatStillUseTheAppHostBeingStopped()
    {
        using var rig = new Rig();
        var owner = rig.File("owner", "identity");
        var user = rig.File("user", "identity");
        await rig.Runner.UpAsync(owner, CancellationToken.None);
        await rig.Runner.UpAsync(user, CancellationToken.None);

        var result = rig.Runner.Down(owner).Single();

        Assert.AreEqual(DownOutcome.Stopped, result.Outcome);
        CollectionAssert.AreEqual(new[] { user.FilePath }, result.UsedBy.ToArray());
    }

    [TestMethod]
    public async Task Down_AlsoStopsTheAppHostProcessThatTheLauncherHandedOverTo()
    {
        using var rig = new Rig();
        var file = rig.File("repo", "consumer");
        await rig.Runner.UpAsync(file, CancellationToken.None);
        var record = rig.State.Read().Single();
        Assert.AreEqual(Environment.ProcessId, record.AppHostPid, "up remembers the process that published the service");

        // 'dotnet run' hands the AppHost to the Aspire CLI and may be gone, while the AppHost keeps running
        rig.Processes.Alive.Clear();

        var result = rig.Runner.Down(file).Single();

        Assert.AreEqual(DownOutcome.Stopped, result.Outcome, "the AppHost still runs, so it must be stopped and not reported as gone");
        CollectionAssert.Contains(rig.Processes.Killed, Environment.ProcessId);
    }
}
