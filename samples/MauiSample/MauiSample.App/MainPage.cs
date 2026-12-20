namespace MauiSample.App;

/// <summary>
/// One page, two calls to the same API: through Aspire service discovery (the direct https endpoint) and through the
/// workspace gateway (the stable name). Each result shows the address used, the status and the answer, so you can
/// see with your own eyes that the app reached the right API.
/// </summary>
public sealed class MainPage : ContentPage
{
    private readonly IHttpClientFactory _factory;
    private readonly Label _direct = Result();
    private readonly Label _workspace = Result();

    public MainPage(IHttpClientFactory factory)
    {
        _factory = factory;
        var refresh = new Button { Text = "Call the API again" };
        refresh.Clicked += async (_, _) => await CallAsync();

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 24,
                Spacing = 12,
                Children =
                {
                    new Label { Text = "MauiSample", FontSize = 28, FontAttributes = FontAttributes.Bold },
                    new Label { Text = "Both calls must show 200 and https." },
                    Heading("1. Aspire service discovery (direct endpoint)"),
                    _direct,
                    Heading("2. Workspace gateway (stable name)"),
                    _workspace,
                    refresh,
                },
            },
        };

        Loaded += async (_, _) => await CallAsync();
    }

    private static Label Heading(string text) => new() { Text = text, FontSize = 18, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 12, 0, 0) };

    private static Label Result() => new() { Text = "Waiting...", FontFamily = "Consolas" };

    private async Task CallAsync()
    {
        _direct.Text = _workspace.Text = "Calling...";
        await Task.WhenAll(ShowAsync(_direct, ApiClients.Direct), ShowAsync(_workspace, ApiClients.Workspace));
    }

    private async Task ShowAsync(Label target, string clientName)
    {
        using var client = _factory.CreateClient(clientName);
        var url = new Uri(client.BaseAddress!, "weatherforecast");
        try
        {
            using var response = await client.GetAsync("weatherforecast");
            var body = await response.Content.ReadAsStringAsync();
            var mark = response.IsSuccessStatusCode ? "OK" : "FAILED";
            target.Text = $"{mark}  {(int)response.StatusCode}  {url}\n{body}";
        }
        catch (Exception ex)
        {
            target.Text = $"FAILED  {url}\n{ex.GetType().Name}: {ex.Message}";
        }
    }
}
