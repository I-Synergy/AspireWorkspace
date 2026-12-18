using System.CommandLine;

namespace AspireWorkspace.Tool.Cli;

internal static class TrustCommand
{
    public static Command CreateTrust(WorkspaceCliContext context)
    {
        var yes = new Option<bool>("--yes", "-y") { Description = "Do not ask for confirmation." };
        var command = new Command("trust", "Explicitly add the workspace CA to the current user's trust store (Windows). Prints what it does first and asks.");
        command.Options.Add(yes);
        command.SetAction(parse => TrustFlow.Trust(context, context.LoadSettings(), parse.GetValue(yes)));
        return command;
    }

    public static Command CreateUntrust(WorkspaceCliContext context)
    {
        var yes = new Option<bool>("--yes", "-y") { Description = "Do not ask for confirmation." };
        var command = new Command("untrust", "Remove the workspace CA from the current user's trust store (Windows).");
        command.Options.Add(yes);
        command.SetAction(parse => TrustFlow.Untrust(context, context.LoadSettings(), parse.GetValue(yes)));
        return command;
    }
}
