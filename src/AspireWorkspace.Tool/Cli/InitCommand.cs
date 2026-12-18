using System.CommandLine;
using AspireWorkspace.Certificates;

namespace AspireWorkspace.Tool.Cli;

internal static class InitCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var trust = new Option<bool>("--trust") { Description = "Also add the CA to the current user's trust store (prints what it does and asks first)." };
        var yes = new Option<bool>("--yes", "-y") { Description = "With --trust: do not ask for confirmation." };
        var command = new Command("init", "Create the workspace CA and the *.<domain> certificate in the per-user data directory.");
        command.Options.Add(trust);
        command.Options.Add(yes);
        command.SetAction(parse =>
        {
            var settings = context.LoadSettings();
            var store = new WorkspaceCertificateStore(settings.CertificatesPath);
            var outcome = store.Ensure(settings.Domain, settings.CrlPort, context.Now());

            context.Out.WriteLine(outcome == EnsureOutcomes.None ? "Certificates are already in place." : $"Certificates updated ({outcome}).");
            context.Out.WriteLine($"  domain      {settings.Domain}  (*.{settings.Domain})");
            context.Out.WriteLine($"  CA          {store.CaCertificatePath}");
            context.Out.WriteLine($"  CA SPKI     sha256/{store.GetCaSpkiSha256()}");
            context.Out.WriteLine($"  directory   {settings.DirectoryPath}");
            if (outcome.HasFlag(EnsureOutcomes.CaCreated))
            {
                context.Out.WriteLine("A new CA was created: clients must trust it (see 'aspire-workspace trust' or the README).");
            }

            return parse.GetValue(trust) ? TrustFlow.Trust(context, settings, parse.GetValue(yes)) : 0;
        });
        return command;
    }
}
