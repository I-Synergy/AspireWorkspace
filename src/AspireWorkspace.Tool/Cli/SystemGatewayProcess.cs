using System.Diagnostics;
using AspireWorkspace.Control.Abstractions;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Tool.Cli;

/// <summary>Starts <c>aspire-workspace start</c> as a separate process, the same executable that is running now. Never touches trust, hosts or firewall.</summary>
internal sealed class SystemGatewayProcess : IGatewayProcess
{
    public (int Pid, DateTime StartUtc) Start()
    {
        var path = Environment.ProcessPath ?? throw new InvalidOperationException("The path of this program is unknown.");
        var arguments = new List<string>();
        if (string.Equals(Path.GetFileNameWithoutExtension(path), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            // started as 'dotnet aspire-workspace.dll': the first argument of this process is the dll
            arguments.Add(Quote(Environment.GetCommandLineArgs()[0]));
        }

        arguments.Add("start");

        // Fully detached: its own (hidden) console and no inherited handles. A child that shares the console and the output of 'up'
        // dies as soon as 'up' ends, and the gateway must outlive it. Its log is therefore not shown here; 'status' and 'doctor' report on it.
        var info = new ProcessStartInfo(path, string.Join(' ', arguments))
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetDirectoryName(path) ?? Environment.CurrentDirectory,
        };

        using var process = Process.Start(info) ?? throw new InvalidOperationException("The gateway process could not be started.");
        return (process.Id, process.StartTime.ToUniversalTime());
    }

    private static string Quote(string value) => "\"" + value + "\"";

    public bool IsAlive(int pid, DateTime startUtc) => ProcessLiveness.IsAlive(pid, startUtc);

    public void Kill(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.Kill();
            process.WaitForExit(TimeSpan.FromSeconds(10));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // already gone
        }
    }
}
