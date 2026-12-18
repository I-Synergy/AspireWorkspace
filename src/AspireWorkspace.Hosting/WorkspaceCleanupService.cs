using Microsoft.Extensions.Hosting;

namespace Aspire.Hosting;

/// <summary>Removes the published entry when the AppHost stops gracefully.</summary>
internal sealed class WorkspaceCleanupService(string directory, string name, int pid) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        WorkspaceRegistry.Remove(directory, name, pid);
        return Task.CompletedTask;
    }
}
