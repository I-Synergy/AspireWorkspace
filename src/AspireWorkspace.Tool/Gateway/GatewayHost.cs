using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Yarp.ReverseProxy.Forwarder;
using Yarp.ReverseProxy.Configuration;

using AspireWorkspace.Control.Gateway;

namespace AspireWorkspace.Tool.Gateway;

/// <summary>Builds the gateway: a Kestrel host bound to loopback only, serving YARP routes derived from the endpoint directory.</summary>
internal static class GatewayHost
{
    public const string HealthPath = GatewayPaths.Health;

    public static GatewayInstance Create(GatewayOptions options, Action<ILoggingBuilder>? configureLogging = null)
    {
        var settings = options.Settings;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(o =>
        {
            o.SingleLine = true;
            o.TimestampFormat = "HH:mm:ss.fff ";
        });
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Logging.AddFilter("Yarp", LogLevel.Warning);
        configureLogging?.Invoke(builder.Logging);

        var crlEnabled = options.CrlPort is { } requestedCrlPort && options.CrlPath is not null && CanBind(requestedCrlPort);
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            void Secure(ListenOptions listen)
            {
                if (options.Certificate is { } certificate)
                {
                    listen.UseHttps(certificate);
                }
            }

            kestrel.Listen(IPAddress.Loopback, options.Port, Secure);
            if (options.IncludeIPv6 && Socket.OSSupportsIPv6)
            {
                kestrel.Listen(IPAddress.IPv6Loopback, options.Port == 0 ? 0 : options.Port, Secure);
            }

            if (crlEnabled)
            {
                kestrel.Listen(IPAddress.Loopback, options.CrlPort!.Value);
            }
        });

        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton(sp => new DirectoryProxyConfigProvider(
            sp.GetRequiredService<WorkspaceSettings>(),
            sp.GetRequiredService<ILogger<DirectoryProxyConfigProvider>>(),
            options.ReloadDebounce,
            options.PollInterval));
        builder.Services.AddSingleton<IProxyConfigProvider>(sp => sp.GetRequiredService<DirectoryProxyConfigProvider>());
        builder.Services.AddSingleton<IForwarderHttpClientFactory, LoopbackForwarderHttpClientFactory>();
        builder.Services.AddReverseProxy();

        var app = builder.Build();
        var provider = app.Services.GetRequiredService<DirectoryProxyConfigProvider>();

        if (crlEnabled)
        {
            var crlPort = options.CrlPort!.Value;
            var crlPath = options.CrlPath!;
            app.Use(async (context, next) =>
            {
                if (context.Connection.LocalPort != crlPort)
                {
                    await next(context);
                    return;
                }

                if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/ca.crl" && File.Exists(crlPath))
                {
                    context.Response.ContentType = "application/pkix-crl";
                    await context.Response.SendFileAsync(crlPath);
                    return;
                }

                context.Response.StatusCode = StatusCodes.Status404NotFound;
            });
        }
        else if (options.CrlPort is { } busy)
        {
            app.Logger.LogWarning("CRL port {Port} is not available; Windows Schannel revocation checks (for example curl without --ssl-no-revoke) will fail until it is free.", busy);
        }

        app.MapGet(HealthPath, () => Results.Json(new { status = "ok", domain = settings.Domain, services = provider.ServiceNames }));
        app.MapReverseProxy();
        app.MapFallback(context => NotFoundResponder.WriteAsync(context, settings, provider.ServiceNames));
        return new GatewayInstance(app);
    }

    private static bool CanBind(int port)
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
