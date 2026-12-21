using AspireWorkspace;
using AspireWorkspace.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.ServiceDiscovery;

namespace MauiSample.App;

public static class MauiProgram
{
    /// <summary>The Aspire resource name of the API; also the name it is published under in the workspace.</summary>
    public const string ApiName = "weather";

    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        // Service discovery, resilience and OpenTelemetry (the usual Aspire defaults for a MAUI app).
        builder.AddServiceDefaults();

        // HTTPS only: service discovery ignores any http endpoint, and the addresses below are https.
        builder.Services.Configure<ServiceDiscoveryOptions>(options => options.AllowedSchemes = ["https"]);

        // 1. Through Aspire service discovery: the AppHost's WithReference(...) puts the API's direct https endpoint
        //    in services__weather__https__0. The base address is the resource name.
        builder.Services.AddHttpClient(ApiClients.Direct, client => client.BaseAddress = new Uri($"https://{ApiName}"));

        // 2. Through the workspace gateway: the stable name https://weather.dev.localhost. The workspace CA is trusted
        //    for this client only; nothing is added to the system trust store.
        var settings = WorkspaceSettings.Load();
        builder.Services
            .AddHttpClient(ApiClients.Workspace, client => client.BaseAddress = new Uri(settings.StableUrl(ApiName)))
            .ConfigurePrimaryHttpMessageHandler(() => WorkspaceHttp.CreateTrustingHandler(settings));

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
