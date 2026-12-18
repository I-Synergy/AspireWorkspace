using System.CommandLine;
using AspireWorkspace.Control.Workspace;

namespace AspireWorkspace.Tool.Cli;

internal static class AddCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var folder = new Argument<string>("appHost") { Description = "The AppHost project file or the folder that contains it." };
        var name = new Option<string?>("--name") { Description = "The service name the AppHost publishes. Default: derived from the project name." };
        var file = new Option<string?>("--file") { Description = $"The {WorkspaceFile.DefaultFileName} to edit. Default: the nearest one above the current folder, else a new one in the current folder." };
        var command = new Command("add", "Add an AppHost to the workspace file (creating it when needed).");
        command.Arguments.Add(folder);
        command.Options.Add(name);
        command.Options.Add(file);
        command.SetAction(parse =>
        {
            try
            {
                var target = parse.GetValue(file) is { } explicitPath
                    ? Path.GetFullPath(explicitPath, context.WorkingDirectory)
                    : WorkspaceFileStore.Find(context.WorkingDirectory) ?? Path.Combine(context.WorkingDirectory, WorkspaceFile.DefaultFileName);
                var updated = WorkspaceFileEditor.Add(target, Path.GetFullPath(parse.GetValue(folder)!, context.WorkingDirectory), parse.GetValue(name));
                var added = updated.AppHosts[^1];
                context.Out.WriteLine($"Added '{added.Name}' ({added.Path}{(added.Shared ? ", shared" : string.Empty)}) to {updated.FilePath}");
                return 0;
            }
            catch (WorkspaceFileException ex)
            {
                context.Error.WriteLine(ex.Message);
                return 1;
            }
        });
        return command;
    }
}
