namespace AspireWorkspace;

[TestClass]
public sealed class StableUrlTests
{
    [TestMethod]
    public void Port443_IsOmitted() => Assert.AreEqual("https://identity.dev.localhost", StableUrl.Build("identity", "dev.localhost", 443));

    [TestMethod]
    public void OtherPorts_AreIncluded() => Assert.AreEqual("https://api.dev.localhost:8443", StableUrl.Build("api", "dev.localhost", 8443));

    [TestMethod]
    [DataRow("")]
    [DataRow("Upper")]
    [DataRow("-bad")]
    [DataRow("a.b")]
    [DataRow("../x")]
    public void InvalidNames_AreRejected(string name) => Assert.Throws<ArgumentException>(() => StableUrl.Build(name, "dev.localhost", 443));

    [TestMethod]
    public void InvalidPort_IsRejected() => Assert.Throws<ArgumentOutOfRangeException>(() => StableUrl.Build("a", "dev.localhost", 0));
}
