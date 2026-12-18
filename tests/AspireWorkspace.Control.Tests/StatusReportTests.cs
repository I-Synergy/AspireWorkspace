using System.Text.Json;
using AspireWorkspace.Control.Gateway;

namespace AspireWorkspace.Control;

[TestClass]
public sealed class StatusReportTests
{
    /// <summary>The pinned JSON contract of <c>status --json</c>. Changing this text is a contract change: bump the schema version unless the change is purely additive.</summary>
    private const string Golden = """
        {
          "schemaVersion": 1,
          "domain": "dev.localhost",
          "port": 443,
          "crlPort": 18443,
          "directory": "C:\\data\\endpoints",
          "gateway": {
            "running": true,
            "pid": 4711,
            "port": 443,
            "startUtc": "2026-12-18T10:00:00Z"
          },
          "ca": {
            "exists": true,
            "notAfter": "2031-12-18T10:00:00+00:00",
            "trusted": false
          }
        }
        """;

    [TestMethod]
    public void ToJson_MatchesTheGoldenContract()
    {
        var report = new StatusReport(
            StatusReport.CurrentSchemaVersion,
            "dev.localhost",
            443,
            18443,
            @"C:\data\endpoints",
            new StatusGateway(true, 4711, 443, new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc)),
            new StatusCa(true, new DateTimeOffset(2031, 12, 18, 10, 0, 0, TimeSpan.Zero), false));

        Assert.AreEqual(Golden.ReplaceLineEndings("\n"), report.ToJson().ReplaceLineEndings("\n"));
    }

    [TestMethod]
    public void Create_OnAnEmptyWorkspace_ReportsNoGatewayAndNoCa_WithoutWriting()
    {
        using var temp = new TempDirectory();
        var settings = WorkspaceSettings.Resolve(name => name == WorkspaceSettings.DirectoryVariable ? temp.Combine("endpoints") : null, temp.Path);

        var report = StatusReport.Create(settings);

        Assert.IsFalse(report.Gateway.Running);
        Assert.IsNull(report.Gateway.Pid);
        Assert.IsFalse(report.Ca.Exists);
        Assert.IsNull(report.Ca.Trusted);
        Assert.AreEqual(settings.Domain, report.Domain);
        Assert.IsFalse(Directory.Exists(settings.CertificatesPath), "status is read-only");
        using var document = JsonDocument.Parse(report.ToJson());
        Assert.AreEqual(StatusReport.CurrentSchemaVersion, document.RootElement.GetProperty("schemaVersion").GetInt32());
    }

    [TestMethod]
    public void Create_WithARunningGateway_ReportsItsPidAndPort()
    {
        using var temp = new TempDirectory();
        var settings = WorkspaceSettings.Resolve(name => name == WorkspaceSettings.DirectoryVariable ? temp.Combine("endpoints") : null, temp.Path);
        using var guard = GatewayLock.TryAcquire(settings, 8443);
        Assert.IsNotNull(guard);

        var report = StatusReport.Create(settings);

        Assert.IsTrue(report.Gateway.Running);
        Assert.AreEqual(Environment.ProcessId, report.Gateway.Pid);
        Assert.AreEqual(8443, report.Gateway.Port);
    }
}
