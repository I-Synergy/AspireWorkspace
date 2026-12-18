namespace AspireWorkspace.Control.Workspace;

/// <summary>One AppHost listed in a workspace file.</summary>
/// <param name="Name">The service name the AppHost publishes with <c>PublishToWorkspace</c>; used to find its live entry.</param>
/// <param name="Path">The AppHost project or its folder, relative to the workspace file (forward slashes).</param>
/// <param name="Shared">True when several projects are expected to link to this single instance (for example identity).</param>
internal sealed record WorkspaceAppHost(string Name, string Path, bool Shared = false);
