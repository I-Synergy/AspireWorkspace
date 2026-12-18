namespace AspireWorkspace.Control.Workspace;

/// <summary>The parsed <c>aspire-workspace.json</c> of a project: the AppHosts that project works with.</summary>
/// <param name="FilePath">The absolute path of the file.</param>
/// <param name="AppHosts">The listed AppHosts, in file order.</param>
internal sealed record WorkspaceFile(string FilePath, IReadOnlyList<WorkspaceAppHost> AppHosts)
{
    /// <summary>The file name looked for when walking up from a folder.</summary>
    public const string DefaultFileName = "aspire-workspace.json";

    /// <summary>The only supported <c>version</c> value.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The folder that holds the file; AppHost paths are relative to it.</summary>
    public string Directory => System.IO.Path.GetDirectoryName(FilePath)!;

    /// <summary>The names of the listed AppHosts.</summary>
    public IReadOnlySet<string> Names => AppHosts.Select(a => a.Name).ToHashSet(StringComparer.Ordinal);

    /// <summary>The absolute path of an AppHost entry (a project file or its folder).</summary>
    /// <param name="appHost">The entry.</param>
    public string Resolve(WorkspaceAppHost appHost)
    {
        ArgumentNullException.ThrowIfNull(appHost);
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(Directory, appHost.Path));
    }
}
