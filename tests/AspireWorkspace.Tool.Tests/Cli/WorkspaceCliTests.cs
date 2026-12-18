using System.CommandLine;
using System.Text.Json;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Tool.Cli;

[TestClass]
public sealed class WorkspaceCliTests
{
    private sealed class Harness : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Harness(string input = "", bool trustSupported = true)
        {
            Settings = WorkspaceSettings.Resolve(name => name == WorkspaceSettings.DirectoryVariable ? _temp.Combine("endpoints") : null, _temp.Path);
            Trust = new FakeTrustStore(trustSupported);
            Out = new StringWriter();
            Error = new StringWriter();
            Context = new WorkspaceCliContext(() => Settings, Out, Error, new StringReader(input), Trust, () => DateTimeOffset.UtcNow);
        }

        public WorkspaceSettings Settings { get; }

        public FakeTrustStore Trust { get; }

        public StringWriter Out { get; }

        public StringWriter Error { get; }

        public WorkspaceCliContext Context { get; }

        public Task<int> RunAsync(params string[] args) => WorkspaceCli.RunAsync(args, Context);

        public void Dispose() => _temp.Dispose();
    }

    [TestMethod]
    public void RootCommand_HasTheDocumentedSubcommands()
    {
        using var h = new Harness();
        var names = WorkspaceCli.Create(h.Context).Subcommands.Select(c => c.Name).Order().ToArray();
        CollectionAssert.AreEqual(new[] { "add", "doctor", "down", "init", "list", "remove", "start", "status", "stop", "trust", "untrust", "up" }, names);
    }

    [TestMethod]
    public void Parsing_AcceptsKnownOptions_AndRejectsUnknownOnes()
    {
        using var h = new Harness();
        var root = WorkspaceCli.Create(h.Context);
        Assert.IsEmpty(root.Parse(["init", "--trust", "--yes"]).Errors);
        Assert.IsEmpty(root.Parse(["list", "--json"]).Errors);
        Assert.IsEmpty(root.Parse(["doctor", "--json"]).Errors);
        Assert.IsEmpty(root.Parse(["status", "--json"]).Errors);
        Assert.IsNotEmpty(root.Parse(["list", "--nope"]).Errors);
        Assert.IsNotEmpty(root.Parse(["bogus"]).Errors);
    }

    [TestMethod]
    public async Task Init_CreatesCertificates_AndPrintsCaPathAndSpki_WithoutTrusting()
    {
        using var h = new Harness();
        Assert.AreEqual(0, await h.RunAsync("init"));
        var output = h.Out.ToString();
        StringAssert.Contains(output, Path.Combine(h.Settings.CertificatesPath, "ca.pem"));
        StringAssert.Contains(output, "sha256/");
        Assert.IsTrue(File.Exists(Path.Combine(h.Settings.CertificatesPath, "ca.pem")));
        Assert.IsEmpty(h.Trust.Thumbprints, "init must not touch any trust store unless --trust is given");
    }

    [TestMethod]
    public async Task Init_IsIdempotent()
    {
        using var h = new Harness();
        await h.RunAsync("init");
        var before = File.ReadAllText(Path.Combine(h.Settings.CertificatesPath, "ca.pem"));
        Assert.AreEqual(0, await h.RunAsync("init"));
        Assert.AreEqual(before, File.ReadAllText(Path.Combine(h.Settings.CertificatesPath, "ca.pem")));
        StringAssert.Contains(h.Out.ToString(), "already in place");
    }

    [TestMethod]
    public async Task InitTrust_AnnouncesTheChange_AndOnlyActsAfterConfirmation()
    {
        using var declined = new Harness(input: "n\n");
        Assert.AreEqual(2, await declined.RunAsync("init", "--trust"));
        StringAssert.Contains(declined.Out.ToString(), "will add the workspace CA");
        Assert.IsEmpty(declined.Trust.Thumbprints);

        using var accepted = new Harness(input: "y\n");
        Assert.AreEqual(0, await accepted.RunAsync("init", "--trust"));
        Assert.HasCount(1, accepted.Trust.Thumbprints);
    }

    [TestMethod]
    public async Task Trust_WithYes_AddsWithoutPrompt_AndUntrustRemoves()
    {
        using var h = new Harness();
        await h.RunAsync("init");
        Assert.AreEqual(0, await h.RunAsync("trust", "--yes"));
        Assert.HasCount(1, h.Trust.Thumbprints);
        Assert.AreEqual(0, await h.RunAsync("untrust", "--yes"));
        Assert.IsEmpty(h.Trust.Thumbprints);
    }

    [TestMethod]
    public async Task Trust_WithoutCa_FailsWithHint()
    {
        using var h = new Harness();
        Assert.AreEqual(1, await h.RunAsync("trust", "--yes"));
        StringAssert.Contains(h.Error.ToString(), "init");
    }

    [TestMethod]
    public async Task Trust_OnUnsupportedPlatform_PrintsInstructions()
    {
        using var h = new Harness(trustSupported: false);
        await h.RunAsync("init");
        Assert.AreEqual(0, await h.RunAsync("trust"));
        StringAssert.Contains(h.Out.ToString(), "manual:");
    }

    [TestMethod]
    public async Task List_PrintsTableAndJson()
    {
        using var h = new Harness();
        new EndpointDirectoryWriter(h.Settings.DirectoryPath).Write(new ServiceEntry("identity", Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow,
            [new EndpointInfo("http", "http://localhost:5000"), new EndpointInfo("https", "https://localhost:5001")]));

        Assert.AreEqual(0, await h.RunAsync("list"));
        var table = h.Out.ToString();
        StringAssert.Contains(table, "identity");
        StringAssert.Contains(table, "https://localhost:5001");
        StringAssert.Contains(table, h.Settings.StableUrl("identity"));

        using var jsonRun = new Harness();
        new EndpointDirectoryWriter(jsonRun.Settings.DirectoryPath).Write(new ServiceEntry("api", Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://localhost:6001")]));
        Assert.AreEqual(0, await jsonRun.RunAsync("list", "--json"));
        using var doc = JsonDocument.Parse(jsonRun.Out.ToString());
        var row = doc.RootElement[0];
        Assert.AreEqual("api", row.GetProperty("name").GetString());
        Assert.AreEqual("https://localhost:6001", row.GetProperty("https").GetString());
        Assert.AreEqual(Environment.ProcessId, row.GetProperty("appHostPid").GetInt32());
        Assert.IsTrue(row.GetProperty("active").GetBoolean());
    }

    [TestMethod]
    public async Task List_WithNothingPublished_SaysSo()
    {
        using var h = new Harness();
        Assert.AreEqual(0, await h.RunAsync("list"));
        StringAssert.Contains(h.Out.ToString(), "No live services");
    }

    [TestMethod]
    public async Task Doctor_ReportsMissingCertificatesAsFailure()
    {
        using var h = new Harness();
        var code = await h.RunAsync("doctor");
        Assert.AreEqual(1, code);
        StringAssert.Contains(h.Out.ToString(), "[FAIL] Certificates");
    }

    [TestMethod]
    public async Task Doctor_AfterInit_HasNoBlockingProblemsExceptPossiblyNameOrPort()
    {
        using var h = new Harness();
        await h.RunAsync("init");
        h.Out.GetStringBuilder().Clear();
        await h.RunAsync("doctor");
        var output = h.Out.ToString();
        StringAssert.Contains(output, "[ok  ] Certificates");
        StringAssert.Contains(output, "[ok  ] Directory");
        StringAssert.Contains(output, "[warn] Gateway: not running");
    }

    [TestMethod]
    public async Task Doctor_Json_WritesTheReport_AndKeepsTheExitCode()
    {
        using var h = new Harness();
        var code = await h.RunAsync("doctor", "--json");
        Assert.AreEqual(1, code);

        using var document = JsonDocument.Parse(h.Out.ToString());
        var root = document.RootElement;
        Assert.AreEqual(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.IsFalse(root.GetProperty("ok").GetBoolean());
        var certificates = root.GetProperty("checks").EnumerateArray().First(c => c.GetProperty("id").GetString() == "certificates");
        Assert.AreEqual("failed", certificates.GetProperty("status").GetString());
        Assert.AreEqual("init", certificates.GetProperty("fix").GetString());
    }

    [TestMethod]
    public async Task Doctor_Json_AfterInit_IsOkAndOffersStartForTheGateway()
    {
        using var h = new Harness();
        await h.RunAsync("init");
        h.Out.GetStringBuilder().Clear();
        var code = await h.RunAsync("doctor", "--json");

        using var document = JsonDocument.Parse(h.Out.ToString());
        var gateway = document.RootElement.GetProperty("checks").EnumerateArray().First(c => c.GetProperty("id").GetString() == "gateway");
        Assert.AreEqual("warning", gateway.GetProperty("status").GetString());
        Assert.AreEqual("start", gateway.GetProperty("fix").GetString());
        Assert.AreEqual(document.RootElement.GetProperty("ok").GetBoolean() ? 0 : 1, code);
        Assert.IsEmpty(h.Trust.Thumbprints, "doctor must never touch the trust store");
    }

    [TestMethod]
    public async Task Status_Json_ReportsGatewayAndCa_WithoutChangingAnything()
    {
        using var h = new Harness();
        Assert.AreEqual(0, await h.RunAsync("status", "--json"));
        using (var before = JsonDocument.Parse(h.Out.ToString()))
        {
            Assert.AreEqual(1, before.RootElement.GetProperty("schemaVersion").GetInt32());
            Assert.IsFalse(before.RootElement.GetProperty("gateway").GetProperty("running").GetBoolean());
            Assert.IsFalse(before.RootElement.GetProperty("ca").GetProperty("exists").GetBoolean());
        }

        Assert.IsFalse(Directory.Exists(h.Settings.CertificatesPath), "status must not create certificates");

        await h.RunAsync("init");
        h.Out.GetStringBuilder().Clear();
        Assert.AreEqual(0, await h.RunAsync("status", "--json"));
        using var after = JsonDocument.Parse(h.Out.ToString());
        Assert.IsTrue(after.RootElement.GetProperty("ca").GetProperty("exists").GetBoolean());
        Assert.IsEmpty(h.Trust.Thumbprints, "status must never touch the trust store");
    }

    [TestMethod]
    public async Task Status_PrintsReadableSummary()
    {
        using var h = new Harness();
        Assert.AreEqual(0, await h.RunAsync("status"));
        StringAssert.Contains(h.Out.ToString(), "Gateway: not running");
        StringAssert.Contains(h.Out.ToString(), "CA: missing");
    }

    [TestMethod]
    public async Task Stop_WithoutGateway_SaysNothingRuns()
    {
        using var h = new Harness();
        Assert.AreEqual(0, await h.RunAsync("stop"));
        StringAssert.Contains(h.Out.ToString(), "No gateway is running");
    }
}
