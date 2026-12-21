using System.ComponentModel;
using AspireWorkspace.Control.Abstractions;
using AspireWorkspace.Control.Gateway;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Workspace;

/// <summary>
/// The gateway side of <c>up</c> and <c>down</c>, so that one command starts everything and one command stops everything:
/// <c>up</c> starts the gateway when none runs, and <c>down</c> stops it again, but only when <c>up</c> started it and no
/// published service still needs it. A gateway the user started by hand is never stopped by <c>down</c>.
/// </summary>
internal sealed class WorkspaceSession(WorkspaceSettings settings, IGatewayProcess gateway, UpGatewayStore state, TimeSpan readyTimeout, TimeSpan pollInterval)
{
    public async Task<GatewayUpResult> EnsureGatewayAsync(CancellationToken cancellationToken)
    {
        if (GatewayLock.ReadRunning(settings) is { } running)
        {
            return new GatewayUpResult(true, $"gateway already running (pid {running.Pid})");
        }

        (int Pid, DateTime StartUtc) started;
        try
        {
            started = gateway.Start();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return new GatewayUpResult(false, $"the gateway could not be started: {ex.Message}");
        }

        state.Write(new UpGatewayRecord(started.Pid, started.StartUtc)); // recorded at once, so 'down' can stop it even if this 'up' is interrupted

        var deadline = DateTime.UtcNow + readyTimeout;
        while (GatewayLock.ReadRunning(settings) is null)
        {
            if (!gateway.IsAlive(started.Pid, started.StartUtc))
            {
                state.Clear();
                return new GatewayUpResult(false, "the gateway exited right after it started (is the port in use? run 'aspire-workspace doctor')");
            }

            if (DateTime.UtcNow >= deadline)
            {
                return new GatewayUpResult(false, "the gateway did not report ready in time (run 'aspire-workspace doctor')");
            }

            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(pollInterval, cancellationToken).ConfigureAwait(false);
        }

        return new GatewayUpResult(true, "gateway started");
    }

    public GatewayDownResult StopGatewayStartedByUp()
    {
        var record = state.Read();
        if (record is null)
        {
            return new GatewayDownResult(false, GatewayLock.ReadRunning(settings) is null
                ? "gateway was not running"
                : "gateway left running (not started by 'up')");
        }

        if (!gateway.IsAlive(record.Pid, record.StartUtc))
        {
            state.Clear();
            return new GatewayDownResult(false, "gateway was not running anymore");
        }

        var live = new EndpointDirectoryReader(settings.DirectoryPath).ReadLiveByName();
        if (live.Count > 0)
        {
            // other AppHosts (a shared one, or one the user started by hand) still need the stable names
            return new GatewayDownResult(false, $"gateway left running: still in use by {string.Join(", ", live.Keys.Order(StringComparer.Ordinal))}");
        }

        gateway.Kill(record.Pid);
        state.Clear();
        return new GatewayDownResult(true, "gateway stopped");
    }
}
