using System.Net;
using System.Net.Sockets;
using AspireWorkspace.Certificates;
using AspireWorkspace.Endpoints;
using AspireWorkspace.Http;
using AspireWorkspace.Control.Gateway;

namespace AspireWorkspace.Control.Doctor;

/// <summary>Runs the environment checks of <c>aspire-workspace doctor</c>.</summary>
/// <param name="settings">The workspace settings.</param>
/// <param name="now">The current time.</param>
/// <param name="scope">When given (the AppHosts of a workspace file), only these services are checked and a listed one that is not running is reported; other live services are ignored.</param>
internal sealed class DoctorRunner(WorkspaceSettings settings, DateTimeOffset now, IReadOnlySet<string>? scope = null)
{
    private static readonly TimeSpan ExpiryWarning = TimeSpan.FromDays(30);

    public async Task<IReadOnlyList<DoctorCheck>> RunAsync(CancellationToken cancellationToken)
    {
        var checks = new List<DoctorCheck>
        {
            new("settings", "Settings", DoctorStatus.Ok, $"domain={settings.Domain} port={settings.GatewayPort} crlPort={settings.CrlPort} directory={settings.DirectoryPath}"),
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
            yield return new DoctorCheck("certificates", "Certificates", DoctorStatus.Failed, $"CA/leaf missing in {settings.CertificatesPath}. Run 'aspire-workspace init'.", "init");
            yield break;
        }

        yield return !status.CaMatchesDomain || !status.LeafMatchesDomain
            ? new DoctorCheck("certificates", "Certificates", DoctorStatus.Failed, $"They do not match domain '{settings.Domain}' / CRL port {settings.CrlPort}. Run 'aspire-workspace init' (a new CA needs trusting again if the domain changed).", "init")
            : new DoctorCheck("certificates", "Certificates", DoctorStatus.Ok, $"CA and leaf cover *.{settings.Domain}");

        yield return Expiry("ca-validity", "CA validity", status.CaNotAfter);
        yield return Expiry("leaf-validity", "Leaf validity", status.LeafNotAfter);
        yield return status.CrlNextUpdate is { } next && next > now + ExpiryWarning
            ? new DoctorCheck("crl", "CRL", DoctorStatus.Ok, $"valid until {next:yyyy-MM-dd}")
            : new DoctorCheck("crl", "CRL", DoctorStatus.Warning, "missing or about to expire; 'aspire-workspace init' or 'start' regenerates it.", "init");
    }

    private DoctorCheck Expiry(string id, string name, DateTimeOffset? notAfter)
    {
        if (notAfter is not { } expires)
        {
            return new DoctorCheck(id, name, DoctorStatus.Failed, "unknown", "init");
        }

        var left = expires - now;
        return left <= TimeSpan.Zero
            ? new DoctorCheck(id, name, DoctorStatus.Failed, $"expired on {expires:yyyy-MM-dd}. Run 'aspire-workspace init'.", "init")
            : left < ExpiryWarning
                ? new DoctorCheck(id, name, DoctorStatus.Warning, $"expires in {left.Days} days ({expires:yyyy-MM-dd}); 'init' or 'start' renews it.", "init")
                : new DoctorCheck(id, name, DoctorStatus.Ok, $"valid until {expires:yyyy-MM-dd}");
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
            return new DoctorCheck("directory", "Directory", DoctorStatus.Failed, $"{settings.DirectoryPath} is not writable: {ex.Message}");
        }

