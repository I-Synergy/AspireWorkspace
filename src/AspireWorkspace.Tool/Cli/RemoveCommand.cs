using System.CommandLine;
using AspireWorkspace.Control.Workspace;

namespace AspireWorkspace.Tool.Cli;

internal static class RemoveCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var name = new Argument<string>("name") { Description = "The service name of the AppHost to remove from the file." };
        var file = new Option<string?>("--file") { Description = $"The {WorkspaceFile.DefaultFileName} to edit. Default: the nearest one above the current folder." };
        var command = new Command("remove", "Remove an AppHost from the workspace file. It does not stop anything.");
        command.Arguments.Add(name);
        command.Options.Add(file);
        command.SetAction(parse =>
        {
            var (workspaceFile, error) = WorkspaceFileOption.Load(context, parse.GetValue(file));
            if (workspaceFile is null)
            {
                context.Error.WriteLine(error);
                return 1;
            }

            try
            {
                WorkspaceFileEditor.Remove(workspaceFile.FilePath, parse.GetValue(name)!);
                context.Out.WriteLine($"Removed '{parse.GetValue(name)}' from {workspaceFile.FilePath}");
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
