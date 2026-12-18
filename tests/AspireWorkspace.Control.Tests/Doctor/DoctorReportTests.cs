using System.Text.Json;

namespace AspireWorkspace.Control.Doctor;

[TestClass]
public sealed class DoctorReportTests
{
    /// <summary>The pinned JSON contract of <c>doctor --json</c>. Changing this text is a contract change: bump the schema version unless the change is purely additive.</summary>
    private const string Golden = """
        {
          "schemaVersion": 1,
          "ok": false,
          "checks": [
            {
              "id": "settings",
              "name": "Settings",
              "status": "ok",
              "detail": "d1",
              "fix": null
            },
            {
              "id": "certificates",
              "name": "Certificates",
              "status": "failed",
              "detail": "d2",
              "fix": "init"
            },
            {
              "id": "gateway",
              "name": "Gateway",
              "status": "warning",
              "detail": "d3",
              "fix": "start"
            }
          ]
        }
        """;

    [TestMethod]
    public void ToJson_MatchesTheGoldenContract()
    {
        var report = DoctorReport.Create(
        [
            new DoctorCheck("settings", "Settings", DoctorStatus.Ok, "d1"),
            new DoctorCheck("certificates", "Certificates", DoctorStatus.Failed, "d2", "init"),
            new DoctorCheck("gateway", "Gateway", DoctorStatus.Warning, "d3", "start"),
        ]);

        Assert.AreEqual(Golden.ReplaceLineEndings("\n"), report.ToJson().ReplaceLineEndings("\n"));
    }

    [TestMethod]
    public void Ok_IsTrueOnlyWithoutFailedChecks()
    {
        Assert.IsTrue(DoctorReport.Create([new DoctorCheck("a", "A", DoctorStatus.Warning, "w")]).Ok);
        Assert.IsTrue(DoctorReport.Create([]).Ok);
        Assert.IsFalse(DoctorReport.Create([new DoctorCheck("a", "A", DoctorStatus.Failed, "f")]).Ok);
    }

    [TestMethod]
    public async Task Runner_ProducesUniqueStableIds_AndOnlyKnownFixes()
    {
        using var temp = new TempDirectory();
        var settings = WorkspaceSettings.Resolve(name => name == WorkspaceSettings.DirectoryVariable ? temp.Combine("endpoints") : null, temp.Path);

        var checks = await new DoctorRunner(settings, DateTimeOffset.UtcNow).RunAsync(CancellationToken.None);

        CollectionAssert.AllItemsAreUnique(checks.Select(c => c.Id).ToList());
        Assert.IsTrue(checks.All(c => !string.IsNullOrWhiteSpace(c.Id) && c.Id == c.Id.ToLowerInvariant()));
        CollectionAssert.IsSubsetOf(checks.Where(c => c.Fix is not null).Select(c => c.Fix!).Distinct().ToList(), new[] { "init", "trust", "start" });

        var certificates = checks.Single(c => c.Id == "certificates");
        Assert.AreEqual(DoctorStatus.Failed, certificates.Status);
        Assert.AreEqual("init", certificates.Fix);

        // The report round-trips as JSON with the documented property names.
        using var document = JsonDocument.Parse(DoctorReport.Create(checks).ToJson());
        Assert.AreEqual(DoctorReport.CurrentSchemaVersion, document.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.IsFalse(document.RootElement.GetProperty("ok").GetBoolean());
    }
}
