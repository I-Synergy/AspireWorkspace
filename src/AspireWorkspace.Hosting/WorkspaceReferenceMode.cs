namespace Aspire.Hosting;

/// <summary>How <see cref="WorkspaceHostingExtensions.ReferenceWorkspace{T}"/> resolves the address of another AppHost's service.</summary>
public enum WorkspaceReferenceMode
{
    /// <summary>Use the stable gateway URL (<c>https://&lt;service&gt;.&lt;domain&gt;</c>). Nothing is awaited and the URL never changes.</summary>
    StableName,

    /// <summary>
    /// Wait (bounded by a timeout) for a live directory entry and use the service's current direct URL. Fails the start of the
    /// referencing resource with a descriptive error when no live entry appears.
    /// </summary>
    Direct,
}
