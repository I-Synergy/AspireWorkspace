using System.Diagnostics;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Endpoints;

[TestClass]
public sealed class EndpointDirectoryTests
{
    private static ServiceEntry Entry(string name, int pid, DateTime updated, string url = "https://127.0.0.1:5001") =>
        new(name, pid, ProcessLiveness.CurrentProcessStartUtc(), updated, [new EndpointInfo("https", url)]);

    [TestMethod]
    public void Write_CreatesPerPidFile_AndLeavesNoTempFiles()
    {
        using var temp = new TempDirectory();
        var writer = new EndpointDirectoryWriter(temp.Path);
        writer.Write(Entry("identity", Environment.ProcessId, DateTime.UtcNow));

        var files = Directory.GetFiles(temp.Path, "*", SearchOption.AllDirectories).Select(Path.GetFileName).ToArray();
        CollectionAssert.AreEqual(new[] { $"{Environment.ProcessId}.json" }, files);
        Assert.AreEqual(Path.Combine(temp.Path, "identity", $"{Environment.ProcessId}.json"), writer.EntryPath("identity", Environment.ProcessId));
    }

    [TestMethod]
    public void Write_Overwrites_AndReaderSeesLatestContent()
    {
        using var temp = new TempDirectory();
        var writer = new EndpointDirectoryWriter(temp.Path);
        var reader = new EndpointDirectoryReader(temp.Path);
        writer.Write(Entry("identity", Environment.ProcessId, DateTime.UtcNow, "https://127.0.0.1:1111"));
        writer.Write(Entry("identity", Environment.ProcessId, DateTime.UtcNow, "https://127.0.0.1:2222"));

        var all = reader.ReadAll();
        Assert.HasCount(1, all);
        Assert.AreEqual("https://127.0.0.1:2222", all[0].PreferredEndpoint!.Url);
    }

    [TestMethod]
    public void ReadLive_IgnoresDeadPids()
    {
        using var temp = new TempDirectory();
        var writer = new EndpointDirectoryWriter(temp.Path);
        var reader = new EndpointDirectoryReader(temp.Path);
        writer.Write(Entry("alive", Environment.ProcessId, DateTime.UtcNow));
        writer.Write(Entry("dead", 0x3FFFFFF0, DateTime.UtcNow));

        Assert.HasCount(2, reader.ReadAll());
        var live = reader.ReadLive();
        Assert.HasCount(1, live);
        Assert.AreEqual("alive", live[0].Name);
    }

    [TestMethod]
    public void ReadLive_IgnoresReusedPid_WhenStartTimeDiffers()
    {
        using var temp = new TempDirectory();
        var writer = new EndpointDirectoryWriter(temp.Path);
        writer.Write(new ServiceEntry("stale", Environment.ProcessId, DateTime.UtcNow.AddDays(-30), DateTime.UtcNow, [new EndpointInfo("https", "https://127.0.0.1:1")]));
        Assert.IsEmpty(new EndpointDirectoryReader(temp.Path).ReadLive());
    }

    [TestMethod]
    public void ReadLive_IgnoresEntryOfExitedProcess()
    {
        using var temp = new TempDirectory();
        using var child = StartShortLivedProcess();
        var pid = child.Id;
        var start = child.StartTime.ToUniversalTime();
        var writer = new EndpointDirectoryWriter(temp.Path);
        writer.Write(new ServiceEntry("child", pid, start, DateTime.UtcNow, [new EndpointInfo("https", "https://127.0.0.1:1")]));
        var reader = new EndpointDirectoryReader(temp.Path);
        Assert.HasCount(1, reader.ReadLive());

        child.Kill();
        child.WaitForExit();
        Assert.IsEmpty(reader.ReadLive());
    }

    [TestMethod]
    public void ReadLiveByName_NewestFirst_OlderLiveEntriesAreFallbacks()
    {
        using var temp = new TempDirectory();
        using var child = StartShortLivedProcess();
        var writer = new EndpointDirectoryWriter(temp.Path);
        var now = DateTime.UtcNow;
        writer.Write(new ServiceEntry("identity", child.Id, child.StartTime.ToUniversalTime(), now.AddMinutes(-5), [new EndpointInfo("https", "https://127.0.0.1:1")]));
        writer.Write(Entry("identity", Environment.ProcessId, now, "https://127.0.0.1:2"));

        try
        {
            var byName = new EndpointDirectoryReader(temp.Path).ReadLiveByName();
            Assert.HasCount(1, byName);
            var list = byName["identity"];
            Assert.HasCount(2, list);
            Assert.AreEqual(Environment.ProcessId, list[0].AppHostPid);
            Assert.AreEqual(child.Id, list[1].AppHostPid);
        }
        finally
        {
            child.Kill();
        }
    }

    [TestMethod]
    public void MalformedAndMismatchedFiles_AreSkipped()
    {
        using var temp = new TempDirectory();
        var folder = Path.Combine(temp.Path, "svc");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "1.json"), "{ nope");
        File.WriteAllText(Path.Combine(folder, "2.json"), """{"name":"other","appHostPid":2,"endpoints":[]}""");
        Directory.CreateDirectory(Path.Combine(temp.Path, "Not Valid"));
        Assert.IsEmpty(new EndpointDirectoryReader(temp.Path).ReadAll());
    }

    [TestMethod]
    public void Remove_DeletesEntryAndEmptyFolder_ButKeepsOtherPids()
    {
        using var temp = new TempDirectory();
        var writer = new EndpointDirectoryWriter(temp.Path);
        writer.Write(Entry("api", 111, DateTime.UtcNow));
        writer.Write(Entry("api", 222, DateTime.UtcNow));
        writer.Remove("api", 111);
        Assert.IsTrue(Directory.Exists(Path.Combine(temp.Path, "api")));
        writer.Remove("api", 222);
        Assert.IsFalse(Directory.Exists(Path.Combine(temp.Path, "api")));
        writer.Remove("api", 222); // idempotent
    }

    [TestMethod]
    public void Writer_RejectsInvalidNames()
    {
        using var temp = new TempDirectory();
        var writer = new EndpointDirectoryWriter(temp.Path);
        Assert.Throws<ArgumentException>(() => writer.Write(Entry("..", 1, DateTime.UtcNow)));
    }

    [TestMethod]
    public async Task WaitForAsync_ReturnsWhenEntryAppears_AndTimesOutOtherwise()
    {
        using var temp = new TempDirectory();
        var reader = new EndpointDirectoryReader(temp.Path);
        var writer = new EndpointDirectoryWriter(temp.Path);

        var wait = reader.WaitForAsync("late", TimeSpan.FromSeconds(10));
        await Task.Delay(300);
        writer.Write(Entry("late", Environment.ProcessId, DateTime.UtcNow));
        Assert.AreEqual("late", (await wait).Name);

        await Assert.ThrowsAsync<TimeoutException>(() => reader.WaitForAsync("never", TimeSpan.FromMilliseconds(400)));
    }

    private static Process StartShortLivedProcess()
    {
        var info = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe", "/c ping -n 60 127.0.0.1 >nul") { CreateNoWindow = true }
            : new ProcessStartInfo("sleep", "60");
        return Process.Start(info)!;
    }
}
