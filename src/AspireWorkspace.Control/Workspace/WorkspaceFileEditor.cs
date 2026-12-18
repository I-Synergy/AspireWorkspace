namespace AspireWorkspace.Control.Workspace;

/// <summary>Adds and removes AppHosts in a workspace file. All edits to the file go through here.</summary>
internal static class WorkspaceFileEditor
{
    /// <summary>Adds an AppHost, creating the file when it does not exist yet.</summary>
    /// <param name="filePath">The workspace file (may not exist yet).</param>
    /// <param name="projectPath">The AppHost project file or its folder.</param>
    /// <param name="name">The service name; defaults to a name derived from the project.</param>
    /// <returns>The file after the edit.</returns>
    /// <exception cref="WorkspaceFileException">The project is missing, not an AppHost, or the name is invalid or taken.</exception>
    public static WorkspaceFile Add(string filePath, string projectPath, string? name = null)
    {
        var fullFile = Path.GetFullPath(filePath);
        var existing = File.Exists(fullFile) ? WorkspaceFileStore.Read(fullFile) : new WorkspaceFile(fullFile, []);

        var project = ResolveProject(projectPath);
        var serviceName = string.IsNullOrWhiteSpace(name) ? AppHostProjectFinder.SuggestName(project) : name.Trim();
        if (!ServiceName.IsValid(serviceName))
        {
            throw new WorkspaceFileException($"'{serviceName}' is not a valid service name (1-63 lower-case letters, digits or '-').");
        }

        if (existing.AppHosts.Any(a => a.Name == serviceName))
        {
            throw new WorkspaceFileException($"'{serviceName}' is already listed in {fullFile}.");
        }

        var relative = Path.GetRelativePath(existing.Directory, project).Replace('\\', '/');
        if (Path.IsPathRooted(relative))
        {
            throw new WorkspaceFileException($"The AppHost ({project}) cannot be written as a path relative to {existing.FilePath} (different drive). Keep the workspace file and its AppHosts on the same drive.");
        }

        var shared = relative.StartsWith("../", StringComparison.Ordinal);
        var updated = existing with { AppHosts = [.. existing.AppHosts, new WorkspaceAppHost(serviceName, relative, shared)] };
        WorkspaceFileStore.Write(updated);
        return updated;
    }

    /// <summary>Removes an AppHost by name.</summary>
    /// <param name="filePath">The workspace file.</param>
    /// <param name="name">The service name.</param>
    /// <exception cref="WorkspaceFileException">The file or the name does not exist.</exception>
    public static WorkspaceFile Remove(string filePath, string name)
    {
        var file = WorkspaceFileStore.Read(filePath);
        if (file.AppHosts.All(a => a.Name != name))
        {
            throw new WorkspaceFileException($"'{name}' is not listed in {file.FilePath}.");
        }

        var updated = file with { AppHosts = [.. file.AppHosts.Where(a => a.Name != name)] };
        WorkspaceFileStore.Write(updated);
        return updated;
    }

    /// <summary>Resolves an AppHost entry (project file or folder) to a project file.</summary>
    /// <param name="projectPath">An absolute path to a <c>.csproj</c> or to a folder with exactly one AppHost project.</param>
    /// <exception cref="WorkspaceFileException">Nothing, or more than one project, is found.</exception>
    public static string ResolveProject(string projectPath)
    {
        var full = Path.GetFullPath(projectPath);
        if (File.Exists(full) && full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return full;
        }

        if (!Directory.Exists(full))
        {
            throw new WorkspaceFileException($"{full} does not exist.");
        }

        var found = AppHostProjectFinder.Find(full);
        return found.Count switch
        {
            0 => throw new WorkspaceFileException($"No Aspire AppHost project found in {full}."),
            1 => found[0],
            _ => throw new WorkspaceFileException($"More than one AppHost project in {full}; pass the project file."),
        };
    }
}
