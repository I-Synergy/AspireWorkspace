using System.Diagnostics;

namespace AspireWorkspace.Endpoints;

/// <summary>Decides whether the AppHost process behind an entry is still the same running process.</summary>
public static class ProcessLiveness
{
    private static readonly TimeSpan StartTimeTolerance = TimeSpan.FromSeconds(5);

    /// <summary>Returns <see langword="true"/> when the process exists, has not exited and (when known) started at the recorded time.</summary>
    /// <param name="pid">The process id.</param>
    /// <param name="expectedStartUtc">The recorded start time in UTC, or <see langword="default"/> to skip the check.</param>
    public static bool IsAlive(int pid, DateTime expectedStartUtc = default)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited)
            {
                return false;
            }

            if (expectedStartUtc == default)
            {
                return true;
            }

            return (process.StartTime.ToUniversalTime() - expectedStartUtc).Duration() <= StartTimeTolerance;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Returns the start time (UTC) of the current process.</summary>
    public static DateTime CurrentProcessStartUtc()
    {
        using var process = Process.GetCurrentProcess();
        return process.StartTime.ToUniversalTime();
    }

    /// <summary>Checks whether the entry's AppHost is alive.</summary>
    /// <param name="entry">The entry.</param>
    public static bool IsAlive(ServiceEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return IsAlive(entry.AppHostPid, entry.AppHostStart);
    }
}
