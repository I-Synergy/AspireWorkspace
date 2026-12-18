namespace AspireWorkspace.Tool.Gateway;

[TestClass]
public sealed class TrafficCountersTests
{
    private sealed class FakeTime(long seconds) : TimeProvider
    {
        public long Seconds { get; set; } = seconds;

        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(Seconds);
    }

    [TestMethod]
    public void Counts_RequestsErrorsAndRates_OverTheWindow()
    {
        var time = new FakeTime(1_000_000);
        var counters = new TrafficCounters(time, 60);
        for (var i = 0; i < 100; i++)
        {
            counters.Record("identity", isError: i % 10 == 0);
        }

        var snapshot = counters.Snapshot()["identity"];
        Assert.AreEqual(100, snapshot.Requests);
        Assert.AreEqual(10, snapshot.Errors);
        Assert.AreEqual(1.667, snapshot.PerSecond, 0.001);
        Assert.AreEqual(0.1, snapshot.ErrorRate, 0.001);
    }

    [TestMethod]
    public void OldBuckets_LeaveTheWindow()
    {
        var time = new FakeTime(1_000_000);
        var counters = new TrafficCounters(time, 60);
        counters.Record("identity", false);
        time.Seconds += 30;
        counters.Record("identity", true);
        Assert.AreEqual(2, counters.Snapshot()["identity"].Requests);

        time.Seconds += 31; // the first request is now 61 s old, the second 31 s
        var snapshot = counters.Snapshot()["identity"];
        Assert.AreEqual(1, snapshot.Requests);
        Assert.AreEqual(1, snapshot.Errors);

        time.Seconds += 60;
        Assert.AreEqual(0, counters.Snapshot()["identity"].Requests);
        Assert.AreEqual(0, counters.Snapshot()["identity"].ErrorRate);
    }

    [TestMethod]
    public void ASlotReusedAfterTheWindow_StartsFromZero()
    {
        var time = new FakeTime(1_000_000);
        var counters = new TrafficCounters(time, 60);
        counters.Record("a", false);
        time.Seconds += 60; // same slot, a minute later
        counters.Record("a", false);
        Assert.AreEqual(1, counters.Snapshot()["a"].Requests);
    }

    [TestMethod]
    public void NumberOfServices_IsBounded()
    {
        var counters = new TrafficCounters(TimeProvider.System);
        for (var i = 0; i < TrafficCounters.MaxServices + 50; i++)
        {
            counters.Record($"svc-{i}", false);
        }

        Assert.HasCount(TrafficCounters.MaxServices, counters.Snapshot());
    }

    [TestMethod]
    [DataRow("identity.dev.localhost", "dev.localhost", "identity")]
    [DataRow("IDENTITY.dev.localhost", "dev.localhost", "identity")]
    [DataRow("127.0.0.1", "dev.localhost", null)]
    [DataRow("localhost", "dev.localhost", null)]
    [DataRow("a.b.dev.localhost", "dev.localhost", null)]
    [DataRow("dev.localhost", "dev.localhost", null)]
    public void ServiceOfHost_ResolvesOnlyDirectSubdomains(string host, string domain, string? expected) =>
        Assert.AreEqual(expected, GatewayHost.ServiceOfHost(host, domain));

    [TestMethod]
    [DataRow("127.0.0.1", true)]
    [DataRow("[::1]", true)]
    [DataRow("localhost", false)]
    [DataRow("identity.dev.localhost", false)]
    [DataRow("evil.example", false)]
    [DataRow("127.0.0.1.evil.example", false)]
    public void IsLoopbackHost_AcceptsOnlyTheAddressItself(string host, bool expected) =>
        Assert.AreEqual(expected, GatewayHost.IsLoopbackHost(host));
}
