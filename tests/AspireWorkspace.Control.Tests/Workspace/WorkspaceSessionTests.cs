using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Workspace;

[TestClass]
public sealed class WorkspaceSessionTests
{
    private sealed class Rig : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Rig()
        {
            Settings = WorkspaceSettings.Resolve(n => n == WorkspaceSettings.DirectoryVariable ? _temp.Combine("data", "endpoints") : null, _temp.Combine("data"));
            Gateway = new FakeGatewayProcess(Settings);
            State = UpGatewayStore.For(Settings);
            Session = new WorkspaceSession(Settings, Gateway, State, TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(20));
        }

        public WorkspaceSettings Settings { get; }

        public FakeGatewayProcess Gateway { get; }

        public UpGatewayStore State { get; }

        public WorkspaceSession Session { get; }

        public void PublishService(string name) =>
            new EndpointDirectoryWriter(Settings.DirectoryPath).Write(new ServiceEntry(name, Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:1")]));

        public void Dispose() => _temp.Dispose();
    }

    [TestMethod]
    public async Task EnsureGateway_StartsItWhenNoneRuns_AndRemembersIt()
    {
        using var rig = new Rig();

        var result = await rig.Session.EnsureGatewayAsync(CancellationToken.None);

        Assert.IsTrue(result.Ok);
        Assert.AreEqual(1, rig.Gateway.Started);
        Assert.IsNotNull(rig.State.Read(), "up must remember it started the gateway, so that down may stop it");
    }

    [TestMethod]
    public async Task EnsureGateway_LeavesARunningGatewayAlone_AndDoesNotClaimIt()
    {
        using var rig = new Rig();
        rig.Gateway.WriteRunning();

        var result = await rig.Session.EnsureGatewayAsync(CancellationToken.None);

        Assert.IsTrue(result.Ok);
        Assert.AreEqual(0, rig.Gateway.Started);
        Assert.IsNull(rig.State.Read(), "a gateway the user started is not ours to stop");
    }

    [TestMethod]
    public async Task EnsureGateway_Fails_WhenTheGatewayExitsAtOnce()
    {
        using var rig = new Rig();
        rig.Gateway.ExitImmediately = true;

        var result = await rig.Session.EnsureGatewayAsync(CancellationToken.None);

        Assert.IsFalse(result.Ok);
        StringAssert.Contains(result.Detail, "exited");
        Assert.IsNull(rig.State.Read());
    }

    [TestMethod]
    public async Task EnsureGateway_Fails_WhenTheGatewayNeverReportsReady()
    {
        using var rig = new Rig();
        rig.Gateway.NeverReady = true;

        var result = await rig.Session.EnsureGatewayAsync(CancellationToken.None);

        Assert.IsFalse(result.Ok);
        StringAssert.Contains(result.Detail, "ready");
    }

    [TestMethod]
    public async Task StopGateway_StopsTheOneUpStarted_WhenNothingElseIsPublished()
    {
        using var rig = new Rig();
        await rig.Session.EnsureGatewayAsync(CancellationToken.None);

        var result = rig.Session.StopGatewayStartedByUp();

        Assert.IsTrue(result.Stopped);
        Assert.HasCount(1, rig.Gateway.Killed);
        Assert.IsNull(rig.State.Read());
    }

    [TestMethod]
    public async Task StopGateway_LeavesItRunning_WhileAnotherServiceIsPublished()
    {
        using var rig = new Rig();
        await rig.Session.EnsureGatewayAsync(CancellationToken.None);
        rig.PublishService("identity");

        var result = rig.Session.StopGatewayStartedByUp();

        Assert.IsFalse(result.Stopped);
        StringAssert.Contains(result.Detail, "identity");
        Assert.IsEmpty(rig.Gateway.Killed);
    }

    [TestMethod]
    public void StopGateway_NeverStopsAGatewayTheUserStarted()
    {
        using var rig = new Rig();
        rig.Gateway.WriteRunning();

        var result = rig.Session.StopGatewayStartedByUp();

        Assert.IsFalse(result.Stopped);
        StringAssert.Contains(result.Detail, "not started by 'up'");
        Assert.IsEmpty(rig.Gateway.Killed);
    }

    [TestMethod]
    public async Task StopGateway_ForgetsARecordWhoseProcessIsGone()
    {
        using var rig = new Rig();
        await rig.Session.EnsureGatewayAsync(CancellationToken.None);
        rig.Gateway.Alive.Clear();

        var result = rig.Session.StopGatewayStartedByUp();

        Assert.IsFalse(result.Stopped);
        Assert.IsNull(rig.State.Read());
    }
}
