using System.Security.Cryptography.X509Certificates;

namespace AspireWorkspace.Certificates;

[TestClass]
public sealed class WorkspaceCertificateStoreTests
{
    private const string Domain = "dev.localhost";

    [TestMethod]
    public void Ensure_CreatesCaLeafAndCrl()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        var outcome = store.Ensure(Domain);

        Assert.AreEqual(EnsureOutcomes.CaCreated | EnsureOutcomes.LeafIssued | EnsureOutcomes.CrlWritten, outcome);
        foreach (var file in new[] { store.CaCertificatePath, store.CaKeyPath, store.LeafCertificatePath, store.LeafKeyPath, store.CrlPath })
        {
            Assert.IsTrue(File.Exists(file), file);
        }

        var status = store.Inspect(Domain);
        Assert.IsTrue(status.CaMatchesDomain && status.LeafMatchesDomain);
        Assert.IsNotNull(status.CrlNextUpdate);
    }

    [TestMethod]
    public void Ensure_IsIdempotent_AndKeepsTheCa()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure(Domain);
        var before = File.ReadAllText(store.CaCertificatePath);
        Assert.AreEqual(EnsureOutcomes.None, store.Ensure(Domain));
        Assert.AreEqual(before, File.ReadAllText(store.CaCertificatePath));
    }

    [TestMethod]
    public void Leaf_HasWildcardAndApexSans_AndValidity()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        var now = DateTimeOffset.UtcNow;
        store.Ensure(Domain, now: now);
        using var leaf = store.LoadServerCertificate();

        Assert.IsTrue(leaf.HasPrivateKey);
        var names = leaf.Extensions.OfType<X509SubjectAlternativeNameExtension>().Single().EnumerateDnsNames().ToArray();
        CollectionAssert.AreEquivalent(new[] { "*.dev.localhost", "dev.localhost" }, names);
        Assert.IsTrue(leaf.NotBefore.ToUniversalTime() <= now.UtcDateTime);
        Assert.IsTrue(leaf.NotAfter.ToUniversalTime() > now.UtcDateTime.AddDays(300));
        Assert.IsTrue(leaf.NotAfter.ToUniversalTime() < now.UtcDateTime.AddDays(400));
        Assert.IsNotNull(leaf.Extensions["2.5.29.31"], "CRL distribution point");
    }

    [TestMethod]
    public void Chain_BuildsWithCustomTrustStore_AndFailsWithoutIt()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure(Domain);
        using var leaf = store.LoadServerCertificate();
        using var ca = store.LoadCaCertificate();

        using var trusted = new X509Chain();
        trusted.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        trusted.ChainPolicy.CustomTrustStore.Add(ca);
        trusted.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        Assert.IsTrue(trusted.Build(leaf), string.Join("; ", trusted.ChainStatus.Select(s => s.StatusInformation)));

        using var other = new TempDirectory();
        var otherStore = new WorkspaceCertificateStore(other.Combine("certs"));
        otherStore.Ensure(Domain);
        using var otherCa = otherStore.LoadCaCertificate();
        using var untrusted = new X509Chain();
        untrusted.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        untrusted.ChainPolicy.CustomTrustStore.Add(otherCa);
        untrusted.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        Assert.IsFalse(untrusted.Build(leaf));
    }

    [TestMethod]
    public void Chain_WithOnlineRevocation_SucceedsThroughServedCrl_OnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Revocation behaviour of the local CRL is verified on Windows CryptoAPI only.");
        }

        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        using var server = new CrlServer(() => File.ReadAllBytes(store.CrlPath));
        store.Ensure(Domain, server.Port);
        Assert.IsTrue(BuildOnline(store, out var detail), detail);
    }

    [TestMethod]
    public void Chain_WithOnlineRevocation_FailsWhenNothingServesTheCrl_OnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows CryptoAPI only.");
        }

        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        int closedPort;
        using (var probe = new CrlServer(() => []))
        {
            closedPort = probe.Port;
        }

        store.Ensure(Domain, closedPort);
        Assert.IsFalse(BuildOnline(store, out _), "proves the served CRL is what makes revocation succeed");
    }

    private static bool BuildOnline(WorkspaceCertificateStore store, out string detail)
    {
        using var leaf = store.LoadServerCertificate();
        using var ca = store.LoadCaCertificate();
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(ca);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.Online;
        chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
        chain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.FromSeconds(5);
        var ok = chain.Build(leaf);
        detail = string.Join("; ", chain.ChainStatus.Select(s => s.Status + " " + s.StatusInformation));
        return ok;
    }

    [TestMethod]
    public void ChangingDomain_CreatesNewCa()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure(Domain);
        var outcome = store.Ensure("corp.localhost");
        Assert.IsTrue(outcome.HasFlag(EnsureOutcomes.CaCreated));
        Assert.IsTrue(store.Inspect("corp.localhost").LeafMatchesDomain);
    }

    [TestMethod]
    public void ExpiringLeaf_IsReissuedByTheSameCa_WithoutNewTrust()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure(Domain);
        var caBefore = File.ReadAllText(store.CaCertificatePath);
        var outcome = store.Ensure(Domain, now: DateTimeOffset.UtcNow.AddDays(340));
        Assert.AreEqual(EnsureOutcomes.LeafIssued | EnsureOutcomes.CrlWritten, outcome & ~EnsureOutcomes.None);
        Assert.AreEqual(caBefore, File.ReadAllText(store.CaCertificatePath));
    }

    [TestMethod]
    public void NameConstraints_BlockCertificatesOutsideTheDomain()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure(Domain);
        using var ca = X509Certificate2.CreateFromPemFile(store.CaCertificatePath, store.CaKeyPath);

        using var key = System.Security.Cryptography.RSA.Create(2048);
        var request = new CertificateRequest("CN=evil", key, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("www.example.com");
        request.CertificateExtensions.Add(san.Build());
        using var evil = request.Create(ca, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(10), new byte[] { 1, 2, 3, 4 });

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(store.LoadCaCertificate());
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        Assert.IsFalse(chain.Build(evil));
        Assert.IsTrue(chain.ChainStatus.Any(s => s.Status.HasFlag(X509ChainStatusFlags.HasNotPermittedNameConstraint)), string.Join(",", chain.ChainStatus.Select(s => s.Status)));
    }

    [TestMethod]
    public void Spki_IsBase64Sha256()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure(Domain);
        Assert.HasCount(32, Convert.FromBase64String(store.GetCaSpkiSha256()));
    }
}
