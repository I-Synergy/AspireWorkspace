using AspireWorkspace.Endpoints;
using AspireWorkspace.Tool.Gateway;

namespace AspireWorkspace.Tool.Gateway;

[TestClass]
public sealed class RouteTableTests
{
    private static ServiceEntry Entry(string name, int pid, DateTime updated, string url) =>
        new(name, pid, DateTime.UtcNow, updated, [new EndpointInfo("https", url)]);

    private static IReadOnlyDictionary<string, IReadOnlyList<ServiceEntry>> Live(params ServiceEntry[] entries) =>
        entries.GroupBy(e => e.Name).ToDictionary(g => g.Key, g => (IReadOnlyList<ServiceEntry>)g.OrderByDescending(e => e.UpdatedUtc).ToList());

    [TestMethod]
    public void BuildsHostRouteAndClusterPerService()
    {
        var table = RouteTable.Build(Live(Entry("identity", 1, DateTime.UtcNow, "https://localhost:5001/")), "dev.localhost");
        Assert.HasCount(1, table.Routes);
        Assert.AreEqual("identity.dev.localhost", table.Routes[0].Match.Hosts![0]);
        Assert.AreEqual("https://localhost:5001", table.Clusters[0].Destinations!["d000"].Address);
        Assert.AreEqual("true", table.Routes[0].Transforms![0]["RequestHeaderOriginalHost"]);
    }

    [TestMethod]
    public void NewestEntryIsFirstDestination_OlderOnesAreFallbacks()
    {
        var now = DateTime.UtcNow;
        var table = RouteTable.Build(Live(Entry("api", 1, now.AddMinutes(-1), "https://localhost:1"), Entry("api", 2, now, "https://localhost:2")), "dev.localhost");
        var destinations = table.Clusters[0].Destinations!;
        Assert.AreEqual("https://localhost:2", destinations["d000"].Address);
        Assert.AreEqual("https://localhost:1", destinations["d001"].Address);
        Assert.AreEqual(RouteTable.FirstAlphabetical, table.Clusters[0].LoadBalancingPolicy);
    }

    [TestMethod]
    public void NonLoopbackDestinations_AreSkipped_AndReported()
    {
        var table = RouteTable.Build(Live(Entry("evil", 1, DateTime.UtcNow, "https://example.com:443"), Entry("ok", 2, DateTime.UtcNow, "https://127.0.0.1:5000")), "dev.localhost");
        CollectionAssert.AreEqual(new[] { "ok" }, table.ServiceNames.ToArray());
        Assert.HasCount(1, table.Skipped);
        StringAssert.Contains(table.Skipped[0], "not loopback");
    }

    [TestMethod]
    [DataRow("https://localhost:1", true)]
    [DataRow("https://127.0.0.1:1", true)]
    [DataRow("https://[::1]:1", true)]
    [DataRow("https://api.localhost:1", true)]
    [DataRow("https://10.0.0.5:1", false)]
    [DataRow("https://localhost.evil.com:1", false)]
    public void LoopbackDetection(string url, bool expected) => Assert.AreEqual(expected, LoopbackAddress.IsLoopback(new Uri(url)));

    [TestMethod]
    public void Signature_ChangesWhenPortChanges()
    {
        var a = RouteTable.Build(Live(Entry("x", 1, DateTime.UtcNow, "https://localhost:1")), "dev.localhost");
        var b = RouteTable.Build(Live(Entry("x", 1, DateTime.UtcNow, "https://localhost:2")), "dev.localhost");
        Assert.AreNotEqual(a.Signature, b.Signature);
    }
}
