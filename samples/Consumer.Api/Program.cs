using AspireWorkspace;
using AspireWorkspace.Http;
using Microsoft.AspNetCore.Authentication.JwtBearer;

// Validates tokens issued by the Identity sample, which lives in another AppHost. The authority is the stable URL
// (IDENTITY_URL, set by ReferenceWorkspace); the workspace CA is trusted for this client only, not machine-wide.
var builder = WebApplication.CreateBuilder(args);
var settings = WorkspaceSettings.Load();
var authority = Environment.GetEnvironmentVariable("IDENTITY_URL") ?? settings.StableUrl("identity");
var caPath = Environment.GetEnvironmentVariable("ASPIRE_WORKSPACE_CA") ?? Path.Combine(settings.CertificatesPath, "ca.pem");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.Authority = authority;
    options.RequireHttpsMetadata = true;
    options.MapInboundClaims = false;
    options.TokenValidationParameters.ValidateAudience = true;
    options.TokenValidationParameters.ValidAudience = "consumer";
    options.BackchannelHttpHandler = WorkspaceHttp.CreateTrustingHandler(caPath);
    options.RefreshInterval = TimeSpan.FromSeconds(1); // pick up the new signing key quickly after Identity restarts
});
builder.Services.AddAuthorization();
builder.Services.AddHttpClient("identity").ConfigurePrimaryHttpMessageHandler(() => WorkspaceHttp.CreateTrustingHandler(caPath));

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Text("Consumer sample: validates tokens issued by " + authority));
app.MapGet("/health", () => "ok");
app.MapGet("/config", () => new { authority, ca = caPath });
app.MapGet("/whoami", (HttpContext context) => new { sub = context.User.FindFirst("sub")?.Value, iss = context.User.FindFirst("iss")?.Value }).RequireAuthorization();
app.MapGet("/call-identity", async (IHttpClientFactory factory) =>
{
    try
    {
        var response = await factory.CreateClient("identity").GetAsync(authority + "/health");
        return Results.Text($"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }
    catch (HttpRequestException ex)
    {
        return Results.Text("ERR " + ex.GetType().Name + ": " + ex.Message, statusCode: 502);
    }
});

app.Run();
