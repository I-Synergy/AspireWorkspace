namespace AspireWorkspace.Control.Gateway;

/// <summary>Well-known paths the gateway serves, shared by the gateway, <c>doctor</c> and the VS Code sidecar.</summary>
internal static class GatewayPaths
{
    /// <summary>Health endpoint answered on every host name.</summary>
    public const string Health = "/__workspace/health";

    /// <summary>
    /// Traffic counters per service. Answered only to requests addressed to the loopback address itself (<c>127.0.0.1</c> or <c>[::1]</c>),
    /// never on a proxied service name, so a web page cannot read it through DNS rebinding or a <c>*.dev.localhost</c> origin.
    /// </summary>
    public const string Stats = "/__workspace/stats";
}
