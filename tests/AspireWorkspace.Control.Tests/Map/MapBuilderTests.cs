using AspireWorkspace.Control.Gateway;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Map;

[TestClass]
public sealed class MapBuilderTests
{
    private static WorkspaceSettings Settings(TempDirectory temp) =>
        WorkspaceSettings.Resolve(name => name == WorkspaceSettings.DirectoryVariable ? temp.Combine("endpoints") : null, temp.Path);

    private static ServiceEntry Entry(string name, int pid, DateTime updated, string url, params string[] references) =>
        new(name, pid, ProcessLiveness.CurrentProcessStartUtc(), updated, [new EndpointInfo("https", url)]) { References = references };

    private static Task<GatewayStats?> NoStats(WorkspaceSettings s, int p, CancellationToken c) => Task.FromResult<GatewayStats?>(null);

    private static Task<GatewayStats?> Stats(WorkspaceSettings s, int p, CancellationToken c) =>
        Task.FromResult<GatewayStats?>(new GatewayStats(60, new Dictionary<string, MapTraffic> { ["identity"] = new(120, 6, 2, 0.05) }));

    [TestMethod]
    public async Task EmptyWorkspace_HasNoGatewayAndNoNodes()
    {
        using var temp = new TempDirectory();
        var report = await MapBuilder.BuildAsync(Settings(temp), null, NoStats, CancellationToken.None);

        Assert.AreEqual(MapReport.CurrentSchemaVersion, report.SchemaVersion);
        Assert.IsFalse(report.Gateway.Running);
        Assert.AreEqual("dev.localhost", report.Gateway.Domain);
        Assert.IsEmpty(report.Services);
        Assert.IsEmpty(report.AppHosts);
        Assert.IsFalse(report.TrafficAvailable);
    }

    [TestMethod]
    public async Task Services_CarryReferences_StableUrl_AndGroupUnderTheirAppHost()
    {
        using var temp = new TempDirectory();
        var settings = Settings(temp);
        var writer = new EndpointDirectoryWriter(settings.DirectoryPath);
        writer.Write(Entry("identity", Environment.ProcessId, DateTime.UtcNow, "https://localhost:1001"));
        writer.Write(Entry("consumer", Environment.ProcessId, DateTime.UtcNow, "https://localhost:1002", "identity", "billing"));

        var report = await MapBuilder.BuildAsync(settings, null, NoStats, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "consumer", "identity" }, report.Services.Select(s => s.Name).ToArray());
        var consumer = report.Services.Single(s => s.Name == "consumer");
        CollectionAssert.AreEqual(new[] { "identity", "billing" }, consumer.References.ToArray(), "a reference to a service that is not running is kept");
        Assert.AreEqual("https://consumer.dev.localhost", consumer.StableUrl);
        var appHost = report.AppHosts.Single();
        Assert.AreEqual(Environment.ProcessId, appHost.Pid);
        CollectionAssert.AreEqual(new[] { "consumer", "identity" }, appHost.Services.ToArray());
    }

    [TestMethod]
    public async Task Fallback_IsMarkedInactive_AndOnlyTheActiveEntryGetsTraffic()
    {
        using var temp = new TempDirectory();
        var settings = Settings(temp);
        var writer = new EndpointDirectoryWriter(settings.DirectoryPath);
        using var gateway = GatewayLock.TryAcquire(settings, 443);
        Assert.IsNotNull(gateway);
        using var child = StartLongLivedProcess();
        try
        {
            var now = DateTime.UtcNow;
            writer.Write(new ServiceEntry("identity", child.Id, child.StartTime.ToUniversalTime(), now.AddMinutes(-5), [new EndpointInfo("https", "https://127.0.0.1:1999")]));
            writer.Write(Entry("identity", Environment.ProcessId, now, "https://127.0.0.1:1001"));

            var report = await MapBuilder.BuildAsync(settings, null, Stats, CancellationToken.None);

            var identity = report.Services.Where(s => s.Name == "identity").ToList();
            Assert.HasCount(2, identity);
            Assert.IsTrue(identity[0].Active);
            Assert.AreEqual(Environment.ProcessId, identity[0].AppHostPid);
            Assert.AreEqual(120, identity[0].Traffic!.Requests);
            Assert.IsFalse(identity[1].Active);
            Assert.IsNull(identity[1].Traffic);
            Assert.HasCount(2, report.AppHosts);
            Assert.IsTrue(report.TrafficAvailable);
            Assert.AreEqual(60, report.WindowSeconds);
            Assert.IsTrue(report.Gateway.Running);
            Assert.AreEqual(443, report.Gateway.Port);
        }
        finally
        {
            child.Kill();
        }
    }

    [TestMethod]
    public async Task StatsAreNotRead_WhenNoGatewayIsRunning()
    {
        using var temp = new TempDirectory();
        var settings = Settings(temp);
        new EndpointDirectoryWriter(settings.DirectoryPath).Write(Entry("identity", Environment.ProcessId, DateTime.UtcNow, "https://localhost:1001"));
        var called = false;

        var report = await MapBuilder.BuildAsync(settings, null, (s, p, c) => { called = true; return Stats(s, p, c); }, CancellationToken.None);

        Assert.IsFalse(called);
        Assert.IsFalse(report.TrafficAvailable);
        Assert.IsNull(report.Services.Single().Traffic);
    }

    [TestMethod]
    public async Task Scope_NarrowsTheMapToTheListedNames()
    {
        using var temp = new TempDirectory();
        var settings = Settings(temp);
        var writer = new EndpointDirectoryWriter(settings.DirectoryPath);
        writer.Write(Entry("identity", Environment.ProcessId, DateTime.UtcNow, "https://localhost:1001"));
        writer.Write(Entry("other", Environment.ProcessId, DateTime.UtcNow, "https://localhost:1002"));

        var report = await MapBuilder.BuildAsync(settings, new HashSet<string> { "identity" }, NoStats, CancellationToken.None);

        Assert.AreEqual("identity", report.Services.Single().Name);
        CollectionAssert.AreEqual(new[] { "identity" }, report.AppHosts.Single().Services.ToArray());
    }

    private static System.Diagnostics.Process StartLongLivedProcess()
    {
        var info = OperatingSystem.IsWindows()
            ? new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 60 127.0.0.1 >nul") { CreateNoWindow = true }
            : new System.Diagnostics.ProcessStartInfo("sleep", "60");
        return System.Diagnostics.Process.Start(info)!;
    }
}
