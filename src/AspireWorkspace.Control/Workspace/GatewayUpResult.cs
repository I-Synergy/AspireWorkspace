namespace AspireWorkspace.Control.Workspace;

/// <summary>The outcome of making sure the gateway runs before the AppHosts start.</summary>
/// <param name="Ok">False when the gateway is not running and could not be started.</param>
/// <param name="Detail">One line for the user.</param>
internal sealed record GatewayUpResult(bool Ok, string Detail);
