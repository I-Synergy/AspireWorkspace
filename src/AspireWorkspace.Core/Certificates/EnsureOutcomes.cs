namespace AspireWorkspace.Certificates;

/// <summary>What <see cref="WorkspaceCertificateStore.Ensure"/> did.</summary>
[Flags]
public enum EnsureOutcomes
{
    /// <summary>Everything was already valid.</summary>
    None = 0,

    /// <summary>A new CA was created. Clients that trusted the old CA must trust the new one.</summary>
    CaCreated = 1,

    /// <summary>A new leaf was issued by the existing CA (no new trust required).</summary>
    LeafIssued = 2,

    /// <summary>The local, empty CRL was (re)generated.</summary>
    CrlWritten = 4,
}
