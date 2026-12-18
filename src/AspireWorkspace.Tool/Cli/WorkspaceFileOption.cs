using System.CommandLine;
using AspireWorkspace.Control.Workspace;

namespace AspireWorkspace.Tool.Cli;

/// <summary>The shared <c>--file</c> option and the lookup of the workspace file for the commands that use it.</summary>
internal static class WorkspaceFileOption
{
    public static Option<string?> Create() => new("--file")
    {
        Description = $"Only consider the AppHosts listed in this {WorkspaceFile.DefaultFileName}. Without it, everything live is considered.",
    };

    /// <summary>The scope for read-only commands: only an explicit <c>--file</c> narrows anything.</summary>
    public static (IReadOnlySet<string>? Names, string? Error) ReadScope(WorkspaceCliContext context, string? path)
    {
        if (path is null)
        {
            return (null, null);
        }

        try
        {
            return (WorkspaceFileStore.Read(Path.GetFullPath(path, context.WorkingDirectory)).Names, null);
        }
        catch (WorkspaceFileException ex)
        {
            return (null, ex.Message);
        }
    }

    /// <summary>The file for commands that act on one: the explicit option, else the nearest file above the working directory.</summary>
    public static (WorkspaceFile? File, string? Error) Load(WorkspaceCliContext context, string? path)
    {
        try
        {
            var resolved = path is not null ? Path.GetFullPath(path, context.WorkingDirectory) : WorkspaceFileStore.Find(context.WorkingDirectory);
            return resolved is null
                ? (null, $"No {WorkspaceFile.DefaultFileName} found here or in a parent folder. Create one with 'aspire-workspace add <appHostFolder>' or pass --file.")
                : (WorkspaceFileStore.Read(resolved), null);
        }
        catch (WorkspaceFileException ex)
        {
            return (null, ex.Message);
        }
    }
}
