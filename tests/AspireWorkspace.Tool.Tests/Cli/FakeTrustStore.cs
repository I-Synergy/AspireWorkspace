using System.Security.Cryptography.X509Certificates;
using AspireWorkspace.Tool.Trust;

namespace AspireWorkspace.Tool.Cli;

internal sealed class FakeTrustStore(bool supported = true) : ICaTrustStore
{
    public HashSet<string> Thumbprints { get; } = [];

    public bool IsSupported => supported;

    public string Name => "fake-store";

    public bool Contains(X509Certificate2 certificate) => Thumbprints.Contains(certificate.Thumbprint);

    public void Add(X509Certificate2 certificate) => Thumbprints.Add(certificate.Thumbprint);

    public bool Remove(X509Certificate2 certificate) => Thumbprints.Remove(certificate.Thumbprint);

    public string ManualInstructions(string caPemPath) => "manual:" + caPemPath;
}
