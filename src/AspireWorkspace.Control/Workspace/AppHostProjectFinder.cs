namespace AspireWorkspace.Control.Workspace;

/// <summary>Finds Aspire AppHost projects in a folder.</summary>
internal static class AppHostProjectFinder
{
    private static readonly string[] Markers = ["Aspire.AppHost.Sdk", "Aspire.Hosting.AppHost"];

    /// <summary>Returns the AppHost project files in <paramref name="folder"/> and in its direct sub folders.</summary>
    /// <param name="folder">The folder to search.</param>
    public static IReadOnlyList<string> Find(string folder)
    {
        var root = Path.GetFullPath(folder);
        if (!Directory.Exists(root))
        {
            return [];
        }

        var found = new List<string>();
        found.AddRange(Candidates(root));
        foreach (var child in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(child);
            if (name is "bin" or "obj" or "node_modules" || name.StartsWith('.'))
            {
                continue;
            }

            found.AddRange(Candidates(child));
        }

        return found;
    }

    /// <summary>Suggests a service name for a project: the file name without <c>.AppHost</c>, lower-cased and made DNS-safe.</summary>
    /// <param name="projectPath">The project file.</param>
    public static string SuggestName(string projectPath)
    {
        var name = Path.GetFileNameWithoutExtension(projectPath);
        if (name.EndsWith(".AppHost", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^".AppHost".Length];
        }

        var chars = name.ToLowerInvariant().Select(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-').ToArray();
        var cleaned = new string(chars).Trim('-');
        return cleaned.Length > 63 ? cleaned[..63].TrimEnd('-') : cleaned;
    }

    private static IEnumerable<string> Candidates(string directory) =>
        Directory.EnumerateFiles(directory, "*.csproj").Order(StringComparer.Ordinal).Where(IsAppHost);

    private static bool IsAppHost(string project)
    {
        try
        {
            var text = File.ReadAllText(project);
            return Markers.Any(m => text.Contains(m, StringComparison.Ordinal));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
