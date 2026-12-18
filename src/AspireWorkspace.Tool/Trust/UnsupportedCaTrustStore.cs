using System.Security.Cryptography.X509Certificates;

namespace AspireWorkspace.Tool.Trust;

/// <summary>Linux and macOS: trust stores differ per distribution and per client, so the tool prints instructions instead of guessing.</summary>
internal sealed class UnsupportedCaTrustStore : ICaTrustStore
{
    public bool IsSupported => false;

    public string Name => "(no automatic user trust store on this platform)";

    public bool Contains(X509Certificate2 certificate) => false;

    public void Add(X509Certificate2 certificate) => throw new PlatformNotSupportedException(Name);

    public bool Remove(X509Certificate2 certificate) => throw new PlatformNotSupportedException(Name);

    public string ManualInstructions(string caPemPath)
    {
        var quoted = $"'{caPemPath}'";
        return OperatingSystem.IsMacOS()
            ? $"macOS: security add-trusted-cert -r trustRoot -k ~/Library/Keychains/login.keychain-db {quoted}"
            : $"Linux (Debian/Ubuntu): sudo cp {quoted} /usr/local/share/ca-certificates/aspire-workspace.crt && sudo update-ca-certificates{Environment.NewLine}"
              + $"Linux (Fedora): sudo cp {quoted} /etc/pki/ca-trust/source/anchors/aspire-workspace.pem && sudo update-ca-trust{Environment.NewLine}"
              + $"Browsers with their own store (Firefox, Chromium NSS): import {quoted} under Authorities.{Environment.NewLine}"
              + $".NET clients can avoid the system store entirely: AspireWorkspace.Http.WorkspaceHttp.CreateTrustingHandler({quoted}).";
    }
}
