using System.CommandLine;
using AspireWorkspace.Control.Workspace;

namespace AspireWorkspace.Tool.Cli;

internal static class DownCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var file = new Option<string?>("--file") { Description = $"The {WorkspaceFile.DefaultFileName} to use. Default: the nearest one above the current folder." };
        var command = new Command("down", "Stop everything 'up' started: the AppHosts of this workspace file and then the gateway, unless another service still needs it. Anything that was already running stays up.");
        command.Options.Add(file);
        command.SetAction(parse =>
        {
            var path = parse.GetValue(file);
            var settings = context.LoadSettings();

            if (path is not null || WorkspaceFileStore.Find(context.WorkingDirectory) is not null)
            {
                var (workspaceFile, error) = WorkspaceFileOption.Load(context, path);
                if (workspaceFile is null)
                {
                    context.Error.WriteLine(error);
                    return 1;
                }

                var runner = new WorkspaceRunner(settings, context.Processes, UpStateStore.For(settings), TimeSpan.Zero, TimeSpan.Zero);
                foreach (var result in runner.Down(workspaceFile))
                {
                    var text = result.Outcome switch
                    {
                        DownOutcome.Stopped => "stopped",
                        DownOutcome.NotRunning => "was not running anymore",
                        _ => "left running (not started by this workspace file)",
                    };
                    context.Out.WriteLine($"{result.Name}: {text}");
                    if (result.UsedBy.Count > 0)
                    {
                        var verb = result.Outcome == DownOutcome.Stopped ? "It was also used by" : "It is also used by";
                        context.Out.WriteLine($"  {verb}: {string.Join(", ", result.UsedBy)}");
                    }
                }
            }

            var session = new WorkspaceSession(settings, context.GatewayProcess, UpGatewayStore.For(settings), TimeSpan.Zero, TimeSpan.Zero);
            context.Out.WriteLine($"gateway: {session.StopGatewayStartedByUp().Detail}");
            return 0;
        });
        return command;
    }
}
