namespace MauiSample.App;

public sealed class App(IServiceProvider services) : Application
{
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new MainPage(services.GetRequiredService<IHttpClientFactory>())) { Title = "MauiSample: calls the weather API" };
}
