using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using AspireWorkspace;
using Microsoft.IdentityModel.Tokens;

// A minimal OpenID Connect issuer. Its issuer URL is the *stable* workspace URL, so it never changes when
// Aspire picks other ports after a restart. The AppHost passes ASPIRE_WORKSPACE_DOMAIN/PORT via WithWorkspaceEnvironment().
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var issuer = WorkspaceSettings.Load().StableUrl("identity");
var rsa = RSA.Create(2048);
var key = new RsaSecurityKey(rsa) { KeyId = Guid.NewGuid().ToString("N")[..8] };

app.MapGet("/", () => Results.Text("Identity sample: OpenID Connect issuer at " + issuer));
app.MapGet("/health", () => Results.Ok(new { status = "ok", issuer }));
app.MapGet("/.well-known/openid-configuration", () => Results.Json(new
{
    issuer,
    jwks_uri = issuer + "/jwks",
    token_endpoint = issuer + "/token",
    id_token_signing_alg_values_supported = new[] { "RS256" },
    subject_types_supported = new[] { "public" },
    response_types_supported = new[] { "token" },
}));
app.MapGet("/jwks", () =>
{
    var parameters = rsa.ExportParameters(false);
    return Results.Json(new
    {
        keys = new[]
        {
            new { kty = "RSA", use = "sig", alg = "RS256", kid = key.KeyId, n = Base64UrlEncoder.Encode(parameters.Modulus), e = Base64UrlEncoder.Encode(parameters.Exponent) },
        },
    });
});
app.MapPost("/token", () =>
{
    var jwt = new JwtSecurityToken(issuer, "consumer", [new Claim("sub", "sample-user")], DateTime.UtcNow, DateTime.UtcNow.AddMinutes(10),
        new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
    return Results.Json(new { access_token = new JwtSecurityTokenHandler().WriteToken(jwt), token_type = "Bearer" });
});

app.Run();
