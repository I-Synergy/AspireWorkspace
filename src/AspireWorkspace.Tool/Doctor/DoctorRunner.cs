using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using AspireWorkspace.Certificates;
using AspireWorkspace.Endpoints;
using AspireWorkspace.Http;
using AspireWorkspace.Tool.Gateway;

namespace AspireWorkspace.Tool.Doctor;

/// <summary>Runs the environment checks of <c>aspire-workspace doctor</c>.</summary>
internal sealed class DoctorRunner(WorkspaceSettings settings, DateTimeOffset now)
{
    private static readonly TimeSpan ExpiryWarning = TimeSpan.FromDays(30);

    public async Task<IReadOnlyList<DoctorCheck>> RunAsync(CancellationToken cancellationToken)
    {
        var checks = new List<DoctorCheck>
        {
            new("Settings", DoctorStatus.Ok, $"domain={settings.Domain} port={settings.GatewayPort} crlPort={settings.CrlPort} directory={settings.DirectoryPath}"),
        };

        var store = new WorkspaceCertificateStore(settings.CertificatesPath);
        checks.AddRange(CheckCertificates(store));
        checks.Add(CheckDirectory());
        var running = GatewayLock.ReadRunning(settings);
        checks.Add(CheckPort(running));
        checks.Add(await CheckGatewayHealthAsync(store, running, cancellationToken));
        checks.Add(await CheckCrlAsync(running, cancellationToken));
        checks.Add(await CheckNameResolutionAsync(cancellationToken));
        checks.Add(CheckSystemTrust(store));
        checks.AddRange(await CheckEntriesAsync(cancellationToken));
        return checks;
    }

    private IEnumerable<DoctorCheck> CheckCertificates(WorkspaceCertificateStore store)
    {
        var status = store.Inspect(settings.Domain, settings.CrlPort);
        if (!status.CaExists || !status.LeafExists)
        {
            yield return new DoctorCheck("Certificates", DoctorStatus.Failed, $"CA/leaf missing in {settings.CertificatesPath}. Run 'aspire-workspace init'.");
            yield break;
        }

        yield return !status.CaMatchesDomain || !status.LeafMatchesDomain
            ? new DoctorCheck("Certificates", DoctorStatus.Failed, $"They do not match domain '{settings.Domain}' / CRL port {settings.CrlPort}. Run 'aspire-workspace init' (a new CA needs trusting again if the domain changed).")
            : new DoctorCheck("Certificates", DoctorStatus.Ok, $"CA and leaf cover *.{settings.Domain}");

        yield return Expiry("CA validity", status.CaNotAfter);
        yield return Expiry("Leaf validity", status.LeafNotAfter);
        yield return status.CrlNextUpdate is { } next && next > now + ExpiryWarning
            ? new DoctorCheck("CRL", DoctorStatus.Ok, $"valid until {next:yyyy-MM-dd}")
            : new DoctorCheck("CRL", DoctorStatus.Warning, "missing or about to expire; 'aspire-workspace init' or 'start' regenerates it.");
    }

    private DoctorCheck Expiry(string name, DateTimeOffset? notAfter)
    {
        if (notAfter is not { } expires)
        {
            return new DoctorCheck(name, DoctorStatus.Failed, "unknown");
        }

        var left = expires - now;
        return left <= TimeSpan.Zero
            ? new DoctorCheck(name, DoctorStatus.Failed, $"expired on {expires:yyyy-MM-dd}. Run 'aspire-workspace init'.")
            : left < ExpiryWarning
                ? new DoctorCheck(name, DoctorStatus.Warning, $"expires in {left.Days} days ({expires:yyyy-MM-dd}); 'init' or 'start' renews it.")
                : new DoctorCheck(name, DoctorStatus.Ok, $"valid until {expires:yyyy-MM-dd}");
    }

