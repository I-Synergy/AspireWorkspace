using System.Text.Json;

namespace AspireWorkspace.Endpoints;

/// <summary>Writes and removes per-process service entries in the endpoint directory.</summary>
public sealed class EndpointDirectoryWriter
{
    private readonly string _directory;

    /// <summary>Creates a writer for the given endpoint directory.</summary>
    /// <param name="directory">The endpoint directory.</param>
    public EndpointDirectoryWriter(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    /// <summary>The file that holds the given entry.</summary>
    /// <param name="name">The service name.</param>
    /// <param name="pid">The AppHost process id.</param>
    public string EntryPath(string name, int pid)
    {
        ServiceName.EnsureValid(name);
        return Path.Combine(_directory, name, pid.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json");
    }

    /// <summary>Atomically writes the entry (write to a temp file, then move over the target).</summary>
    /// <param name="entry">The entry to write.</param>
    public void Write(ServiceEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var path = EntryPath(entry.Name, entry.AppHostPid);
        var serviceDirectory = Path.GetDirectoryName(path)!;
        DirectoryPermissions.Create(_directory);
        DirectoryPermissions.Create(serviceDirectory);

        var temp = Path.Combine(serviceDirectory, $".{entry.AppHostPid}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(entry, EntryJson.Options));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                TryDelete(temp);
            }
        }
    }

    /// <summary>Removes the entry of this process for the service, and the service folder when it became empty. Never throws.</summary>
    /// <param name="name">The service name.</param>
    /// <param name="pid">The AppHost process id.</param>
    public void Remove(string name, int pid)
    {
        var path = EntryPath(name, pid);
        TryDelete(path);
        try
        {
            var folder = Path.GetDirectoryName(path)!;
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A concurrent writer may have re-populated the folder; leaving it is harmless.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Dead-pid entries are ignored by readers anyway.
        }
    }
}
