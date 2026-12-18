using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace AspireWorkspace.Http;

/// <summary>HTTP helpers for .NET clients that must call workspace services without trusting the CA machine-wide.</summary>
public static class WorkspaceHttp
{
    /// <summary>Creates a handler that trusts <b>only</b> the given workspace CA (via a custom trust store); the system store is not changed.</summary>
    /// <param name="caPemPath">Path to the workspace <c>ca.pem</c>.</param>
    public static SocketsHttpHandler CreateTrustingHandler(string caPemPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caPemPath);
        var handler = new SocketsHttpHandler();
        Configure(handler.SslOptions, X509CertificateLoader.LoadCertificateFromFile(caPemPath));
        return handler;
    }

    /// <summary>Creates a trusting handler using the CA of the resolved settings.</summary>
    /// <param name="settings">The workspace settings.</param>
    public static SocketsHttpHandler CreateTrustingHandler(WorkspaceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return CreateTrustingHandler(Path.Combine(settings.CertificatesPath, "ca.pem"));
    }

    /// <summary>Installs a chain validation that accepts certificates issued by <paramref name="ca"/> (and nothing else) on the options.</summary>
    /// <param name="options">The SSL options to configure.</param>
    /// <param name="ca">The CA certificate to trust.</param>
    public static void Configure(SslClientAuthenticationOptions options, X509Certificate2 ca)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(ca);
        options.RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
        {
            if (certificate is null)
            {
                return false;
            }

            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(ca);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            using var leaf = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
            // Name and "no certificate" errors still fail; only chain errors are re-evaluated against the custom root.
            return chain.Build(leaf) && (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == SslPolicyErrors.None;
        };
    }
}
