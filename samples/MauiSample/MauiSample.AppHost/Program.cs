// The MAUI sample: an API on an HTTPS endpoint (no HTTP), published as https://weather.dev.localhost, and a Windows MAUI
// app that calls it twice: through Aspire service discovery and through the stable workspace name.
// The MAUI app does not start by itself: press its start button in the Aspire dashboard.
var builder = DistributedApplication.CreateBuilder(args);

var weather = builder.AddDotnetProject("weather", "../MauiSample.Api/MauiSample.Api.csproj")
    .WithHttpsEndpoint()
    .WithWorkspaceEnvironment()
    .PublishToWorkspace("weather");

var app = builder.AddMauiProject("mauiapp", "../MauiSample.App/MauiSample.App.csproj");

app.AddWindowsDevice()
    .WithReference(weather)       // service discovery: services__weather__https__0
    .WithWorkspaceEnvironment();  // the stable URL and the workspace CA, for the call through the gateway

builder.Build().Run();
