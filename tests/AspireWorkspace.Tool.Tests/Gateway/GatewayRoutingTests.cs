using System.Diagnostics;
using System.Net;
using AspireWorkspace.Control.Gateway;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Tool.Gateway;

[TestClass]
public sealed class GatewayRoutingTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private sealed class Backend : IAsyncDisposable
    {
        private readonly WebApplication _app;

        private Backend(WebApplication app, string url)
        {
            _app = app;
            Url = url;
        }

        public string Url { get; }

        public static async Task<Backend> StartAsync(string id)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(System.Net.IPAddress.Loopback, 0));
            var app = builder.Build();
            app.MapGet("/who", (HttpContext c) => $"{id}|{c.Request.Host}");
            await app.StartAsync();
            return new Backend(app, app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!.Addresses.First());
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    private static async Task<(GatewayInstance Gateway, HttpClient Client, EndpointDirectoryWriter Writer, WorkspaceSettings Settings)> StartGatewayAsync(TempDirectory temp)
    {
        var settings = WorkspaceSettings.Resolve(name => name == WorkspaceSettings.DirectoryVariable ? temp.Combine("endpoints") : null, temp.Path);
        var options = new GatewayOptions(settings, 0, null, null, null, IncludeIPv6: false, ReloadDebounce: TimeSpan.FromMilliseconds(40), PollInterval: TimeSpan.FromMilliseconds(250));
        var gateway = GatewayHost.Create(options, logging => logging.SetMinimumLevel(LogLevel.Warning));
        await gateway.StartAsync();
        var client = new HttpClient { BaseAddress = gateway.Addresses.Single(), Timeout = TimeSpan.FromSeconds(10) };
        return (gateway, client, new EndpointDirectoryWriter(settings.DirectoryPath), settings);
    }

    private static async Task<string?> GetAsync(HttpClient client, string host, string path = "/who")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = host;
        using var response = await client.SendAsync(request);
        return $"{(int)response.StatusCode}:{await response.Content.ReadAsStringAsync()}";
    }

    private static async Task<string?> PollAsync(Func<Task<string?>> probe, Func<string?, bool> done)
    {
        var sw = Stopwatch.StartNew();
        string? last = null;
        while (sw.Elapsed < Wait)
        {
            last = await probe();
            if (done(last))
            {
                return last;
            }

            await Task.Delay(100);
        }

        return last;
    }

    private static ServiceEntry Entry(string name, string url, int? pid = null, DateTime? start = null, DateTime? updated = null) =>
        new(name, pid ?? Environment.ProcessId, start ?? ProcessLiveness.CurrentProcessStartUtc(), updated ?? DateTime.UtcNow, [new EndpointInfo("http", url)]);

    [TestMethod]
    public async Task Route_AppearsWhenFileIsWritten_AndKeepsPublicHost()
    {
        using var temp = new TempDirectory();
        var (gateway, client, writer, _) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        await using var backend = await Backend.StartAsync("one");

        Assert.StartsWith("404:", (await GetAsync(client, "svc.dev.localhost"))!);
        writer.Write(Entry("svc", backend.Url));

        var result = await PollAsync(() => GetAsync(client, "svc.dev.localhost"), r => r!.StartsWith("200:", StringComparison.Ordinal));
        StringAssert.StartsWith(result, "200:one|svc.dev.localhost", "the backend sees the public host name");
    }

    [TestMethod]
    public async Task Route_SwitchesWhenThePortChanges()
    {
        using var temp = new TempDirectory();
        var (gateway, client, writer, _) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        await using var first = await Backend.StartAsync("first");
        await using var second = await Backend.StartAsync("second");

        writer.Write(Entry("svc", first.Url));
        await PollAsync(() => GetAsync(client, "svc.dev.localhost"), r => r!.Contains("first", StringComparison.Ordinal));
        writer.Write(Entry("svc", second.Url));
        var result = await PollAsync(() => GetAsync(client, "svc.dev.localhost"), r => r!.Contains("second", StringComparison.Ordinal));
        StringAssert.Contains(result, "second");
    }

    [TestMethod]
    public async Task Route_Disappears_WhenTheAppHostProcessDies()
    {
        using var temp = new TempDirectory();
        var (gateway, client, writer, _) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        await using var backend = await Backend.StartAsync("one");
        using var child = Process.Start(OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe", "/c ping -n 60 127.0.0.1 >nul") { CreateNoWindow = true }
            : new ProcessStartInfo("sleep", "60"))!;

        writer.Write(Entry("svc", backend.Url, child.Id, child.StartTime.ToUniversalTime()));
        await PollAsync(() => GetAsync(client, "svc.dev.localhost"), r => r!.StartsWith("200:", StringComparison.Ordinal));

        child.Kill();
        child.WaitForExit();
        var result = await PollAsync(() => GetAsync(client, "svc.dev.localhost"), r => r!.StartsWith("404:", StringComparison.Ordinal));
        StringAssert.StartsWith(result, "404:", "a dead pid is ignored even though its file is still there");
    }

    [TestMethod]
    public async Task Route_Disappears_WhenTheEntryIsRemoved()
    {
        using var temp = new TempDirectory();
        var (gateway, client, writer, _) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        await using var backend = await Backend.StartAsync("one");

        writer.Write(Entry("svc", backend.Url));
        await PollAsync(() => GetAsync(client, "svc.dev.localhost"), r => r!.StartsWith("200:", StringComparison.Ordinal));
        writer.Remove("svc", Environment.ProcessId);
        var result = await PollAsync(() => GetAsync(client, "svc.dev.localhost"), r => r!.StartsWith("404:", StringComparison.Ordinal));
        StringAssert.StartsWith(result, "404:");
    }

    [TestMethod]
    public async Task UnknownHost_Gets404_ListingKnownServices()
    {
        using var temp = new TempDirectory();
        var (gateway, client, writer, settings) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        await using var backend = await Backend.StartAsync("one");
        writer.Write(Entry("known", backend.Url));
        await PollAsync(() => GetAsync(client, "known.dev.localhost"), r => r!.StartsWith("200:", StringComparison.Ordinal));

        var body = await GetAsync(client, "nope.dev.localhost");
        StringAssert.StartsWith(body, "404:");
        StringAssert.Contains(body, "'nope.dev.localhost'");
        StringAssert.Contains(body, settings.StableUrl("known"));
    }

    [TestMethod]
    public async Task Entry_WithNonLoopbackDestination_IsNotRouted()
    {
        using var temp = new TempDirectory();
        var (gateway, client, writer, _) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        writer.Write(Entry("evil", "http://example.com:80"));
        await Task.Delay(800);
        StringAssert.StartsWith(await GetAsync(client, "evil.dev.localhost"), "404:");
    }

    [TestMethod]
    public async Task HealthEndpoint_ReportsServices()
    {
        using var temp = new TempDirectory();
        var (gateway, client, _, _) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        var body = await GetAsync(client, "127.0.0.1", GatewayHost.HealthPath);
        StringAssert.StartsWith(body, "200:");
        StringAssert.Contains(body, "\"status\":\"ok\"");
    }

    [TestMethod]
    public async Task Gateway_ListensOnLoopbackOnly()
    {
        using var temp = new TempDirectory();
        var (gateway, client, _, _) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        Assert.IsTrue(gateway.Addresses.All(a => IPAddress.IsLoopback(IPAddress.Parse(a.Host.Trim('[', ']')))));
    }

    [TestMethod]
    public void SingleInstanceGuard_RejectsASecondGateway()
    {
        using var temp = new TempDirectory();
        var settings = WorkspaceSettings.Resolve(name => name == WorkspaceSettings.DirectoryVariable ? temp.Combine("endpoints") : null, temp.Path);
        using var first = GatewayLock.TryAcquire(settings, 8443);
        Assert.IsNotNull(first);
        Assert.IsNull(GatewayLock.TryAcquire(settings, 8443));
        Assert.AreEqual(Environment.ProcessId, GatewayLock.ReadRunning(settings)!.Pid);
        first.Dispose();
        Assert.IsNull(GatewayLock.ReadRunning(settings));
        using var again = GatewayLock.TryAcquire(settings, 8443);
        Assert.IsNotNull(again);
    }

    [TestMethod]
    public async Task Stats_CountPerService_AndAreServedOnlyOnTheLoopbackAddress()
    {
        using var temp = new TempDirectory();
        var (gateway, client, writer, _) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        await using var backend = await Backend.StartAsync("one");
        writer.Write(Entry("svc", backend.Url));
        await PollAsync(() => GetAsync(client, "svc.dev.localhost"), r => r!.StartsWith("200:", StringComparison.Ordinal));
        await GetAsync(client, "svc.dev.localhost");
        await GetAsync(client, "svc.dev.localhost", "/missing");

        var stats = await GetAsync(client, client.BaseAddress!.Authority, GatewayHost.StatsPath);
        StringAssert.StartsWith(stats, "200:");
        using var json = System.Text.Json.JsonDocument.Parse(stats![4..]);
        Assert.AreEqual(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
        var svc = json.RootElement.GetProperty("services").GetProperty("svc");
        Assert.IsGreaterThanOrEqualTo(3, svc.GetProperty("requests").GetInt32());
        Assert.AreEqual(0, svc.GetProperty("errors").GetInt32());

        Assert.StartsWith("404:", (await GetAsync(client, "svc.dev.localhost", GatewayHost.StatsPath))!, "not served on a proxied service name");
        Assert.StartsWith("404:", (await GetAsync(client, "localhost", GatewayHost.StatsPath))!, "not served on a name that merely resolves to loopback");
        Assert.StartsWith("404:", (await GetAsync(client, "evil.example", GatewayHost.StatsPath))!, "not served on a rebound host name");
    }

    [TestMethod]
    public async Task Stats_CountServerErrors_WhenTheBackendRefusesConnections()
    {
        using var temp = new TempDirectory();
        var (gateway, client, writer, _) = await StartGatewayAsync(temp);
        await using var _g = gateway;
        using var _c = client;
        writer.Write(Entry("broken", "http://127.0.0.1:1"));
        var first = await PollAsync(() => GetAsync(client, "broken.dev.localhost"), r => r!.StartsWith("5", StringComparison.Ordinal));
        StringAssert.StartsWith(first, "502:");
        await GetAsync(client, "broken.dev.localhost");

        var stats = await GetAsync(client, client.BaseAddress!.Authority, GatewayHost.StatsPath);
        using var json = System.Text.Json.JsonDocument.Parse(stats![4..]);
        var broken = json.RootElement.GetProperty("services").GetProperty("broken");
        Assert.IsGreaterThanOrEqualTo(2, broken.GetProperty("errors").GetInt32());
        Assert.AreEqual(1.0, broken.GetProperty("errorRate").GetDouble(), 0.001);
    }
}
