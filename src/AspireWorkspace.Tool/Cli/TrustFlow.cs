using System.Security.Cryptography.X509Certificates;
using AspireWorkspace.Certificates;

namespace AspireWorkspace.Tool.Cli;

/// <summary>The explicit, announced trust and untrust steps shared by <c>init --trust</c>, <c>trust</c> and <c>untrust</c>.</summary>
internal static class TrustFlow
{
    public static int Trust(WorkspaceCliContext context, WorkspaceSettings settings, bool assumeYes)
    {
        var store = new WorkspaceCertificateStore(settings.CertificatesPath);
        if (!File.Exists(store.CaCertificatePath))
        {
            context.Error.WriteLine("No CA found. Run 'aspire-workspace init' first.");
            return 1;
        }

        if (!context.TrustStore.IsSupported)
        {
            context.Out.WriteLine("This platform has no automatic user trust store. Do this yourself:");
            context.Out.WriteLine(context.TrustStore.ManualInstructions(store.CaCertificatePath));
            return 0;
        }

        using var ca = store.LoadCaCertificate();
        if (context.TrustStore.Contains(ca))
        {
            context.Out.WriteLine($"The CA is already trusted in {context.TrustStore.Name}.");
            return 0;
        }

        context.Out.WriteLine($"This will add the workspace CA to {context.TrustStore.Name} (current user only, not machine-wide):");
        context.Out.WriteLine($"  subject    {ca.Subject}");
        context.Out.WriteLine($"  thumbprint {ca.Thumbprint}");
        context.Out.WriteLine($"  scope      the CA is name-constrained to *.{settings.Domain} and {settings.Domain}; it cannot vouch for other sites.");
        context.Out.WriteLine("Windows may show its own confirmation dialog.");
        if (!assumeYes && !Confirm(context, "Add it now? [y/N] "))
        {
            context.Out.WriteLine("Nothing was changed.");
            return 2;
        }

        context.TrustStore.Add(ca);
        context.Out.WriteLine("Done. Undo with 'aspire-workspace untrust'.");
        return 0;
    }

    public static int Untrust(WorkspaceCliContext context, WorkspaceSettings settings, bool assumeYes)
    {
        var store = new WorkspaceCertificateStore(settings.CertificatesPath);
        if (!context.TrustStore.IsSupported)
        {
            context.Out.WriteLine("This platform has no automatic user trust store. Remove the CA you installed manually:");
            context.Out.WriteLine(context.TrustStore.ManualInstructions(store.CaCertificatePath));
            return 0;
        }

        if (!File.Exists(store.CaCertificatePath))
        {
            context.Error.WriteLine($"No CA at {store.CaCertificatePath}; nothing to untrust.");
            return 1;
        }

        using var ca = store.LoadCaCertificate();
        context.Out.WriteLine($"This will remove the workspace CA ({ca.Thumbprint}) from {context.TrustStore.Name}.");
        if (!assumeYes && !Confirm(context, "Remove it now? [y/N] "))
        {
            context.Out.WriteLine("Nothing was changed.");
            return 2;
        }

        context.Out.WriteLine(context.TrustStore.Remove(ca) ? "Removed." : "The CA was not in the store.");
        return 0;
    }

    private static bool Confirm(WorkspaceCliContext context, string question)
    {
        context.Out.Write(question);
        var answer = context.In.ReadLine();
        return answer is not null && (answer.Trim().Equals("y", StringComparison.OrdinalIgnoreCase) || answer.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase));
    }
}