    private DoctorCheck CheckDirectory()
    {
        try
        {
            DirectoryPermissions.Create(settings.DirectoryPath);
            var probe = Path.Combine(settings.DirectoryPath, $".doctor-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new DoctorCheck("Directory", DoctorStatus.Failed, $"{settings.DirectoryPath} is not writable: {ex.Message}");
        }

        var isPrivate = DirectoryPermissions.IsPrivateToUser(settings.DirectoryPath, out var detail);
        return new DoctorCheck("Directory", isPrivate ? DoctorStatus.Ok : DoctorStatus.Warning, $"writable; {detail}");
    }

    private DoctorCheck CheckPort(GatewayLockInfo? running)
    {
        if (running is not null)
        {
            return new DoctorCheck("Port", DoctorStatus.Ok, $"{settings.GatewayPort} is used by the workspace gateway (pid {running.Pid})");
        }

        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, settings.GatewayPort);
            listener.Start();
            listener.Stop();
            return new DoctorCheck("Port", DoctorStatus.Ok, $"{settings.GatewayPort} is free (gateway not running; start it with 'aspire-workspace start')");
        }
        catch (SocketException ex)
        {
            return new DoctorCheck("Port", DoctorStatus.Failed, $"{settings.GatewayPort} is in use by another program ({ex.SocketErrorCode}). Set ASPIRE_WORKSPACE_PORT or free the port.");
        }
    }

    private async Task<DoctorCheck> CheckGatewayHealthAsync(WorkspaceCertificateStore store, GatewayLockInfo? running, CancellationToken cancellationToken)
    {
        if (running is null)
        {
            return new DoctorCheck("Gateway", DoctorStatus.Warning, "not running; stable URLs do not work until 'aspire-workspace start' runs.");
        }

        if (!File.Exists(store.CaCertificatePath))
        {
            return new DoctorCheck("Gateway", DoctorStatus.Warning, "running, but the CA is missing so health cannot be verified.");
        }

        try
        {
            using var handler = WorkspaceHttp.CreateTrustingHandler(store.CaCertificatePath);
            handler.SslOptions.TargetHost = $"doctor.{settings.Domain}";
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
            using var response = await client.GetAsync($"https://127.0.0.1:{running.Port}{GatewayHost.HealthPath}", cancellationToken);
            return response.IsSuccessStatusCode
                ? new DoctorCheck("Gateway", DoctorStatus.Ok, $"healthy on port {running.Port}")
                : new DoctorCheck("Gateway", DoctorStatus.Failed, $"health endpoint returned {(int)response.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new DoctorCheck("Gateway", DoctorStatus.Failed, $"health check failed: {ex.Message}");
        }
    }

    private async Task<DoctorCheck> CheckCrlAsync(GatewayLockInfo? running, CancellationToken cancellationToken)
    {
        if (running is null)
        {
            return new DoctorCheck("CRL endpoint", DoctorStatus.Ok, "not checked (gateway not running)");
        }

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var bytes = await client.GetByteArrayAsync(WorkspaceCertificateStore.CrlUrl(settings.CrlPort), cancellationToken);
            return new DoctorCheck("CRL endpoint", DoctorStatus.Ok, $"{WorkspaceCertificateStore.CrlUrl(settings.CrlPort)} serves {bytes.Length} bytes");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new DoctorCheck("CRL endpoint", DoctorStatus.Warning, $"not served ({ex.Message}); Windows Schannel clients (curl) need --ssl-no-revoke until it is.");
        }
    }

    private async Task<DoctorCheck> CheckNameResolutionAsync(CancellationToken cancellationToken)
    {
        var host = $"doctor-check.{settings.Domain}";
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            return addresses.Length > 0 && addresses.All(IPAddress.IsLoopback)
                ? new DoctorCheck("Name resolution", DoctorStatus.Ok, $"{host} -> {string.Join(", ", addresses.Select(a => a.ToString()))}")
                : new DoctorCheck("Name resolution", DoctorStatus.Failed, $"{host} resolves to a non-loopback address: {string.Join(", ", addresses.Select(a => a.ToString()))}");
        }
        catch (SocketException ex)
        {
            return new DoctorCheck("Name resolution", DoctorStatus.Failed, $"{host} does not resolve ({ex.Message}). '*.localhost' must resolve to loopback; add hosts entries or use a domain that does.");
        }
    }

    private static DoctorCheck CheckSystemTrust(WorkspaceCertificateStore store)
    {
        if (!File.Exists(store.LeafCertificatePath) || !File.Exists(store.CaCertificatePath))
        {
            return new DoctorCheck("System trust", DoctorStatus.Warning, "no certificates to check");
        }

        using var leaf = X509CertificateLoader.LoadCertificateFromFile(store.LeafCertificatePath);
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        return chain.Build(leaf)
            ? new DoctorCheck("System trust", DoctorStatus.Ok, ".NET trusts the CA through the system store (browsers, curl and HttpClient work out of the box)")
            : new DoctorCheck("System trust", DoctorStatus.Warning, "the system store does not trust the CA. .NET clients can use WorkspaceHttp.CreateTrustingHandler; browsers/curl need 'aspire-workspace trust' or manual import.");
    }

    private async Task<IEnumerable<DoctorCheck>> CheckEntriesAsync(CancellationToken cancellationToken)
    {
        var results = new List<DoctorCheck>();
        var byName = new EndpointDirectoryReader(settings.DirectoryPath).ReadLiveByName();
        if (byName.Count == 0)
        {
            results.Add(new DoctorCheck("Services", DoctorStatus.Ok, "no live services published"));
            return results;
        }

        foreach (var (name, entries) in byName.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            foreach (var entry in entries)
            {
                var endpoint = entry.PreferredEndpoint;
                var label = $"Service {name} (pid {entry.AppHostPid})";
                if (endpoint is null || !Uri.TryCreate(endpoint.Url, UriKind.Absolute, out var uri))
                {
                    results.Add(new DoctorCheck(label, DoctorStatus.Warning, "no usable endpoint"));
                    continue;
                }

                try
                {
                    using var client = new TcpClient();
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    await client.ConnectAsync(uri.Host, uri.Port, timeout.Token);
                    results.Add(new DoctorCheck(label, DoctorStatus.Ok, $"{endpoint.Url} reachable"));
                }
                catch (Exception ex) when (ex is SocketException or OperationCanceledException)
                {
                    results.Add(new DoctorCheck(label, DoctorStatus.Warning, $"{endpoint.Url} is not accepting connections (the resource may still be starting or stopped)."));
                }
            }
        }

        return results;
    }
}
