using System.Text.Json;

namespace AspireWorkspace.Endpoints;

/// <summary>Reads service entries from the endpoint directory.</summary>
public sealed class EndpointDirectoryReader
{
    private readonly string _directory;

    /// <summary>Creates a reader for the given endpoint directory.</summary>
    /// <param name="directory">The endpoint directory.</param>
    public EndpointDirectoryReader(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    /// <summary>The endpoint directory being read.</summary>
    public string DirectoryPath => _directory;

    /// <summary>Reads every well-formed entry, alive or not. Unreadable and malformed files are skipped.</summary>
    public IReadOnlyList<ServiceEntry> ReadAll()
    {
        var result = new List<ServiceEntry>();
        if (!Directory.Exists(_directory))
        {
            return result;
        }

        foreach (var serviceFolder in Directory.EnumerateDirectories(_directory))
        {
            var folderName = Path.GetFileName(serviceFolder);
            if (!ServiceName.IsValid(folderName))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(serviceFolder, "*.json"))
            {
                if (TryRead(file, out var entry) && entry.Name == folderName
                    && int.TryParse(Path.GetFileNameWithoutExtension(file), out var pid) && pid == entry.AppHostPid)
                {
                    result.Add(entry);
                }
            }
        }

        return result;
    }

    /// <summary>Reads the entries whose AppHost process is still alive.</summary>
    public IReadOnlyList<ServiceEntry> ReadLive() => ReadAll().Where(ProcessLiveness.IsAlive).ToList();

    /// <summary>
    /// Live entries grouped by service name; within a name the newest comes first (by <see cref="ServiceEntry.UpdatedUtc"/>,
    /// then <see cref="ServiceEntry.AppHostStart"/>), so older live entries act as fallbacks.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ServiceEntry>> ReadLiveByName() =>
        ReadLive()
            .GroupBy(e => e.Name, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<ServiceEntry>)g.OrderByDescending(e => e.UpdatedUtc).ThenByDescending(e => e.AppHostStart).ToList(),
                StringComparer.Ordinal);

    /// <summary>Waits until a live entry for the service exists.</summary>
    /// <param name="name">The service name.</param>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <exception cref="TimeoutException">No live entry appeared in time.</exception>
    public async Task<ServiceEntry> WaitForAsync(string name, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ServiceName.EnsureValid(name);
        var deadline = DateTime.UtcNow + timeout;
        do
        {
            if (ReadLiveByName().TryGetValue(name, out var entries) && entries.Count > 0)
            {
                return entries[0];
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
        }
        while (DateTime.UtcNow < deadline);

        throw new TimeoutException($"No live workspace entry for '{name}' appeared in '{_directory}' within {timeout.TotalSeconds:0.#}s. Is the AppHost that publishes it running?");
    }

    private static bool TryRead(string path, out ServiceEntry entry)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<ServiceEntry>(File.ReadAllText(path), EntryJson.Options);
                if (parsed is { Endpoints: not null } && ServiceName.IsValid(parsed.Name))
                {
                    entry = parsed with { References = ServiceEntry.NormalizeReferences(parsed.References) };
                    return true;
                }

                break;
            }
            catch (IOException)
            {
                Thread.Sleep(20);
            }
            catch (Exception ex) when (ex is JsonException or UnauthorizedAccessException)
            {
                break;
            }
        }

        entry = null!;
        return false;
    }
}
