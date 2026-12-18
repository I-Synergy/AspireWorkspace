using System.Text.Json;

namespace AspireWorkspace.VSCode.Protocol;

/// <summary>Handles one request method; the result is serialised as the response value.</summary>
internal delegate Task<object?> RpcHandler(JsonElement parameters, CancellationToken cancellationToken);
