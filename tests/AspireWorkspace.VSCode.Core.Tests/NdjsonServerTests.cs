using System.Text.Json;
using AspireWorkspace.VSCode.Protocol;

namespace AspireWorkspace.VSCode;

[TestClass]
public sealed class NdjsonServerTests
{
    private static async Task<List<JsonElement>> RunAsync(string input, Dictionary<string, RpcHandler>? handlers = null)
    {
        var output = new StringWriter { NewLine = "\n" };
        var server = new NdjsonServer(new StringReader(input), output, handlers ?? []);
        Assert.AreEqual(0, await server.RunAsync(CancellationToken.None));
        return [.. output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement.Clone())];
    }

    private static JsonElement Response(List<JsonElement> frames, long id) => frames.Single(f => f.TryGetProperty("id", out var i) && i.GetInt64() == id);

    [TestMethod]
    public async Task FirstFrame_IsReady_AndPingAnswers()
    {
        var frames = await RunAsync("{\"id\":1,\"method\":\"ping\"}\n");

        Assert.IsTrue(frames[0].GetProperty("ready").GetBoolean());
        Assert.AreEqual(NdjsonServer.ProtocolVersion, frames[0].GetProperty("protocol").GetInt32());
        Assert.IsTrue(Response(frames, 1).GetProperty("value").GetProperty("pong").GetBoolean());
    }

    [TestMethod]
    public async Task Handler_ValueIsReturned_WithCamelCase()
    {
        var handlers = new Dictionary<string, RpcHandler> { ["echo"] = (p, _) => Task.FromResult<object?>(new { Answer = 42, Echo = p.GetProperty("text").GetString() }) };

        var frames = await RunAsync("{\"id\":7,\"method\":\"echo\",\"params\":{\"text\":\"hi\"}}\n", handlers);

        var value = Response(frames, 7).GetProperty("value");
        Assert.IsTrue(Response(frames, 7).GetProperty("ok").GetBoolean());
        Assert.AreEqual(42, value.GetProperty("answer").GetInt32());
        Assert.AreEqual("hi", value.GetProperty("echo").GetString());
    }

    [TestMethod]
    public async Task UnknownMethod_IsAnError_NotADroppedRequest()
    {
        var frames = await RunAsync("{\"id\":2,\"method\":\"nope\"}\n");

        var response = Response(frames, 2);
        Assert.IsFalse(response.GetProperty("ok").GetBoolean());
        Assert.AreEqual(RpcErrorCodes.UnknownMethod, response.GetProperty("error").GetProperty("code").GetString());
    }

    [TestMethod]
    public async Task MalformedFrame_GetsAnInvalidRequestError_AndTheServerKeepsGoing()
    {
        var frames = await RunAsync("not json\n{\"method\":\"ping\"}\n{\"id\":3,\"method\":\"ping\"}\n");

        Assert.AreEqual(2, frames.Count(f => f.TryGetProperty("error", out var e) && e.GetProperty("code").GetString() == RpcErrorCodes.InvalidRequest));
        Assert.IsTrue(Response(frames, 3).GetProperty("ok").GetBoolean());
    }

    [TestMethod]
    public async Task HandlerFailures_MapToStableCodes()
    {
        var handlers = new Dictionary<string, RpcHandler>
        {
            ["bad"] = (_, _) => throw new ArgumentException("bad value"),
            ["boom"] = (_, _) => throw new InvalidOperationException("boom"),
            ["custom"] = (_, _) => throw new RpcException("my-code", "custom failure"),
        };

        var frames = await RunAsync("{\"id\":1,\"method\":\"bad\"}\n{\"id\":2,\"method\":\"boom\"}\n{\"id\":3,\"method\":\"custom\"}\n", handlers);

        Assert.AreEqual(RpcErrorCodes.InvalidParams, Response(frames, 1).GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual(RpcErrorCodes.Internal, Response(frames, 2).GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual("my-code", Response(frames, 3).GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual("custom failure", Response(frames, 3).GetProperty("error").GetProperty("message").GetString());
    }

    [TestMethod]
    public async Task Cancel_AbortsAnInFlightRequest()
    {
        var started = new TaskCompletionSource();
        var handlers = new Dictionary<string, RpcHandler>
        {
            ["slow"] = async (_, token) =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, token);
                return null;
            },
        };
        var reader = new BlockingReader();
        var output = new StringWriter { NewLine = "\n" };
        var server = new NdjsonServer(reader, output, handlers);
        var run = server.RunAsync(CancellationToken.None);

        reader.Push("{\"id\":1,\"method\":\"slow\"}");
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        reader.Push("{\"id\":2,\"method\":\"cancel\",\"params\":{\"id\":1}}");
        await Task.Delay(300);
        reader.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(10));

        var frames = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToList();
        Assert.AreEqual(RpcErrorCodes.Cancelled, Response(frames, 1).GetProperty("error").GetProperty("code").GetString());
    }

    [TestMethod]
    public async Task Notify_WritesAnEventFrame()
    {
        var output = new StringWriter { NewLine = "\n" };
        var server = new NdjsonServer(new StringReader(string.Empty), output, new Dictionary<string, RpcHandler>());

        await server.NotifyAsync("changed");

        using var document = JsonDocument.Parse(output.ToString().Trim());
        Assert.AreEqual("changed", document.RootElement.GetProperty("event").GetString());
    }

    /// <summary>A reader whose lines are pushed from the test, so requests can overlap.</summary>
    private sealed class BlockingReader : TextReader
    {
        private readonly System.Threading.Channels.Channel<string?> _lines = System.Threading.Channels.Channel.CreateUnbounded<string?>();

        public void Push(string line) => _lines.Writer.TryWrite(line);

        public void Complete() => _lines.Writer.TryComplete();

        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            try
            {
                return await _lines.Reader.ReadAsync(cancellationToken);
            }
            catch (System.Threading.Channels.ChannelClosedException)
            {
                return null;
            }
        }
    }
}
