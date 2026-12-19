using AspireWorkspace.Control.Abstractions;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Workspace;

/// <summary>
/// <c>up</c> and <c>down</c> for a workspace file. One live AppHost per name is shared by every project that lists it:
/// <c>up</c> reuses a running one and <c>down</c> stops only what this file's <c>up</c> started.
/// </summary>
internal sealed class WorkspaceRunner(WorkspaceSettings settings, IAppHostProcesses processes, UpStateStore state, TimeSpan readyTimeout, TimeSpan pollInterval)
{
    public async Task<IReadOnlyList<UpResult>> UpAsync(WorkspaceFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        var previous = state.Read();
        var records = previous.Where(r => !SameFile(r.WorkspaceFile, file.FilePath)).ToList();
        var results = new List<UpResult>();

        foreach (var appHost in file.AppHosts)
        {
            if (IsLive(appHost.Name))
            {
                // keep ownership when an earlier 'up' of this same file started it and it still runs
                var owned = previous.FirstOrDefault(r => SameFile(r.WorkspaceFile, file.FilePath) && r.Name == appHost.Name && r.StartedByUp && processes.IsAlive(r.Pid, r.StartUtc));
                records.Add(owned ?? new UpRecord(file.FilePath, appHost.Name, 0, default));
                results.Add(new UpResult(appHost.Name, UpOutcome.Reused, "already running; reused"));
                continue;
            }

            UpRecord record;
            try
            {
                var project = WorkspaceFileEditor.ResolveProject(file.Resolve(appHost));
                var (pid, start) = processes.Start(project);
                record = new UpRecord(file.FilePath, appHost.Name, pid, start);
                records.Add(record);
                state.Write(records); // recorded at once, so 'down' can stop it even if this 'up' is interrupted while waiting
            }
            catch (Exception ex) when (ex is WorkspaceFileException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                results.Add(new UpResult(appHost.Name, UpOutcome.Failed, ex.Message));
                continue;
            }

            // One AppHost at a time: the AppHosts of a workspace usually build the same projects (the shared libraries), and two builds
            // at the same moment fail on locked output files. The next one starts when this one has published its service.
            var deadline = DateTime.UtcNow + readyTimeout;
            var ready = false;
            while (!(ready = IsLive(appHost.Name)) && DateTime.UtcNow < deadline && processes.IsAlive(record.Pid, record.StartUtc))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(pollInterval, cancellationToken).ConfigureAwait(false);
            }

            results.Add(ready
                ? new UpResult(appHost.Name, UpOutcome.Started, "started")
                : processes.IsAlive(record.Pid, record.StartUtc)
                    ? new UpResult(appHost.Name, UpOutcome.StartedNotReady, "started, but its service is not published yet (still starting?)")
                    : new UpResult(appHost.Name, UpOutcome.Failed, "exited before it published its service (a build error? run 'dotnet run' in the AppHost folder to see it)"));
        }

        state.Write(records);
        return [.. file.AppHosts.Select(a => results.First(r => r.Name == a.Name))];
    }

    public IReadOnlyList<DownResult> Down(WorkspaceFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var all = state.Read().ToList();
        var results = new List<DownResult>();

        foreach (var appHost in file.AppHosts)
        {
            var mine = all.FirstOrDefault(r => SameFile(r.WorkspaceFile, file.FilePath) && r.Name == appHost.Name);
            var usedBy = all
                .Where(r => r.Name == appHost.Name && !SameFile(r.WorkspaceFile, file.FilePath) && (!r.StartedByUp || processes.IsAlive(r.Pid, r.StartUtc)))
                .Select(r => r.WorkspaceFile).Distinct().ToList();

            if (mine is null || !mine.StartedByUp)
            {
                results.Add(new DownResult(appHost.Name, DownOutcome.Kept, usedBy));
                continue;
            }

            if (!processes.IsAlive(mine.Pid, mine.StartUtc))
            {
                results.Add(new DownResult(appHost.Name, DownOutcome.NotRunning, usedBy));
                continue;
            }

            processes.Kill(mine.Pid);
            results.Add(new DownResult(appHost.Name, DownOutcome.Stopped, usedBy));
        }

        state.Write(all.Where(r => !SameFile(r.WorkspaceFile, file.FilePath)));
        return results;
    }

    private bool IsLive(string name) => new EndpointDirectoryReader(settings.DirectoryPath).ReadLiveByName().ContainsKey(name);

    private static bool SameFile(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
