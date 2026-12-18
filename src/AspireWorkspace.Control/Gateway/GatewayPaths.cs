namespace AspireWorkspace.Control.Gateway;

/// <summary>Well-known paths the gateway serves, shared by the gateway, <c>doctor</c> and the VS Code sidecar.</summary>
internal static class GatewayPaths
{
    /// <summary>Health endpoint answered on every host name.</summary>
    public const string Health = "/__workspace/health";
}
