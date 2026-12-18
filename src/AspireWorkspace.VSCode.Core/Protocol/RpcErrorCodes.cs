namespace AspireWorkspace.VSCode.Protocol;

/// <summary>Stable error codes of the sidecar protocol.</summary>
internal static class RpcErrorCodes
{
    public const string InvalidRequest = "invalid-request";
    public const string UnknownMethod = "unknown-method";
    public const string InvalidParams = "invalid-params";
    public const string Cancelled = "cancelled";
    public const string Internal = "internal";
}
