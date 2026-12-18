namespace AspireWorkspace.Control.Workspace;

[TestClass]
public sealed class WorkspaceFileTests
{
    private const string AppHostProject = "<Project Sdk=\"Aspire.AppHost.Sdk/13.0.0\"></Project>";

    private static string MakeProject(TempDirectory temp, string folder, string name)
    {
        Directory.CreateDirectory(temp.Combine(folder));
        var path = temp.Combine(folder, name + ".csproj");
        File.WriteAllText(path, AppHostProject);
        return path;
    }

    [TestMethod]
    public void Add_CreatesTheFile_WithARelativePath_AndADerivedName()
    {
        using var temp = new TempDirectory();
        MakeProject(temp, "repo/src/Consumer.AppHost", "Consumer.AppHost");

        var file = WorkspaceFileEditor.Add(temp.Combine("repo", WorkspaceFile.DefaultFileName), temp.Combine("repo", "src", "Consumer.AppHost"));

        Assert.AreEqual("consumer", file.AppHosts[0].Name);
        Assert.AreEqual("src/Consumer.AppHost/Consumer.AppHost.csproj", file.AppHosts[0].Path);
        Assert.IsFalse(file.AppHosts[0].Shared);
        Assert.AreEqual("consumer", WorkspaceFileStore.Read(file.FilePath).AppHosts[0].Name);
    }

    [TestMethod]
    public void Add_AnAppHostOutsideTheRepo_IsMarkedShared()
    {
        using var temp = new TempDirectory();
        MakeProject(temp, "identity/Identity.AppHost", "Identity.AppHost");
        Directory.CreateDirectory(temp.Combine("repo"));

        var file = WorkspaceFileEditor.Add(temp.Combine("repo", WorkspaceFile.DefaultFileName), temp.Combine("identity"));

        Assert.IsTrue(file.AppHosts[0].Shared);
        Assert.StartsWith("../identity/", file.AppHosts[0].Path);
    }

    [TestMethod]
    public void Add_RejectsDuplicates_BadNames_AndFoldersWithoutAnAppHost()
    {
        using var temp = new TempDirectory();
        MakeProject(temp, "a/A.AppHost", "A.AppHost");
        Directory.CreateDirectory(temp.Combine("empty"));
        var target = temp.Combine(WorkspaceFile.DefaultFileName);
        WorkspaceFileEditor.Add(target, temp.Combine("a"));

        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileEditor.Add(target, temp.Combine("a")));
        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileEditor.Add(target, temp.Combine("a"), "Bad Name"));
        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileEditor.Add(target, temp.Combine("empty")));
    }

    [TestMethod]
    public void Read_IsStrict()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Path);
        string Write(string json)
        {
            var path = temp.Combine(Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, json);
            return path;
        }

        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileStore.Read(Write("{\"version\":2,\"appHosts\":[]}")));
        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileStore.Read(Write("{\"appHosts\":[]}")));
        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileStore.Read(Write("not json")));
        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileStore.Read(Write("{\"version\":1,\"appHosts\":[{\"name\":\"a\",\"path\":\"C:/abs\"}]}")));
        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileStore.Read(Write("{\"version\":1,\"appHosts\":[{\"name\":\"a\",\"path\":\"x\"},{\"name\":\"a\",\"path\":\"y\"}]}")));
        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileStore.Read(Write("{\"version\":1,\"appHosts\":[{\"name\":\"A_B\",\"path\":\"x\"}]}")));
    }

    [TestMethod]
    public void Find_WalksUp_AndRemove_RemovesByName()
    {
        using var temp = new TempDirectory();
        MakeProject(temp, "repo/a/A.AppHost", "A.AppHost");
        MakeProject(temp, "repo/b/B.AppHost", "B.AppHost");
        var path = temp.Combine("repo", WorkspaceFile.DefaultFileName);
        WorkspaceFileEditor.Add(path, temp.Combine("repo", "a"));
        WorkspaceFileEditor.Add(path, temp.Combine("repo", "b"));
        Directory.CreateDirectory(temp.Combine("repo", "deep", "er"));

        Assert.AreEqual(path, WorkspaceFileStore.Find(temp.Combine("repo", "deep", "er")));
        var left = WorkspaceFileEditor.Remove(path, "a");
        CollectionAssert.AreEqual(new[] { "b" }, left.AppHosts.Select(a => a.Name).ToArray());
        Assert.ThrowsExactly<WorkspaceFileException>(() => WorkspaceFileEditor.Remove(path, "a"));
    }

    [TestMethod]
    public void Finder_SuggestsDnsSafeNames()
    {
        Assert.AreEqual("my-app", AppHostProjectFinder.SuggestName("X/My_App.AppHost.csproj"));
    }
}
