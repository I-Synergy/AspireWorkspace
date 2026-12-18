using System.Security.Cryptography.X509Certificates;

namespace AspireWorkspace.Tool.Trust;

/// <summary><c>Cert:\CurrentUser\Root</c>. Windows shows its own security confirmation when a root is added.</summary>
internal sealed class WindowsCurrentUserCaTrustStore : ICaTrustStore
{
    public bool IsSupported => OperatingSystem.IsWindows();

    public string Name => @"Cert:\CurrentUser\Root";

    public bool Contains(X509Certificate2 certificate)
    {
        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        return store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, validOnly: false).Count > 0;
    }

    public void Add(X509Certificate2 certificate)
    {
        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        store.Add(certificate);
    }

    public bool Remove(X509Certificate2 certificate)
    {
        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        var found = store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, validOnly: false);
        if (found.Count == 0)
        {
            return false;
        }

        store.RemoveRange(found);
        return true;
    }

    public string ManualInstructions(string caPemPath) =>
        $"Import {caPemPath} into 'Trusted Root Certification Authorities' of the current user (certmgr.msc), or run 'aspire-workspace trust'.";
}
