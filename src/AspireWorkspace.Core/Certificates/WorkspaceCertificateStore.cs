using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AspireWorkspace.Certificates;

/// <summary>
/// Creates and loads the development certificates of the workspace: a root CA name-constrained to the workspace
/// domain, a leaf for <c>*.&lt;domain&gt;</c> and <c>&lt;domain&gt;</c>, and a local empty CRL so Windows Schannel revocation checks succeed.
/// </summary>
/// <remarks>
/// Files in the store directory: <c>ca.pem</c>, <c>ca.key.pem</c>, <c>leaf.pem</c>, <c>leaf.key.pem</c>, <c>ca.crl</c>.
/// The leaf carries a CRL distribution point <c>http://127.0.0.1:&lt;crlPort&gt;/ca.crl</c>; the gateway serves that file. Windows
/// CryptoAPI refuses <c>file://</c> distribution points (ERROR_NOT_SUPPORTED, verified with certutil), hence the loopback HTTP URL.
/// </remarks>
public sealed class WorkspaceCertificateStore
{
    private const string CaSubjectPrefix = "CN=AspireWorkspace Local Development CA for ";
    private static readonly TimeSpan RenewWindow = TimeSpan.FromDays(30);

    /// <summary>Creates a store rooted at the given directory.</summary>
    /// <param name="directory">The certificate directory.</param>
    public WorkspaceCertificateStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        DirectoryPath = Path.GetFullPath(directory);
    }

    /// <summary>The certificate directory.</summary>
    public string DirectoryPath { get; }

    /// <summary>Path of the CA certificate (public, PEM). This is the file clients must trust.</summary>
    public string CaCertificatePath => Path.Combine(DirectoryPath, "ca.pem");

    /// <summary>Path of the CA private key (PEM, private to the user).</summary>
    public string CaKeyPath => Path.Combine(DirectoryPath, "ca.key.pem");

    /// <summary>Path of the leaf certificate (PEM).</summary>
    public string LeafCertificatePath => Path.Combine(DirectoryPath, "leaf.pem");

    /// <summary>Path of the leaf private key (PEM, private to the user).</summary>
    public string LeafKeyPath => Path.Combine(DirectoryPath, "leaf.key.pem");

    /// <summary>Path of the local, empty CRL (DER).</summary>
    public string CrlPath => Path.Combine(DirectoryPath, "ca.crl");

    /// <summary>Inspects the store without changing anything.</summary>
    /// <param name="domain">The workspace domain.</param>
    /// <param name="crlPort">The loopback port that serves the CRL; the leaf must point at it.</param>
    public CertificateStatus Inspect(string domain, int crlPort = WorkspaceSettings.DefaultCrlPort)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        var caExists = File.Exists(CaCertificatePath) && File.Exists(CaKeyPath);
        var leafExists = File.Exists(LeafCertificatePath) && File.Exists(LeafKeyPath);

        X509Certificate2? ca = caExists ? TryLoad(CaCertificatePath) : null;
        X509Certificate2? leaf = leafExists ? TryLoad(LeafCertificatePath) : null;
        try
        {
            var caMatches = ca is not null && string.Equals(ca.Subject, CaSubjectPrefix + domain, StringComparison.OrdinalIgnoreCase);
            var leafMatches = leaf is not null && CoversDomain(leaf, domain) && HasCrlUrl(leaf, CrlUrl(crlPort));
            return new CertificateStatus(
                caExists && ca is not null,
                leafExists && leaf is not null,
                caMatches,
                leafMatches,
                ca is null ? null : new DateTimeOffset(ca.NotAfter.ToUniversalTime()),
                leaf is null ? null : new DateTimeOffset(leaf.NotAfter.ToUniversalTime()),
                ReadCrlNextUpdate());
        }
        finally
        {
            ca?.Dispose();
            leaf?.Dispose();
        }
    }

    /// <summary>
    /// Makes sure a valid CA, leaf and CRL exist for the domain. A new CA is only created when none exists, it is about to expire
    /// or it was issued for another domain; otherwise only the leaf and CRL are renewed, which needs no new trust.
    /// </summary>
    /// <param name="domain">The workspace domain.</param>
    /// <param name="crlPort">The loopback port that serves the CRL; baked into the leaf.</param>
    /// <param name="now">The current time (injectable for tests).</param>
    public EnsureOutcomes Ensure(string domain, int crlPort = WorkspaceSettings.DefaultCrlPort, DateTimeOffset? now = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        var utcNow = now ?? DateTimeOffset.UtcNow;
        Directories.EnsureCreated(DirectoryPath);
        var outcome = EnsureOutcomes.None;
        var status = Inspect(domain, crlPort);

        var caValid = status.CaExists && status.CaMatchesDomain && status.CaNotAfter > utcNow + RenewWindow;
        if (!caValid)
        {
            CreateCa(domain, utcNow);
            outcome |= EnsureOutcomes.CaCreated | EnsureOutcomes.LeafIssued | EnsureOutcomes.CrlWritten;
            using var newCa = LoadCaWithKey();
            IssueLeaf(newCa, domain, crlPort, utcNow);
            WriteCrl(newCa, utcNow);
            return outcome;
        }

        using var ca = LoadCaWithKey();
        var leafValid = status.LeafExists && status.LeafMatchesDomain && status.LeafNotAfter > utcNow + RenewWindow && LeafIssuedBy(ca);
        if (!leafValid)
        {
            IssueLeaf(ca, domain, crlPort, utcNow);
            outcome |= EnsureOutcomes.LeafIssued;
        }

        if (outcome != EnsureOutcomes.None || status.CrlNextUpdate is null || status.CrlNextUpdate < utcNow + RenewWindow || !File.Exists(CrlPath))
        {
            WriteCrl(ca, utcNow);
            outcome |= EnsureOutcomes.CrlWritten;
        }

        return outcome;
    }

    /// <summary>Loads the CA certificate (public part only).</summary>
    public X509Certificate2 LoadCaCertificate() => X509CertificateLoader.LoadCertificateFromFile(CaCertificatePath);

    /// <summary>Loads the leaf with its private key in a form Kestrel can serve on every platform.</summary>
    public X509Certificate2 LoadServerCertificate()
    {
        using var withKey = X509Certificate2.CreateFromPemFile(LeafCertificatePath, LeafKeyPath);
        // Windows (Schannel) cannot use a key that was only loaded from PEM; round-tripping through PKCS#12 fixes that.
        return X509CertificateLoader.LoadPkcs12(withKey.Export(X509ContentType.Pfx), password: null, X509KeyStorageFlags.Exportable);
    }

    /// <summary>The base64 SHA-256 of the CA's SubjectPublicKeyInfo (the form browsers accept in <c>--ignore-certificate-errors-spki-list</c>).</summary>
    public string GetCaSpkiSha256()
    {
        using var ca = LoadCaCertificate();
        return Convert.ToBase64String(SHA256.HashData(ca.PublicKey.ExportSubjectPublicKeyInfo()));
    }

    private static X509Certificate2? TryLoad(string path)
    {
        try
        {
            return X509CertificateLoader.LoadCertificateFromFile(path);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>The CRL distribution point URL baked into the leaf.</summary>
    /// <param name="crlPort">The loopback port that serves the CRL.</param>
    public static string CrlUrl(int crlPort) => $"http://127.0.0.1:{crlPort}/ca.crl";

    private static bool HasCrlUrl(X509Certificate2 leaf, string url) =>
        leaf.Extensions["2.5.29.31"] is { } extension && System.Text.Encoding.ASCII.GetString(extension.RawData).Contains(url, StringComparison.Ordinal);

    private static bool CoversDomain(X509Certificate2 leaf, string domain)
    {
        var san = leaf.Extensions.OfType<X509SubjectAlternativeNameExtension>().FirstOrDefault();
        if (san is null)
        {
            return false;
        }

        var names = san.EnumerateDnsNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        return names.Contains("*." + domain) && names.Contains(domain);
    }

    private bool LeafIssuedBy(X509Certificate2 ca)
    {
        using var leaf = TryLoad(LeafCertificatePath);
        return leaf is not null && leaf.IssuerName.RawData.AsSpan().SequenceEqual(ca.SubjectName.RawData);
    }

    private DateTimeOffset? ReadCrlNextUpdate()
    {
        if (!File.Exists(CrlPath))
        {
            return null;
        }

        try
        {
            var reader = new AsnReader(File.ReadAllBytes(CrlPath), AsnEncodingRules.DER);
            var crl = reader.ReadSequence();
            var tbs = crl.ReadSequence();
            if (tbs.PeekTag().TagValue == (int)UniversalTagNumber.Integer)
            {
                tbs.ReadInteger(); // version
            }

            tbs.ReadSequence(); // signature algorithm
            tbs.ReadSequence(); // issuer
            tbs.ReadEncodedValue(); // thisUpdate
            return tbs.PeekTag().TagValue is (int)UniversalTagNumber.UtcTime or (int)UniversalTagNumber.GeneralizedTime
                ? (tbs.PeekTag().TagValue == (int)UniversalTagNumber.UtcTime ? tbs.ReadUtcTime() : tbs.ReadGeneralizedTime())
                : null;
        }
        catch (Exception ex) when (ex is AsnContentException or IOException)
        {
            return null;
        }
    }

    private X509Certificate2 LoadCaWithKey() => X509Certificate2.CreateFromPemFile(CaCertificatePath, CaKeyPath);

    private void CreateCa(string domain, DateTimeOffset now)
    {
        using var key = RSA.Create(3072);
        var request = new CertificateRequest(CaSubjectPrefix + domain, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(NameConstraintsFor(domain));
        using var ca = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(5));
        File.WriteAllText(CaCertificatePath, ca.ExportCertificatePem());
        WritePrivate(CaKeyPath, key.ExportPkcs8PrivateKeyPem());
    }

    private void IssueLeaf(X509Certificate2 ca, string domain, int crlPort, DateTimeOffset now)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=*." + domain, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("*." + domain);
        san.AddDnsName(domain);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, includeKeyIdentifier: true, includeIssuerAndSerial: false));
        request.CertificateExtensions.Add(CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([CrlUrl(crlPort)]));
        using var leaf = request.Create(ca, now.AddDays(-1), now.AddDays(365), RandomNumberGenerator.GetBytes(16));
        File.WriteAllText(LeafCertificatePath, leaf.ExportCertificatePem());
        WritePrivate(LeafKeyPath, key.ExportPkcs8PrivateKeyPem());
    }

    private void WriteCrl(X509Certificate2 ca, DateTimeOffset now)
    {
        var builder = new CertificateRevocationListBuilder();
        var crl = builder.Build(ca, BigInteger.One, now.AddYears(1), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1, now.AddMinutes(-5));
        File.WriteAllBytes(CrlPath, crl);
    }

    private static X509Extension NameConstraintsFor(string domain)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
        using (writer.PushSequence())
        {
            writer.WriteCharacterString(UniversalTagNumber.IA5String, domain, new Asn1Tag(TagClass.ContextSpecific, 2));
        }

        return new X509Extension(new Oid("2.5.29.30"), writer.Encode(), critical: true);
    }

    private static void WritePrivate(string path, string pem)
    {
        File.WriteAllText(path, pem);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
}
