namespace AspireWorkspace;

[TestClass]
public sealed class WorkspaceSettingsTests
{
    private static Func<string, string?> Env(params (string Key, string Value)[] values) =>
        key => values.Where(v => v.Key == key).Select(v => v.Value).FirstOrDefault();

    [TestMethod]
    public void Defaults_AreApplied()
    {
        using var temp = new TempDirectory();
        var s = WorkspaceSettings.Resolve(Env(), temp.Path);
        Assert.AreEqual("dev.localhost", s.Domain);
        Assert.AreEqual(443, s.GatewayPort);
        Assert.AreEqual(Path.Combine(temp.Path, "endpoints"), s.DirectoryPath);
        Assert.AreEqual(temp.Path, s.RootPath);
        Assert.AreEqual(Path.Combine(temp.Path, "certs"), s.CertificatesPath);
    }

    [TestMethod]
    public void EnvironmentVariables_OverrideDefaults()
    {
        using var temp = new TempDirectory();
        var dir = temp.Combine("custom", "endpoints");
        var s = WorkspaceSettings.Resolve(Env((WorkspaceSettings.DomainVariable, "Corp.Localhost"), (WorkspaceSettings.PortVariable, "8443"), (WorkspaceSettings.DirectoryVariable, dir)), "unused");
        Assert.AreEqual("corp.localhost", s.Domain);
        Assert.AreEqual(8443, s.GatewayPort);
        Assert.AreEqual(dir, s.DirectoryPath);
        Assert.AreEqual(temp.Combine("custom", "certs"), s.CertificatesPath);
    }

    [TestMethod]
    public void SettingsFile_IsUsedBelowEnvironmentVariables()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Path);
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), """{ "domain": "file.localhost", "port": 9443 }""");

        var fromFile = WorkspaceSettings.Resolve(Env(), temp.Path);
        Assert.AreEqual("file.localhost", fromFile.Domain);
        Assert.AreEqual(9443, fromFile.GatewayPort);

        var envWins = WorkspaceSettings.Resolve(Env((WorkspaceSettings.PortVariable, "7443")), temp.Path);
        Assert.AreEqual("file.localhost", envWins.Domain);
        Assert.AreEqual(7443, envWins.GatewayPort);
    }

    [TestMethod]
    public void InvalidValues_FallBackToNextSource()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Path);
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ not json");
        var s = WorkspaceSettings.Resolve(Env((WorkspaceSettings.PortVariable, "99999")), temp.Path);
        Assert.AreEqual(443, s.GatewayPort);
        Assert.AreEqual("dev.localhost", s.Domain);
    }

    [TestMethod]
    public void StableUrl_UsesDomainAndPort()
    {
        using var temp = new TempDirectory();
        var s = WorkspaceSettings.Resolve(Env((WorkspaceSettings.PortVariable, "8443")), temp.Path);
        Assert.AreEqual("https://identity.dev.localhost:8443", s.StableUrl("identity"));
    }
}
