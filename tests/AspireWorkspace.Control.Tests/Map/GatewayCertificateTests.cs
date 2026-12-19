using System.Net.Security;
using AspireWorkspace.Certificates;

namespace AspireWorkspace.Control.Map;

[TestClass]
public sealed class GatewayCertificateTests
{
    private const SslPolicyErrors NameMismatch = SslPolicyErrors.RemoteCertificateNameMismatch;

    [TestMethod]
    public void OwnLeaf_IsAccepted_WithOrWithoutTheNameMismatchOfTheLoopbackAddress()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure("dev.localhost");
        using var ca = store.LoadCaCertificate();
        using var leaf = store.LoadServerCertificate();

        Assert.IsTrue(GatewayStatsClient.IsWorkspaceCertificate(leaf, SslPolicyErrors.None, ca, "dev.localhost"));
        Assert.IsTrue(GatewayStatsClient.IsWorkspaceCertificate(leaf, NameMismatch, ca, "dev.localhost"));
        Assert.IsTrue(GatewayStatsClient.IsWorkspaceCertificate(leaf, NameMismatch | SslPolicyErrors.RemoteCertificateChainErrors, ca, "dev.localhost"), "an untrusted-by-system CA shows up as a chain error; the custom root decides");
    }

    [TestMethod]
    public void LeafOfAnotherCa_IsRejected_EvenForTheSameDomain()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure("dev.localhost");
        using var foreign = new TempDirectory();
        var foreignStore = new WorkspaceCertificateStore(foreign.Combine("certs"));
        foreignStore.Ensure("dev.localhost");
        using var ca = store.LoadCaCertificate();
        using var foreignLeaf = foreignStore.LoadServerCertificate();

        Assert.IsFalse(GatewayStatsClient.IsWorkspaceCertificate(foreignLeaf, NameMismatch | SslPolicyErrors.RemoteCertificateChainErrors, ca, "dev.localhost"));
    }

    [TestMethod]
    public void LeafForAnotherDomain_IsRejected()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure("dev.localhost");
        using var ca = store.LoadCaCertificate();
        using var leaf = store.LoadServerCertificate();

        Assert.IsFalse(GatewayStatsClient.IsWorkspaceCertificate(leaf, NameMismatch, ca, "corp.localhost"));
    }

    [TestMethod]
    public void MissingCertificate_AndOtherPolicyErrors_AreRejected()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure("dev.localhost");
        using var ca = store.LoadCaCertificate();
        using var leaf = store.LoadServerCertificate();

        Assert.IsFalse(GatewayStatsClient.IsWorkspaceCertificate(null, SslPolicyErrors.None, ca, "dev.localhost"));
        Assert.IsFalse(GatewayStatsClient.IsWorkspaceCertificate(leaf, SslPolicyErrors.RemoteCertificateNotAvailable, ca, "dev.localhost"));
    }
}
