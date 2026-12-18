using System.Net.Sockets;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Eventing;
using AspireWorkspace;
using AspireWorkspace.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aspire.Hosting;

/// <summary>AppHost extensions for AspireWorkspace: publish endpoints, reference other AppHosts' services by stable name, and expose the workspace settings.</summary>
public static class WorkspaceHostingExtensions
{
    /// <summary>The default time <see cref="WorkspaceReferenceMode.Direct"/> waits for a live entry.</summary>
    public static readonly TimeSpan DefaultDirectTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Publishes the endpoints Aspire allocated for the resource to the workspace endpoint directory (one file per AppHost process),
    /// so the gateway can serve them at <c>https://&lt;name&gt;.&lt;domain&gt;</c>. The entry is removed when the AppHost stops or the process exits;
    /// entries of crashed AppHosts are ignored because their process is gone.
    /// </summary>
    /// <typeparam name="T">The resource type.</typeparam>
    /// <param name="builder">The resource builder.</param>
    /// <param name="name">The stable service name (lower-case DNS label).</param>
    /// <returns>The same builder.</returns>
    public static IResourceBuilder<T> PublishToWorkspace<T>(this IResourceBuilder<T> builder, string name)
        where T : IResourceWithEndpoints
    {
        ArgumentNullException.ThrowIfNull(builder);
        ServiceName.EnsureValid(name);

        var settings = WorkspaceSettings.Load();
        var directory = settings.DirectoryPath;
        var pid = Environment.ProcessId;
        var start = ProcessLiveness.CurrentProcessStartUtc();
        var writer = new EndpointDirectoryWriter(directory);

        builder.ApplicationBuilder.Eventing.Subscribe<ResourceEndpointsAllocatedEvent>(builder.Resource, (evt, _) =>
        {
            var logger = evt.Services.GetRequiredService<ILoggerFactory>().CreateLogger("AspireWorkspace");
            var endpoints = WorkspaceEntryFactory.AllocatedEndpoints(builder.Resource);
            try
            {
                writer.Write(WorkspaceEntryFactory.Create(name, pid, start, endpoints, DeclaredReferences.Get(builder.Resource)));
                WorkspaceRegistry.Track(directory, name, pid);
                logger.LogInformation("Published '{Name}' to the workspace: {Endpoints} (stable URL {StableUrl})", name, string.Join(", ", endpoints.Select(e => e.Url)), settings.StableUrl(name));
                WarnWhenGatewayIsDown(logger, settings);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not publish '{Name}' to the workspace directory '{Directory}'. Run 'aspire-workspace doctor'.", name, directory);
            }

            return Task.CompletedTask;
        });

        builder.ApplicationBuilder.Services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(_ => new WorkspaceCleanupService(directory, name, pid));
        return builder;
    }

