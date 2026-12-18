using System.CommandLine;
using AspireWorkspace.Certificates;
using AspireWorkspace.Control.Gateway;
using AspireWorkspace.Tool.Gateway;

namespace AspireWorkspace.Tool.Cli;

internal static class StartCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var command = new Command("start", "Run the gateway in the foreground (loopback only). Press Ctrl+C to stop.");
        command.SetAction(async (_, cancellationToken) =>
        {
            var settings = context.LoadSettings();
            using var guard = GatewayLock.TryAcquire(settings, settings.GatewayPort);
            if (guard is null)
            {
                var running = GatewayLock.ReadRunning(settings);
                context.Error.WriteLine(running is null
                    ? "Another gateway holds the workspace lock. Run 'aspire-workspace stop' or 'aspire-workspace doctor'."
                    : $"A gateway is already running for this workspace (pid {running.Pid}, port {running.Port}). Use 'aspire-workspace stop' first.");
                return 1;
            }

            var store = new WorkspaceCertificateStore(settings.CertificatesPath);
            var outcome = store.Ensure(settings.Domain, settings.CrlPort, context.Now());
            if (outcome.HasFlag(EnsureOutcomes.CaCreated))
            {
                context.Out.WriteLine($"Created a new workspace CA at {store.CaCertificatePath}. Clients must trust it (aspire-workspace trust).");
            }

            using var certificate = store.LoadServerCertificate();
            var options = new GatewayOptions(settings, settings.GatewayPort, certificate, settings.CrlPort, store.CrlPath);
            await using var gateway = GatewayHost.Create(options);
            try
            {
                await gateway.StartAsync(cancellationToken);
            }
            catch (IOException ex)
            {
                context.Error.WriteLine($"Could not listen on 127.0.0.1:{settings.GatewayPort}: {ex.Message}");
                context.Error.WriteLine("Another program owns the port. Choose another with ASPIRE_WORKSPACE_PORT (or settings.json) or run 'aspire-workspace doctor'.");
                return 1;
            }

            context.Out.WriteLine($"Gateway listening on {string.Join(", ", gateway.Addresses)}  domain={settings.Domain}  directory={settings.DirectoryPath}");
            context.Out.WriteLine($"Health: {settings.StableUrl("any")}{GatewayHost.HealthPath}");
            try
            {
                await gateway.WaitForShutdownAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }

            return 0;
        });
        return command;
    }
}
