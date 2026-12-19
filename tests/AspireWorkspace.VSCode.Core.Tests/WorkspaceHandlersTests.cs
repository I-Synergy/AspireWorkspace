using System.Text.Json;
using AspireWorkspace.Control;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.VSCode;

[TestClass]
public sealed class WorkspaceHandlersTests
{
    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();
        private readonly Dictionary<string, string> _environment = [];

        public Fixture()
        {
            Handlers = new WorkspaceHandlers(Load, () => DateTimeOffset.UtcNow, new SettingsEditor(name => _environment.GetValueOrDefault(name))).Create();
        }

        public IReadOnlyDictionary<string, Protocol.RpcHandler> Handlers { get; }

        public WorkspaceSettings Settings => Load();

        public void SetEnvironment(string name, string value) => _environment[name] = value;

        public async Task<JsonElement> CallAsync(string method, object? parameters = null)
        {
            var element = parameters is null ? default : JsonSerializer.SerializeToElement(parameters);
            var value = await Handlers[method](element, CancellationToken.None);
            return JsonSerializer.SerializeToElement(value, Protocol.ProtocolJson.Options);
        }

        public void Dispose() => _temp.Dispose();

        private WorkspaceSettings Load() => WorkspaceSettings.Resolve(name => name == WorkspaceSettings.DirectoryVariable ? _temp.Combine("endpoints") : _environment.GetValueOrDefault(name), _temp.Path);
    }

    [TestMethod]
    public async Task Status_AndDoctor_AnswerOnAnEmptyWorkspace()
    {
        using var f = new Fixture();

        var status = await f.CallAsync("status");
        Assert.AreEqual(1, status.GetProperty("schemaVersion").GetInt32());
        Assert.IsFalse(status.GetProperty("gateway").GetProperty("running").GetBoolean());

        var doctor = await f.CallAsync("doctor");
        Assert.IsFalse(doctor.GetProperty("ok").GetBoolean());
        Assert.IsTrue(doctor.GetProperty("checks").EnumerateArray().Any(c => c.GetProperty("id").GetString() == "certificates" && c.GetProperty("fix").GetString() == "init"));
        Assert.IsFalse(Directory.Exists(f.Settings.CertificatesPath), "the sidecar must not create certificates");
    }

    [TestMethod]
    public async Task Services_ListsLiveEntries()
    {
        using var f = new Fixture();
        new EndpointDirectoryWriter(f.Settings.DirectoryPath).Write(new ServiceEntry(
            "identity",
            Environment.ProcessId,
            ProcessLiveness.CurrentProcessStartUtc(),
            DateTime.UtcNow,
            [new EndpointInfo("https", "https://localhost:61027"), new EndpointInfo("http", "http://localhost:61026")]));

        var rows = await f.CallAsync("services");

        var row = rows.EnumerateArray().Single();
        Assert.AreEqual("identity", row.GetProperty("name").GetString());
        Assert.AreEqual("https://identity.dev.localhost", row.GetProperty("stableUrl").GetString());
        Assert.AreEqual("https://localhost:61027", row.GetProperty("https").GetString());
        Assert.AreEqual(Environment.ProcessId, row.GetProperty("appHostPid").GetInt32());
    }

    private const string MapGolden = """
        {
          "schemaVersion": 1,
          "gateway": { "running": false, "pid": null, "port": null, "domain": "dev.localhost" },
          "appHosts": [ { "pid": PID, "startUtc": "START", "services": [ "consumer" ] } ],
          "services": [
            {
              "name": "consumer",
              "appHostPid": PID,
              "https": "https://localhost:61027",
              "http": null,
              "stableUrl": "https://consumer.dev.localhost",
              "active": true,
              "references": [ "identity" ],
              "traffic": null
            }
          ],
          "trafficAvailable": false,
          "windowSeconds": null
        }
        """;

    [TestMethod]
    public async Task MapGet_KeepsItsJsonContract()
    {
        using var f = new Fixture();
        var start = ProcessLiveness.CurrentProcessStartUtc();
        new EndpointDirectoryWriter(f.Settings.DirectoryPath).Write(new ServiceEntry(
            "consumer", Environment.ProcessId, start, DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:61027")])
        {
            References = ["identity"],
        });

        var map = await f.CallAsync("map.get");

        var expected = MapGolden
            .Replace("PID", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("START", map.GetProperty("appHosts")[0].GetProperty("startUtc").GetString());
        using var wanted = JsonDocument.Parse(expected);
        Assert.AreEqual(Normalize(wanted.RootElement), Normalize(map));
    }

    [TestMethod]
    public async Task MapGet_IsScopedByAWorkspaceFile()
    {
        using var f = new Fixture();
        var writer = new EndpointDirectoryWriter(f.Settings.DirectoryPath);
        var start = ProcessLiveness.CurrentProcessStartUtc();
        writer.Write(new ServiceEntry("identity", Environment.ProcessId, start, DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:1")]));
        writer.Write(new ServiceEntry("other", Environment.ProcessId, start, DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:2")]));
        var file = Path.Combine(Path.GetTempPath(), $"aw-map-{Guid.NewGuid():N}", "aspire-workspace.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(file)!, "Identity.AppHost"));
        File.WriteAllText(file, """{ "version": 1, "appHosts": [ { "name": "identity", "path": "Identity.AppHost" } ] }""");
        try
        {
            var map = await f.CallAsync("map.get", new { file });
            Assert.AreEqual("identity", map.GetProperty("services").EnumerateArray().Single().GetProperty("name").GetString());
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    private static string Normalize(JsonElement element) => JsonSerializer.Serialize(element);

    [TestMethod]
    public async Task SettingsSet_WritesTheFile_KeepsUnknownKeys_AndReportsTheNewValues()
    {
        using var f = new Fixture();
        Directory.CreateDirectory(Path.GetDirectoryName(f.Settings.SettingsFilePath)!);
        File.WriteAllText(f.Settings.SettingsFilePath, "{ \"crlPort\": 19000, \"custom\": true }");

        var snapshot = await f.CallAsync("settings.set", new { port = 8443, domain = "Dev.Localhost" });

        Assert.AreEqual(8443, snapshot.GetProperty("port").GetInt32());
        Assert.AreEqual("dev.localhost", snapshot.GetProperty("domain").GetString());
        Assert.AreEqual(19000, snapshot.GetProperty("crlPort").GetInt32());
        Assert.AreEqual(8443, snapshot.GetProperty("filePort").GetInt32());
        using var file = JsonDocument.Parse(File.ReadAllText(f.Settings.SettingsFilePath));
        Assert.IsTrue(file.RootElement.GetProperty("custom").GetBoolean(), "unknown keys survive");
        Assert.AreEqual(19000, file.RootElement.GetProperty("crlPort").GetInt32());
        Assert.IsEmpty(Directory.GetFiles(Path.GetDirectoryName(f.Settings.SettingsFilePath)!, ".settings.*.tmp"));
    }

    [TestMethod]
    public async Task SettingsGet_FlagsEnvironmentOverrides()
    {
        using var f = new Fixture();
        f.SetEnvironment(WorkspaceSettings.PortVariable, "9443");

        var snapshot = await f.CallAsync("settings.get");

        Assert.AreEqual(9443, snapshot.GetProperty("port").GetInt32());
        Assert.IsTrue(snapshot.GetProperty("portOverriddenByEnvironment").GetBoolean());
        Assert.IsFalse(snapshot.GetProperty("domainOverriddenByEnvironment").GetBoolean());
    }

    [TestMethod]
    [DataRow("not a domain")]
    [DataRow("a..b")]
    [DataRow("-bad.localhost")]
    public async Task SettingsSet_RejectsInvalidDomains_WithoutWriting(string domain)
    {
        using var f = new Fixture();

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => f.CallAsync("settings.set", new { domain }));
        Assert.IsFalse(File.Exists(f.Settings.SettingsFilePath));
    }

    [TestMethod]
    public async Task SettingsSet_RejectsBadPortsAndEmptyRequests()
    {
        using var f = new Fixture();

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => f.CallAsync("settings.set", new { port = 70000 }));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => f.CallAsync("settings.set", new { port = "443" }));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => f.CallAsync("settings.set", new { }));
    }

    [TestMethod]
    public void ChangeMonitor_ReportsOnlyRealChanges()
    {
        using var f = new Fixture();
        var monitor = new ChangeMonitor(() => f.Settings, TimeSpan.FromSeconds(1));

        Assert.IsFalse(monitor.Check(), "the first snapshot is the baseline");
        Assert.IsFalse(monitor.Check());

        new EndpointDirectoryWriter(f.Settings.DirectoryPath).Write(new ServiceEntry(
            "orders", Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:5001")]));

        Assert.IsTrue(monitor.Check());
        Assert.IsFalse(monitor.Check());
    }

    [TestMethod]
    public async Task WorkspaceFile_AddListRemove_AndScopedServices()
    {
        using var f = new Fixture();
        var root = Path.Combine(Path.GetTempPath(), "aw-vsc-" + Guid.NewGuid().ToString("N"));
        try
        {
            var appHost = Path.Combine(root, "repo", "Consumer.AppHost");
            Directory.CreateDirectory(appHost);
            File.WriteAllText(Path.Combine(appHost, "Consumer.AppHost.csproj"), "<Project Sdk=\"Aspire.AppHost.Sdk/13.0.0\"/>");
            var file = Path.Combine(root, "repo", "aspire-workspace.json");

            var none = await f.CallAsync("workspace.get", new { folder = Path.Combine(root, "repo") });
            Assert.AreEqual(JsonValueKind.Null, none.GetProperty("filePath").ValueKind);

            var candidates = await f.CallAsync("workspace.candidates", new { folder = Path.Combine(root, "repo") });
            Assert.AreEqual("consumer", candidates[0].GetProperty("suggestedName").GetString());

            await f.CallAsync("workspace.add", new { file, project = candidates[0].GetProperty("project").GetString() });
            new EndpointDirectoryWriter(f.Settings.DirectoryPath).Write(new ServiceEntry("consumer", Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:1")]));
            new EndpointDirectoryWriter(f.Settings.DirectoryPath).Write(new ServiceEntry("unrelated", Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:2")]));

            var got = await f.CallAsync("workspace.get", new { folder = Path.Combine(root, "repo") });
            Assert.IsTrue(got.GetProperty("appHosts")[0].GetProperty("running").GetBoolean());

            var scoped = await f.CallAsync("services", new { file });
            Assert.AreEqual(1, scoped.GetArrayLength());
            Assert.AreEqual(2, (await f.CallAsync("services")).GetArrayLength());

            await Assert.ThrowsExactlyAsync<Protocol.RpcException>(() => f.CallAsync("workspace.add", new { file, project = appHost }));
            await f.CallAsync("workspace.remove", new { file, name = "consumer" });
            Assert.AreEqual(0, (await f.CallAsync("workspace.get", new { folder = Path.Combine(root, "repo") })).GetProperty("appHosts").GetArrayLength());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
