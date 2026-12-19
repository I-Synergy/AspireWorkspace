using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using AspireWorkspace.Control.Gateway;

namespace AspireWorkspace.Control.Map;

/// <summary>The parsed <c>/__workspace/stats</c> answer of the gateway.</summary>
internal sealed record GatewayStats(int WindowSeconds, IReadOnlyDictionary<string, MapTraffic> Services)
{
    public const int SupportedSchemaVersion = 1;

    /// <summary>
    /// Parses the answer. Returns <see langword="null"/> for anything that is not exactly the known shape (unknown schema version, wrong types,
    /// negative numbers): the map then shows no traffic instead of wrong traffic. Names that are not valid service names are dropped.
    /// </summary>
    public static GatewayStats? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schemaVersion", out var version) || !TryInt(version, out var v) || v != SupportedSchemaVersion
                || !root.TryGetProperty("windowSeconds", out var window) || !TryInt(window, out var windowSeconds) || windowSeconds <= 0
                || !root.TryGetProperty("services", out var services) || services.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var result = new Dictionary<string, MapTraffic>(StringComparer.Ordinal);
            foreach (var service in services.EnumerateObject())
            {
                if (!ServiceName.IsValid(service.Name))
                {
                    continue;
                }

                if (!TryTraffic(service.Value, out var traffic))
                {
                    return null;
                }

                result[service.Name] = traffic;
            }

            return new GatewayStats(windowSeconds, result);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryInt(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value);
    }

    private static bool TryDouble(JsonElement element, out double value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value);
    }

    private static bool TryTraffic(JsonElement element, out MapTraffic traffic)
    {
        traffic = null!;
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("requests", out var requests) || !TryInt(requests, out var r) || r < 0
            || !element.TryGetProperty("errors", out var errors) || !TryInt(errors, out var e) || e < 0 || e > r
            || !element.TryGetProperty("perSecond", out var perSecond) || !TryDouble(perSecond, out var ps) || ps < 0 || !double.IsFinite(ps)
            || !element.TryGetProperty("errorRate", out var errorRate) || !TryDouble(errorRate, out var er) || er < 0 || er > 1 || !double.IsFinite(er))
        {
            return false;
        }

        traffic = new MapTraffic(r, e, ps, er);
        return true;
    }
}

/// <summary>Reads the counters from the running gateway over the loopback address.</summary>
internal static class GatewayStatsClient
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    /// <summary>Asks the gateway for its counters; <see langword="null"/> on any failure (gateway gone, old gateway, bad answer).</summary>
    public static async Task<GatewayStats?> ReadAsync(WorkspaceSettings settings, int port, CancellationToken cancellationToken)
    {
        var caPath = Path.Combine(settings.CertificatesPath, "ca.pem");
        if (!File.Exists(caPath))
        {
            return null;
        }

        try
        {
            using var ca = X509CertificateLoader.LoadCertificateFromFile(caPath);
            using var handler = new SocketsHttpHandler();
            handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) => IsWorkspaceCertificate(certificate, errors, ca, settings.Domain);
            using var client = new HttpClient(handler) { Timeout = Timeout };
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://127.0.0.1:{port}{GatewayPaths.Stats}");
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return GatewayStats.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or System.Security.Cryptography.CryptographicException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    /// <summary>
    /// Accepts the certificate of the workspace gateway: issued by the workspace CA (a custom root, the system is not consulted) and the
    /// workspace wildcard for <paramref name="domain"/>. The name check of the TLS stack is the one thing relaxed, because the stats endpoint is
    /// addressed by the loopback address and not by a service name; the chain and the certificate's own name still have to match.
    /// </summary>
    internal static bool IsWorkspaceCertificate(X509Certificate? certificate, SslPolicyErrors errors, X509Certificate2 ca, string domain)
    {
        if (certificate is null || (errors & ~(SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors)) != SslPolicyErrors.None)
        {
            return false;
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(ca);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        using var leaf = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        return chain.Build(leaf) && string.Equals(leaf.GetNameInfo(X509NameType.DnsName, forIssuer: false), "*." + domain, StringComparison.OrdinalIgnoreCase);
    }
}
