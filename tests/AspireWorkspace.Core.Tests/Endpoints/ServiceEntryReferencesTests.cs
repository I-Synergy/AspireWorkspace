namespace AspireWorkspace.Endpoints;

[TestClass]
public sealed class ServiceEntryReferencesTests
{
    private static ServiceEntry Entry(IReadOnlyList<string> references) =>
        new("consumer", Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), DateTime.UtcNow, [new EndpointInfo("https", "https://127.0.0.1:1")])
        {
            References = references,
        };

    private static void WriteRaw(string directory, string json)
    {
        var folder = Path.Combine(directory, "consumer");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, $"{Environment.ProcessId}.json"), json);
    }

    [TestMethod]
    public void References_RoundTripThroughTheDirectory()
    {
        using var temp = new TempDirectory();
        new EndpointDirectoryWriter(temp.Path).Write(Entry(["identity", "billing"]));

        var entry = new EndpointDirectoryReader(temp.Path).ReadAll().Single();
        CollectionAssert.AreEqual(new[] { "identity", "billing" }, entry.References.ToArray());
    }

    [TestMethod]
    public void EntryWithoutReferences_WrittenByAnOlderVersion_ReadsAsEmpty()
    {
        using var temp = new TempDirectory();
        var start = ProcessLiveness.CurrentProcessStartUtc().ToString("O");
        WriteRaw(temp.Path, $$"""{"name":"consumer","appHostPid":{{Environment.ProcessId}},"appHostStart":"{{start}}","updatedUtc":"{{start}}","endpoints":[{"scheme":"https","url":"https://127.0.0.1:1"}]}""");

        var entry = new EndpointDirectoryReader(temp.Path).ReadAll().Single();
        Assert.IsEmpty(entry.References);
    }

    [TestMethod]
    public void NullReferences_InTheFile_ReadAsEmpty()
    {
        using var temp = new TempDirectory();
        var start = ProcessLiveness.CurrentProcessStartUtc().ToString("O");
        WriteRaw(temp.Path, $$"""{"name":"consumer","appHostPid":{{Environment.ProcessId}},"appHostStart":"{{start}}","updatedUtc":"{{start}}","endpoints":[{"scheme":"https","url":"https://127.0.0.1:1"}],"references":null}""");

        Assert.IsEmpty(new EndpointDirectoryReader(temp.Path).ReadAll().Single().References);
    }

    [TestMethod]
    public void NormalizeReferences_DropsInvalidAndDuplicateNames()
    {
        var result = ServiceEntry.NormalizeReferences(["identity", "Bad Name", null, "identity", "", "../x", "billing"]);
        CollectionAssert.AreEqual(new[] { "identity", "billing" }, result.ToArray());
    }

    [TestMethod]
    public void NormalizeReferences_CapsTheList()
    {
        var many = Enumerable.Range(0, 100).Select(i => $"svc-{i}");
        Assert.HasCount(ServiceEntry.MaxReferences, ServiceEntry.NormalizeReferences(many));
    }

    [TestMethod]
    public void Reader_CleansHostileReferencesInTheFile()
    {
        using var temp = new TempDirectory();
        var start = ProcessLiveness.CurrentProcessStartUtc().ToString("O");
        WriteRaw(temp.Path, $$"""{"name":"consumer","appHostPid":{{Environment.ProcessId}},"appHostStart":"{{start}}","updatedUtc":"{{start}}","endpoints":[{"scheme":"https","url":"https://127.0.0.1:1"}],"references":["identity","<script>","identity",null]}""");

        CollectionAssert.AreEqual(new[] { "identity" }, new EndpointDirectoryReader(temp.Path).ReadAll().Single().References.ToArray());
    }
}
