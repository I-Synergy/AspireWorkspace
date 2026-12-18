namespace AspireWorkspace.Control;

/// <summary>
/// Guards the "never change a trust store silently" rule for the building block shared with the VS Code extension:
/// the library must contain no trust-store code and no reference path to it.
/// </summary>
[TestClass]
public sealed class TrustBoundaryTests
{
    private static readonly string[] Forbidden =
    [
        "ICaTrustStore", "WindowsCurrentUserCaTrustStore", "UnsupportedCaTrustStore", "TrustFlow",
        "X509Store", "StoreLocation", "OpenFlags", "certutil", "update-ca-certificates", "security add-trusted-cert",
    ];

    [TestMethod]
    [DataRow("AspireWorkspace.Control")]
    [DataRow("AspireWorkspace.VSCode.Core")]
    public void SharedAndSidecarSources_ContainNoTrustStoreApi(string project)
    {
        var root = FindRepositoryRoot();
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", project), "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var text = File.ReadAllText(file);
            offenders.AddRange(Forbidden.Where(text.Contains).Select(word => $"{Path.GetFileName(file)}: {word}"));
        }

        Assert.IsEmpty(offenders, string.Join(Environment.NewLine, offenders));
    }

    [TestMethod]
    public void SidecarProject_ReferencesOnlyCoreAndControl_AndIsNotPackable()
    {
        var project = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "AspireWorkspace.VSCode.Core", "AspireWorkspace.VSCode.Core.csproj"));
        StringAssert.Contains(project, "<IsPackable>false</IsPackable>");
        Assert.DoesNotContain("AspireWorkspace.Tool.csproj", project, "the sidecar must not reference the tool (and with it the trust store)");
        Assert.DoesNotContain("Microsoft.AspNetCore.App", project);
    }

    [TestMethod]
    public void ControlProject_ReferencesOnlyCore_AndIsNotPackable()
    {
        var project = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "AspireWorkspace.Control", "AspireWorkspace.Control.csproj"));
        StringAssert.Contains(project, "<IsPackable>false</IsPackable>");
        StringAssert.Contains(project, "AspireWorkspace.Core.csproj");
        Assert.DoesNotContain("AspireWorkspace.Tool.csproj", project);
        Assert.DoesNotContain("Microsoft.AspNetCore.App", project);
        Assert.DoesNotContain("Yarp", project);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AspireWorkspace.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("AspireWorkspace.slnx not found above " + AppContext.BaseDirectory);
    }
}
