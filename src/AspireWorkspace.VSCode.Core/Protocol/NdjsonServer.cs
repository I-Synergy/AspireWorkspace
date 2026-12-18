using System.Collections.Concurrent;
using System.Text.Json;

namespace AspireWorkspace.VSCode.Protocol;

/// <summary>
/// Newline-delimited JSON server for the VS Code extension host. One frame per line; stdout carries frames only.
/// </summary>
/// <remarks>
/// Request: <c>{"id":1,"method":"status","params":{}}</c>.
/// Response: <c>{"id":1,"ok":true,"value":...}</c> or <c>{"id":1,"ok":false,"error":{"code":"...","message":"..."}}</c>.
/// Event: <c>{"event":"changed"}</c>. First frame: <c>{"ready":true,"protocol":1}</c>.
/// <c>{"id":2,"method":"cancel","params":{"id":1}}</c> aborts an in-flight request.
/// Requests run concurrently and are matched by id; a method that throws still gets an answer.
/// </remarks>
internal sealed class NdjsonServer(TextReader input, TextWriter output, IReadOnlyDictionary<string, RpcHandler> handlers)
{
    public const int ProtocolVersion = 1;

    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<long, CancellationTokenSource> _inFlight = new();

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await WriteAsync(new { ready = true, protocol = ProtocolVersion }, cancellationToken).ConfigureAwait(false);

        var running = new List<Task>();
        while (!cancellationToken.IsCancellationRequested)
        {
            string? line;
            try
            {
                line = await input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (line is null)
            {
                break;
            }

            if (line.Length > 0)
            {
                running.Add(ProcessLineAsync(line, cancellationToken));
            }
        }

        foreach (var source in _inFlight.Values)
        {
            source.Cancel();
        }

        await Task.WhenAll(running).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Pushes an event frame to the host.</summary>
    public Task NotifyAsync(string name, CancellationToken cancellationToken = default) => WriteAsync(new { @event = name }, cancellationToken);

    private async Task ProcessLineAsync(string line, CancellationToken cancellationToken)
    {
        long id = 0;
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("id", out var idElement) || !idElement.TryGetInt64(out id) ||
                !root.TryGetProperty("method", out var methodElement) || methodElement.ValueKind != JsonValueKind.String)
            {
                throw new RpcException(RpcErrorCodes.InvalidRequest, "A request needs a numeric id and a string method.");
            }

            var method = methodElement.GetString()!;
            var parameters = root.TryGetProperty("params", out var p) ? p.Clone() : default;

            if (method == "cancel")
            {
                if (parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("id", out var target) && target.TryGetInt64(out var targetId) &&
                    _inFlight.TryGetValue(targetId, out var victim))
                {
                    victim.Cancel();
                }

                await WriteAsync(new { id, ok = true, value = (object?)null }, cancellationToken).ConfigureAwait(false);
                return;
            }

            if (method == "ping")
            {
                await WriteAsync(new { id, ok = true, value = new { pong = true, protocol = ProtocolVersion } }, cancellationToken).ConfigureAwait(false);
                return;
            }

            if (!handlers.TryGetValue(method, out var handler))
            {
                throw new RpcException(RpcErrorCodes.UnknownMethod, $"Unknown method '{method}'.");
            }

            using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _inFlight[id] = source;
            try
            {
                var value = await handler(parameters, source.Token).ConfigureAwait(false);
                await WriteAsync(new { id, ok = true, value }, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _inFlight.TryRemove(id, out _);
            }
        }
        catch (JsonException ex)
        {
            await WriteErrorAsync(id, RpcErrorCodes.InvalidRequest, ex.Message, cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex)
        {
            await WriteErrorAsync(id, ex.Code, ex.Message, cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            await WriteErrorAsync(id, RpcErrorCodes.InvalidParams, ex.Message, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await WriteErrorAsync(id, RpcErrorCodes.Cancelled, "The request was cancelled.", CancellationToken.None).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A protocol boundary must answer every request instead of dropping it.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            await WriteErrorAsync(id, RpcErrorCodes.Internal, ex.Message, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private Task WriteErrorAsync(long id, string code, string message, CancellationToken cancellationToken) =>
        WriteAsync(new { id, ok = false, error = new { code, message } }, cancellationToken);

    private async Task WriteAsync(object frame, CancellationToken cancellationToken)
    {
        var line = JsonSerializer.Serialize(frame, ProtocolJson.Options);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await output.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