        var isPrivate = DirectoryPermissions.IsPrivateToUser(settings.DirectoryPath, out var detail);
        return new DoctorCheck("directory", "Directory", isPrivate ? DoctorStatus.Ok : DoctorStatus.Warning, $"writable; {detail}");
    }

    private DoctorCheck CheckPort(GatewayLockInfo? running)
    {
        if (running is not null)
        {
            return new DoctorCheck("port", "Port", DoctorStatus.Ok, $"{settings.GatewayPort} is used by the workspace gateway (pid {running.Pid})");
        }

        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, settings.GatewayPort);
            listener.Start();
            listener.Stop();
            return new DoctorCheck("port", "Port", DoctorStatus.Ok, $"{settings.GatewayPort} is free (gateway not running; start it with 'aspire-workspace start')");
        }
        catch (SocketException ex)
        {
            return new DoctorCheck("port", "Port", DoctorStatus.Failed, $"{settings.GatewayPort} is in use by another program ({ex.SocketErrorCode}). Set ASPIRE_WORKSPACE_PORT or free the port.");
        }
    }

    private async Task<DoctorCheck> CheckGatewayHealthAsync(WorkspaceCertificateStore store, GatewayLockInfo? running, CancellationToken cancellationToken)
    {
        if (running is null)
        {
            return new DoctorCheck("gateway", "Gateway", DoctorStatus.Warning, "not running; stable URLs do not work until 'aspire-workspace start' runs.", "start");
        }

        if (!File.Exists(store.CaCertificatePath))
        {
            return new DoctorCheck("gateway", "Gateway", DoctorStatus.Warning, "running, but the CA is missing so health cannot be verified.", "init");
        }

        try
        {
            using var handler = WorkspaceHttp.CreateTrustingHandler(store.CaCertificatePath);
            // Request the real name (so the certificate name is validated against it) but connect to loopback.
            var port = running.Port;
            handler.ConnectCallback = async (_, token) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), token).ConfigureAwait(false);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
            using var response = await client.GetAsync($"https://doctor.{settings.Domain}:{running.Port}{GatewayPaths.Health}", cancellationToken);
            return response.IsSuccessStatusCode
                ? new DoctorCheck("gateway", "Gateway", DoctorStatus.Ok, $"healthy on port {running.Port}")
                : new DoctorCheck("gateway", "Gateway", DoctorStatus.Failed, $"health endpoint returned {(int)response.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new DoctorCheck("gateway", "Gateway", DoctorStatus.Failed, $"health check failed: {ex.Message}");
        }
    }

    private async Task<DoctorCheck> CheckCrlAsync(GatewayLockInfo? running, CancellationToken cancellationToken)
    {
        if (running is null)
        {
            return new DoctorCheck("crl-endpoint", "CRL endpoint", DoctorStatus.Ok, "not checked (gateway not running)");
        }

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var bytes = await client.GetByteArrayAsync(WorkspaceCertificateStore.CrlUrl(settings.CrlPort), cancellationToken);
            return new DoctorCheck("crl-endpoint", "CRL endpoint", DoctorStatus.Ok, $"{WorkspaceCertificateStore.CrlUrl(settings.CrlPort)} serves {bytes.Length} bytes");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new DoctorCheck("crl-endpoint", "CRL endpoint", DoctorStatus.Warning, $"not served ({ex.Message}); Windows Schannel clients (curl) need --ssl-no-revoke until it is.");
        }
    }

    private async Task<DoctorCheck> CheckNameResolutionAsync(CancellationToken cancellationToken)
    {
        var host = $"doctor-check.{settings.Domain}";
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            return addresses.Length > 0 && addresses.All(IPAddress.IsLoopback)
                ? new DoctorCheck("name-resolution", "Name resolution", DoctorStatus.Ok, $"{host} -> {string.Join(", ", addresses.Select(a => a.ToString()))}")
                : new DoctorCheck("name-resolution", "Name resolution", DoctorStatus.Failed, $"{host} resolves to a non-loopback address: {string.Join(", ", addresses.Select(a => a.ToString()))}");
        }
        catch (SocketException ex)
        {
            return new DoctorCheck("name-resolution", "Name resolution", DoctorStatus.Failed, $"{host} does not resolve ({ex.Message}). '*.localhost' must resolve to loopback; add hosts entries or use a domain that does.");
        }
    }

    private static DoctorCheck CheckSystemTrust(WorkspaceCertificateStore store) => SystemTrust.IsTrusted(store) switch
    {
        null => new DoctorCheck("system-trust", "System trust", DoctorStatus.Warning, "no certificates to check", "init"),
        true => new DoctorCheck("system-trust", "System trust", DoctorStatus.Ok, ".NET trusts the CA through the system store (browsers, curl and HttpClient work out of the box)"),
        false => new DoctorCheck("system-trust", "System trust", DoctorStatus.Warning, "the system store does not trust the CA. .NET clients can use WorkspaceHttp.CreateTrustingHandler; browsers/curl need 'aspire-workspace trust' or manual import.", "trust"),
    };

    private async Task<IEnumerable<DoctorCheck>> CheckEntriesAsync(CancellationToken cancellationToken)
    {
        var results = new List<DoctorCheck>();
        var live = new EndpointDirectoryReader(settings.DirectoryPath).ReadLiveByName();
        var byName = live.Where(p => scope is null || scope.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
        if (scope is not null)
        {
            foreach (var missing in scope.Where(n => !live.ContainsKey(n)).Order(StringComparer.Ordinal))
            {
                results.Add(new DoctorCheck($"service:{missing}", $"Service {missing}", DoctorStatus.Warning, "listed in the workspace file but not running. Run 'aspire-workspace up'.", "up"));
            }
        }

        if (byName.Count == 0 && results.Count == 0)
        {
            results.Add(new DoctorCheck("services", "Services", DoctorStatus.Ok, "no live services published"));
            return results;
        }

        foreach (var (name, entries) in byName.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            foreach (var entry in entries)
            {
                var endpoint = entry.PreferredEndpoint;
                var label = $"Service {name} (pid {entry.AppHostPid})";
                var id = $"service:{name}:{entry.AppHostPid}";
                if (endpoint is null || !Uri.TryCreate(endpoint.Url, UriKind.Absolute, out var uri))
                {
                    results.Add(new DoctorCheck(id, label, DoctorStatus.Warning, "no usable endpoint"));
                    continue;
                }

                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    await CanConnectAsync(uri.Host, uri.Port, timeout.Token);
                    results.Add(new DoctorCheck(id, label, DoctorStatus.Ok, $"{endpoint.Url} reachable"));
                }
                catch (Exception ex) when (ex is SocketException or OperationCanceledException or AggregateException)
                {
                    results.Add(new DoctorCheck(id, label, DoctorStatus.Warning, $"{endpoint.Url} is not accepting connections (the resource may still be starting or stopped)."));
                }
            }
        }

        return results;
    }
    // Prefer IPv4: try 127.0.0.1 first and only fall back to ::1 after a short head start (Happy Eyeballs style).
    // Without the head start a refused ::1 connect would eat the whole timeout on Windows, which retries it for ~2s.
    private static async Task CanConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        var addresses = (await Dns.GetHostAddressesAsync(host, cancellationToken))
            .OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
            .ToArray();
        var attempts = addresses.Select(async (address, index) =>
        {
            if (index > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250 * index), cancellationToken);
            }
            using var client = new TcpClient(address.AddressFamily);
            await client.ConnectAsync(address, port, cancellationToken);
        }).ToList();

        while (attempts.Count > 0)
        {
            var done = await Task.WhenAny(attempts);
            attempts.Remove(done);
            if (done.IsCompletedSuccessfully)
            {
                return;
            }
            if (attempts.Count == 0)
            {
                await done; // rethrow the last failure
            }
        }
    }
}
