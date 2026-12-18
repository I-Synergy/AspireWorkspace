namespace AspireWorkspace.VSCode.Protocol;

/// <summary>A failure the caller should see as a protocol error with a stable <see cref="Code"/>.</summary>
internal sealed class RpcException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
