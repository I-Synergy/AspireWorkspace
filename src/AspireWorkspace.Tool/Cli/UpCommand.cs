using System.CommandLine;
using AspireWorkspace.Control.Workspace;

namespace AspireWorkspace.Tool.Cli;

internal static class UpCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var file = new Option<string?>("--file") { Description = $"The {WorkspaceFile.DefaultFileName} to use. Default: the nearest one above the current folder." };
        var command = new Command("up", "Start the AppHosts listed in the workspace file. A running AppHost with the same name is reused, not started again.");
        command.Options.Add(file);
        command.SetAction(async (parse, cancellationToken) =>
        {
            var (workspaceFile, error) = WorkspaceFileOption.Load(context, parse.GetValue(file));
            if (workspaceFile is null)
            {
                context.Error.WriteLine(error);
                return 1;
            }

            var settings = context.LoadSettings();
            if (Control.Gateway.GatewayLock.ReadRunning(settings) is null)
            {
                context.Out.WriteLine("Note: the gateway is not running. Start it with 'aspire-workspace start' to get the stable names.");
            }

            var runner = new WorkspaceRunner(settings, context.Processes, UpStateStore.For(settings), context.UpReadyTimeout, TimeSpan.FromMilliseconds(500));
            var results = await runner.UpAsync(workspaceFile, cancellationToken);
            foreach (var result in results)
            {
                context.Out.WriteLine($"{result.Name}: {result.Detail}");
            }

            return results.Any(r => r.Outcome == UpOutcome.Failed) ? 1 : 0;
        });
        return command;
    }
}
