namespace AspireWorkspace.Certificates;

/// <summary>Result of inspecting the certificate store; used by <c>doctor</c> and by <see cref="WorkspaceCertificateStore.Ensure"/>.</summary>
/// <param name="CaExists">The CA certificate and key exist.</param>
/// <param name="LeafExists">The leaf certificate and key exist.</param>
/// <param name="CaMatchesDomain">The CA was issued for the requested domain (name constrained to it).</param>
/// <param name="LeafMatchesDomain">The leaf covers <c>*.&lt;domain&gt;</c> and <c>&lt;domain&gt;</c>.</param>
/// <param name="CaNotAfter">Expiry of the CA, if present.</param>
/// <param name="LeafNotAfter">Expiry of the leaf, if present.</param>
/// <param name="CrlNextUpdate">Expiry of the local CRL, if present.</param>
public sealed record CertificateStatus(
    bool CaExists,
    bool LeafExists,
    bool CaMatchesDomain,
    bool LeafMatchesDomain,
    DateTimeOffset? CaNotAfter,
    DateTimeOffset? LeafNotAfter,
    DateTimeOffset? CrlNextUpdate);
