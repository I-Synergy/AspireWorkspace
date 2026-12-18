using AspireWorkspace.Control;
using AspireWorkspace.Control.Services;
using AspireWorkspace.VSCode.Protocol;

namespace AspireWorkspace.VSCode;

/// <summary>
/// Notices changes of the live services or the gateway (file events for speed, a poll for dead AppHosts that leave no event)
/// and tells the host with a single <c>changed</c> event. The host then re-queries; no data travels in the event.
/// </summary>
internal sealed class ChangeMonitor(Func<WorkspaceSettings> loadSettings, TimeSpan pollInterval)
{
    private string? _last;

    /// <summary>Takes a snapshot; returns <see langword="true"/> when it differs from the previous one (never on the first call).</summary>
    public bool Check()
    {
        var settings = loadSettings();
        var snapshot = string.Join(
            '|',
            StatusReport.Create(settings).Gateway,
            string.Join(',', ServiceList.Read(settings).Select(r => $"{r.Name}:{r.AppHostPid}:{r.Https}:{r.Http}:{r.Active}")));
        var changed = _last is not null && _last != snapshot;
        _last = snapshot;
        return changed;
    }

    public async Task RunAsync(NdjsonServer server, CancellationToken cancellationToken)
    {
        using var wake = new SemaphoreSlim(0);
        using var watcher = TryWatch(loadSettings().DirectoryPath, () => wake.Release());
        _ = Check();
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await wake.WaitAsync(pollInterval, cancellationToken).ConfigureAwait(false);
                await Task.Delay(150, cancellationToken).ConfigureAwait(false); // debounce a burst of file events
                while (wake.CurrentCount > 0)
                {
                    await wake.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                if (Check())
                {
                    await server.NotifyAsync("changed", cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A directory in the middle of being rewritten: the next tick sees the settled state.
            }
        }
    }

    private static FileSystemWatcher? TryWatch(string directory, Action onChange)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return null;
            }

            var watcher = new FileSystemWatcher(directory, "*.json") { IncludeSubdirectories = true, EnableRaisingEvents = true };
            FileSystemEventHandler handler = (_, _) => onChange();
            watcher.Created += handler;
            watcher.Changed += handler;
            watcher.Deleted += handler;
            watcher.Renamed += (_, _) => onChange();
            return watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or PlatformNotSupportedException)
        {
            return null; // the poll still covers it
        }
    }
}
