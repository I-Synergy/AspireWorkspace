using System.CommandLine;
using AspireWorkspace.Control.Workspace;

namespace AspireWorkspace.Tool.Cli;

internal static class DownCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var file = new Option<string?>("--file") { Description = $"The {WorkspaceFile.DefaultFileName} to use. Default: the nearest one above the current folder." };
        var command = new Command("down", "Stop the AppHosts that 'up' started for this workspace file. Anything that was already running stays up.");
        command.Options.Add(file);
        command.SetAction(parse =>
        {
            var (workspaceFile, error) = WorkspaceFileOption.Load(context, parse.GetValue(file));
            if (workspaceFile is null)
            {
                context.Error.WriteLine(error);
                return 1;
            }

            var settings = context.LoadSettings();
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

            return 0;
        });
        return command;
    }
}
