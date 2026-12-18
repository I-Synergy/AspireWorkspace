namespace AspireWorkspace.Endpoints;

/// <summary>Creates workspace directories. On Unix they are private to the user (0700); on Windows the per-user profile ACL applies.</summary>
public static class DirectoryPermissions
{
    /// <summary>Creates the directory (and parents) when missing.</summary>
    /// <param name="path">The directory.</param>
    public static void Create(string path)
    {
        if (Directory.Exists(path))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Describes whether the directory is private to the current user, for diagnostics.</summary>
    /// <param name="path">The directory.</param>
    /// <param name="detail">A human-readable explanation.</param>
    public static bool IsPrivateToUser(string path, out string detail)
    {
        if (OperatingSystem.IsWindows())
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var inProfile = !string.IsNullOrEmpty(profile) && Path.GetFullPath(path).StartsWith(profile, StringComparison.OrdinalIgnoreCase);
            detail = inProfile ? "under the user profile (inherits the per-user ACL)" : "outside the user profile: check that other users cannot write to it";
            return inProfile;
        }

        var mode = File.GetUnixFileMode(path);
        var open = mode & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute);
        detail = $"mode {Convert.ToString((int)mode, 8)}";
        return open == UnixFileMode.None;
    }
}
