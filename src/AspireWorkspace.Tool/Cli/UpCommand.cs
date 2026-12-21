using System.CommandLine;
using AspireWorkspace.Control.Workspace;

namespace AspireWorkspace.Tool.Cli;

internal static class UpCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var file = new Option<string?>("--file") { Description = $"The {WorkspaceFile.DefaultFileName} to use. Default: the nearest one above the current folder." };
        var command = new Command("up", "Start everything: the gateway (when it is not running) and the AppHosts listed in the workspace file. A running AppHost with the same name is reused, not started again.");
        command.Options.Add(file);
        command.SetAction(async (parse, cancellationToken) =>
        {
            var path = parse.GetValue(file);
            var hasFile = path is not null || WorkspaceFileStore.Find(context.WorkingDirectory) is not null;
            WorkspaceFile? workspaceFile = null;
            if (hasFile)
            {
                var (loaded, error) = WorkspaceFileOption.Load(context, path);
                if (loaded is null)
                {
                    context.Error.WriteLine(error);
                    return 1;
                }

                workspaceFile = loaded;
            }

            var settings = context.LoadSettings();
            var session = new WorkspaceSession(settings, context.GatewayProcess, UpGatewayStore.For(settings), context.GatewayTimeout, TimeSpan.FromMilliseconds(200));
            var gateway = await session.EnsureGatewayAsync(cancellationToken);
            context.Out.WriteLine($"gateway: {gateway.Detail}");
            if (!gateway.Ok)
            {
                return 1;
            }

            if (workspaceFile is null)
            {
                context.Out.WriteLine($"No {WorkspaceFile.DefaultFileName} found here or in a parent folder, so only the gateway is running. Create one with 'aspire-workspace add <appHostFolder>'.");
                return 0;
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
