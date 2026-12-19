namespace AspireWorkspace.Control.Map;

[TestClass]
public sealed class GatewayStatsTests
{
    private const string Good = """{"schemaVersion":1,"windowSeconds":60,"services":{"identity":{"requests":10,"errors":1,"perSecond":0.167,"errorRate":0.1}}}""";

    [TestMethod]
    public void Parse_ReadsTheKnownShape()
    {
        var stats = GatewayStats.Parse(Good);

        Assert.IsNotNull(stats);
        Assert.AreEqual(60, stats.WindowSeconds);
        var identity = stats.Services["identity"];
        Assert.AreEqual(10, identity.Requests);
        Assert.AreEqual(1, identity.Errors);
        Assert.AreEqual(0.167, identity.PerSecond, 0.0001);
        Assert.AreEqual(0.1, identity.ErrorRate, 0.0001);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("not json")]
    [DataRow("[]")]
    [DataRow("""{"windowSeconds":60,"services":{}}""", DisplayName = "no schema version")]
    [DataRow("""{"schemaVersion":2,"windowSeconds":60,"services":{}}""", DisplayName = "unknown schema version")]
    [DataRow("""{"schemaVersion":"1","windowSeconds":60,"services":{}}""", DisplayName = "schema version is a string")]
    [DataRow("""{"schemaVersion":1,"windowSeconds":0,"services":{}}""", DisplayName = "empty window")]
    [DataRow("""{"schemaVersion":1,"windowSeconds":60,"services":[]}""", DisplayName = "services is not an object")]
    [DataRow("""{"schemaVersion":1,"windowSeconds":60,"services":{"a":{"requests":-1,"errors":0,"perSecond":0,"errorRate":0}}}""", DisplayName = "negative count")]
    [DataRow("""{"schemaVersion":1,"windowSeconds":60,"services":{"a":{"requests":1,"errors":5,"perSecond":0,"errorRate":0}}}""", DisplayName = "more errors than requests")]
    [DataRow("""{"schemaVersion":1,"windowSeconds":60,"services":{"a":{"requests":1,"errors":0,"perSecond":0,"errorRate":2}}}""", DisplayName = "error rate above 1")]
    [DataRow("""{"schemaVersion":1,"windowSeconds":60,"services":{"a":{"requests":1}}}""", DisplayName = "missing fields")]
    [DataRow("""{"schemaVersion":1,"windowSeconds":60,"services":{"a":{"requests":"1","errors":0,"perSecond":0,"errorRate":0}}}""", DisplayName = "a count is a string")]
    [DataRow("""{"schemaVersion":1,"windowSeconds":60,"services":{"a":null}}""", DisplayName = "service is null")]
    public void Parse_FailsClosed(string json) => Assert.IsNull(GatewayStats.Parse(json));

    [TestMethod]
    public void Parse_DropsNamesThatAreNotServiceNames()
    {
        var stats = GatewayStats.Parse("""{"schemaVersion":1,"windowSeconds":60,"services":{"ok":{"requests":1,"errors":0,"perSecond":0.1,"errorRate":0},"<b>x</b>":{"requests":1,"errors":0,"perSecond":0.1,"errorRate":0}}}""");

        CollectionAssert.AreEqual(new[] { "ok" }, stats!.Services.Keys.ToArray());
    }
}
