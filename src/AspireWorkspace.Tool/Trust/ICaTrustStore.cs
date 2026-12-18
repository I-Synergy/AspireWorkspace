using System.Security.Cryptography.X509Certificates;

namespace AspireWorkspace.Tool.Trust;

/// <summary>The user-level certificate trust store the CA can be added to. Never machine-wide.</summary>
internal interface ICaTrustStore
{
    /// <summary>Whether this platform can add the CA from the command line.</summary>
    bool IsSupported { get; }

    /// <summary>Human-readable name of the store, for example <c>Cert:\CurrentUser\Root</c>.</summary>
    string Name { get; }

    /// <summary>Whether the certificate is already trusted in the store.</summary>
    bool Contains(X509Certificate2 certificate);

    /// <summary>Adds the certificate. May show an OS confirmation dialog.</summary>
    void Add(X509Certificate2 certificate);

    /// <summary>Removes the certificate; returns <see langword="false"/> when it was not present.</summary>
    bool Remove(X509Certificate2 certificate);

    /// <summary>Instructions for platforms where the tool does not change a trust store itself.</summary>
    string ManualInstructions(string caPemPath);
}
