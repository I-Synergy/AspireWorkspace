namespace AspireWorkspace.Control.Workspace;

/// <summary>The outcome of stopping the gateway at the end of <c>down</c>.</summary>
/// <param name="Stopped">True when the gateway was stopped.</param>
/// <param name="Detail">One line for the user.</param>
internal sealed record GatewayDownResult(bool Stopped, string Detail);
