using System.Text.Json;

namespace AspireWorkspace.Control.Workspace;

/// <summary>Finds, reads (strictly) and writes workspace files.</summary>
internal static class WorkspaceFileStore
{
    /// <summary>Walks up from <paramref name="startDirectory"/> and returns the first workspace file, or <see langword="null"/>.</summary>
    /// <param name="startDirectory">The folder to start from.</param>
    public static string? Find(string startDirectory)
    {
        var directory = new DirectoryInfo(Path.GetFullPath(startDirectory));
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, WorkspaceFile.DefaultFileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Reads and validates a workspace file. Unknown versions, bad names, rooted paths and duplicates are errors.</summary>
    /// <param name="path">The file.</param>
    /// <exception cref="WorkspaceFileException">The file cannot be read or is invalid.</exception>
    public static WorkspaceFile Read(string path)
    {
        var full = Path.GetFullPath(path);
        string text;
        try
        {
            text = File.ReadAllText(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new WorkspaceFileException($"Cannot read {full}: {ex.Message}", ex);
        }

        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return Parse(full, document.RootElement);
        }
        catch (JsonException ex)
        {
            throw new WorkspaceFileException($"{full} is not valid JSON: {ex.Message}", ex);
        }
    }

    /// <summary>Writes the file atomically (temp file, then move).</summary>
    /// <param name="file">The file to write.</param>
    public static void Write(WorkspaceFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        Validate(file.FilePath, file.AppHosts);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", WorkspaceFile.CurrentVersion);
            writer.WriteStartArray("appHosts");
            foreach (var appHost in file.AppHosts)
            {
                writer.WriteStartObject();
                writer.WriteString("name", appHost.Name);
                writer.WriteString("path", appHost.Path);
                if (appHost.Shared)
                {
                    writer.WriteBoolean("shared", true);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        Directory.CreateDirectory(file.Directory);
        var temp = file.FilePath + ".tmp";
        File.WriteAllBytes(temp, [.. stream.ToArray(), .. "\n"u8.ToArray()]);
        File.Move(temp, file.FilePath, overwrite: true);
    }

    private static WorkspaceFile Parse(string path, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new WorkspaceFileException($"{path}: the top level must be an object.");
        }

        if (!root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != WorkspaceFile.CurrentVersion)
        {
            throw new WorkspaceFileException($"{path}: unsupported or missing \"version\" (expected {WorkspaceFile.CurrentVersion}).");
        }

        if (!root.TryGetProperty("appHosts", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            throw new WorkspaceFileException($"{path}: \"appHosts\" must be an array.");
        }

        var appHosts = new List<WorkspaceAppHost>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                || !item.TryGetProperty("path", out var appHostPath) || appHostPath.ValueKind != JsonValueKind.String)
            {
                throw new WorkspaceFileException($"{path}: every appHost needs a string \"name\" and \"path\".");
            }

            var shared = item.TryGetProperty("shared", out var s) && s.ValueKind == JsonValueKind.True;
            appHosts.Add(new WorkspaceAppHost(name.GetString()!, appHostPath.GetString()!, shared));
        }

        Validate(path, appHosts);
        return new WorkspaceFile(path, appHosts);
    }

    private static void Validate(string path, IReadOnlyList<WorkspaceAppHost> appHosts)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var appHost in appHosts)
        {
            if (!ServiceName.IsValid(appHost.Name))
            {
                throw new WorkspaceFileException($"{path}: '{appHost.Name}' is not a valid service name (1-63 lower-case letters, digits or '-').");
            }

            if (!seen.Add(appHost.Name))
            {
                throw new WorkspaceFileException($"{path}: the name '{appHost.Name}' is listed twice.");
            }

            if (string.IsNullOrWhiteSpace(appHost.Path) || IsAbsoluteOnAnySystem(appHost.Path))
            {
                throw new WorkspaceFileException($"{path}: the path of '{appHost.Name}' must be a non-empty path relative to the file.");
            }
        }
    }

    // The file is committed and read on Windows and Linux alike, so a Windows drive path or a leading slash is absolute everywhere.
    private static bool IsAbsoluteOnAnySystem(string path) =>
        Path.IsPathRooted(path) || path.StartsWith('/') || path.StartsWith('\\') || (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':');
}
