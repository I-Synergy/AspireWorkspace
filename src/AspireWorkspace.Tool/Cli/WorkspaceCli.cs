using System.CommandLine;

namespace AspireWorkspace.Tool.Cli;

/// <summary>Builds and runs the <c>aspire-workspace</c> command line.</summary>
internal static class WorkspaceCli
{
    public static Task<int> RunAsync(string[] args) => RunAsync(args, WorkspaceCliContext.CreateDefault());

    public static Task<int> RunAsync(string[] args, WorkspaceCliContext context)
    {
        var configuration = new InvocationConfiguration { Output = context.Out, Error = context.Error };
        return Create(context).Parse(args).InvokeAsync(configuration);
    }

    public static RootCommand Create(WorkspaceCliContext context)
    {
        var root = new RootCommand("Run any number of Aspire AppHosts side by side behind stable https://<service>.dev.localhost names.");
        root.Subcommands.Add(InitCommand.Create(context));
        root.Subcommands.Add(StartCommand.Create(context));
        root.Subcommands.Add(StopCommand.Create(context));
        root.Subcommands.Add(ListCommand.Create(context));
        root.Subcommands.Add(StatusCommand.Create(context));
        root.Subcommands.Add(DoctorCommand.Create(context));
        root.Subcommands.Add(UpCommand.Create(context));
        root.Subcommands.Add(DownCommand.Create(context));
        root.Subcommands.Add(AddCommand.Create(context));
        root.Subcommands.Add(RemoveCommand.Create(context));
        root.Subcommands.Add(TrustCommand.CreateTrust(context));
        root.Subcommands.Add(TrustCommand.CreateUntrust(context));
        return root;
    }
}
