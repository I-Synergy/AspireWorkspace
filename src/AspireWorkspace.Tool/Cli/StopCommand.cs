using System.CommandLine;
using System.Diagnostics;
using AspireWorkspace.Control.Gateway;
using AspireWorkspace.Tool.Gateway;

namespace AspireWorkspace.Tool.Cli;

internal static class StopCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var command = new Command("stop", "Stop the running gateway of this workspace.");
        command.SetAction(_ =>
        {
            var settings = context.LoadSettings();
            var info = GatewayLock.ReadRunning(settings);
            if (info is null)
            {
                context.Out.WriteLine("No gateway is running for this workspace.");
                return 0;
            }

            try
            {
                using var process = Process.GetProcessById(info.Pid);
                process.Kill();
                process.WaitForExit(TimeSpan.FromSeconds(10));
                context.Out.WriteLine($"Stopped the gateway (pid {info.Pid}).");
                return 0;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                context.Error.WriteLine($"Could not stop pid {info.Pid}: {ex.Message}");
                return 1;
            }
        });
        return command;
    }
}
