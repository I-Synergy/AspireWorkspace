using System.Security.Cryptography.X509Certificates;
using AspireWorkspace.Certificates;

namespace AspireWorkspace.Control;

/// <summary>Read-only check whether the operating system already trusts the workspace leaf certificate. Never changes a store.</summary>
internal static class SystemTrust
{
    /// <summary>
    /// <see langword="true"/> when the leaf chains to a trusted root, <see langword="false"/> when it does not,
    /// <see langword="null"/> when there is no certificate to check.
    /// </summary>
    public static bool? IsTrusted(WorkspaceCertificateStore store)
    {
        if (!File.Exists(store.LeafCertificatePath) || !File.Exists(store.CaCertificatePath))
        {
            return null;
        }

        using var leaf = X509CertificateLoader.LoadCertificateFromFile(store.LeafCertificatePath);
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        return chain.Build(leaf);
    }
}
