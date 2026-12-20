// The API the MAUI sample calls. The AppHost gives it an HTTPS endpoint only (no HTTP) and publishes it
// under the stable name "weather" (https://weather.dev.localhost).
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Log every request with the address it came in on, so the Aspire dashboard shows which route the MAUI app used.
app.Use(async (context, next) =>
{
    app.Logger.LogInformation("{Method} {Path} via {Scheme}://{Host}", context.Request.Method, context.Request.Path, context.Request.Scheme, context.Request.Host);
    await next();
});

app.MapGet("/",() => Results.Text("MauiSample API: GET /weatherforecast"));
app.MapGet("/health", () => "ok");
app.MapGet("/weatherforecast", (HttpRequest request) => new
{
    // Shows which address the caller used: the direct Aspire endpoint or the stable workspace URL.
    host = request.Host.Value,
    scheme = request.Scheme,
    forecast = Enumerable.Range(1, 3).Select(day => new
    {
        date = DateOnly.FromDateTime(DateTime.Now.AddDays(day)),
        temperatureC = Random.Shared.Next(-10, 35),
    }),
});

app.Run();