    /// <summary>
    /// Points an environment variable of the resource at a service published by another AppHost.
    /// </summary>
    /// <typeparam name="T">The resource type.</typeparam>
    /// <param name="builder">The resource builder.</param>
    /// <param name="name">The service name published by the other AppHost.</param>
    /// <param name="envVar">The environment variable to set; defaults to <c>&lt;NAME&gt;_URL</c> (for example <c>IDENTITY_URL</c>).</param>
    /// <param name="mode"><see cref="WorkspaceReferenceMode.StableName"/> (default) or <see cref="WorkspaceReferenceMode.Direct"/>.</param>
    /// <param name="timeout">How long <see cref="WorkspaceReferenceMode.Direct"/> waits; defaults to <see cref="DefaultDirectTimeout"/>.</param>
    /// <returns>The same builder.</returns>
    public static IResourceBuilder<T> ReferenceWorkspace<T>(
        this IResourceBuilder<T> builder,
        string name,
        string? envVar = null,
        WorkspaceReferenceMode mode = WorkspaceReferenceMode.StableName,
        TimeSpan? timeout = null)
        where T : IResourceWithEnvironment
    {
        ArgumentNullException.ThrowIfNull(builder);
        ServiceName.EnsureValid(name);
        var variable = envVar ?? WorkspaceEntryFactory.DefaultEnvironmentVariable(name);
        var wait = timeout ?? DefaultDirectTimeout;
        DeclaredReferences.Add(builder.Resource, name);

        return builder.WithEnvironment(async context =>
        {
            var settings = WorkspaceSettings.Load();
            if (mode == WorkspaceReferenceMode.StableName)
            {
                context.EnvironmentVariables[variable] = settings.StableUrl(name);
                return;
            }

            try
            {
                var entry = await new EndpointDirectoryReader(settings.DirectoryPath).WaitForAsync(name, wait, context.CancellationToken).ConfigureAwait(false);
                context.EnvironmentVariables[variable] = entry.PreferredEndpoint?.Url
                    ?? throw new InvalidOperationException($"The live workspace entry for '{name}' (AppHost pid {entry.AppHostPid}) has no endpoints.");
            }
            catch (TimeoutException ex)
            {
                var message = $"Resource '{builder.Resource.Name}' references workspace service '{name}' in Direct mode, but no live entry appeared within {wait.TotalSeconds:0.#}s in '{settings.DirectoryPath}'. Start the AppHost that publishes '{name}', or use WorkspaceReferenceMode.StableName.";
                // The resource logger shows it in the dashboard's console log of the resource; the AppHost logger prints it in the AppHost output.
                context.Logger?.LogError("{Message}", message);
                TryGetAppHostLogger(context)?.LogError("{Message}", message);
                throw new InvalidOperationException(message, ex);
            }
        });
    }

    /// <summary>
    /// Gives the resource what it needs to build issuer URLs and trust the workspace CA:
    /// <c>ASPIRE_WORKSPACE_DOMAIN</c>, <c>ASPIRE_WORKSPACE_PORT</c> and <c>ASPIRE_WORKSPACE_CA</c> (path to <c>ca.pem</c>).
    /// </summary>
    /// <typeparam name="T">The resource type.</typeparam>
    /// <param name="builder">The resource builder.</param>
    /// <returns>The same builder.</returns>
    public static IResourceBuilder<T> WithWorkspaceEnvironment<T>(this IResourceBuilder<T> builder)
        where T : IResourceWithEnvironment
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithEnvironment(context =>
        {
            var settings = WorkspaceSettings.Load();
            context.EnvironmentVariables[WorkspaceSettings.DomainVariable] = settings.Domain;
            context.EnvironmentVariables[WorkspaceSettings.PortVariable] = settings.GatewayPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
            context.EnvironmentVariables["ASPIRE_WORKSPACE_CA"] = Path.Combine(settings.CertificatesPath, "ca.pem");
        });
    }

    private static ILogger? TryGetAppHostLogger(EnvironmentCallbackContext context)
    {
        try
        {
            return context.ExecutionContext.Services.GetService<ILoggerFactory>()?.CreateLogger("AspireWorkspace");
        }
        catch (InvalidOperationException)
        {
            return null; // no service provider (unit tests)
        }
    }

    private static void WarnWhenGatewayIsDown(ILogger logger, WorkspaceSettings settings)
    {
        try
        {
            using var client = new TcpClient();
            var connect = client.ConnectAsync(System.Net.IPAddress.Loopback, settings.GatewayPort);
            if (connect.Wait(TimeSpan.FromMilliseconds(500)) && client.Connected)
            {
                return;
            }
        }
        catch (Exception ex) when (ex is AggregateException or SocketException)
        {
        }

        logger.LogWarning("The AspireWorkspace gateway is not reachable on 127.0.0.1:{Port}; the stable URLs will not work until it runs. Start it with 'aspire-workspace start' or run 'aspire-workspace doctor'.", settings.GatewayPort);
    }
}
