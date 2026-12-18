using System.Diagnostics;
using AspireWorkspace.Control.Abstractions;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Control.Workspace;

/// <summary>Starts AppHosts with <c>dotnet run --project</c>. Never runs anything but that, and never touches trust, hosts or firewall.</summary>
internal sealed class SystemAppHostProcesses : IAppHostProcesses
{
    public (int Pid, DateTime StartUtc) Start(string projectPath)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(projectPath)!,
        };
        info.ArgumentList.Add("run");
        info.ArgumentList.Add("--project");
        info.ArgumentList.Add(projectPath);

        using var process = Process.Start(info) ?? throw new InvalidOperationException("dotnet could not be started.");
        return (process.Id, process.StartTime.ToUniversalTime());
    }

    public bool IsAlive(int pid, DateTime startUtc) => ProcessLiveness.IsAlive(pid, startUtc);

    public void Kill(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.Kill(entireProcessTree: true);
            process.WaitForExit(TimeSpan.FromSeconds(15));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // already gone
        }
    }
}
