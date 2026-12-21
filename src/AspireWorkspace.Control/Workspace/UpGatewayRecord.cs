namespace AspireWorkspace.Control.Workspace;

/// <summary>The gateway process <c>up</c> started, as recorded in <c>up-gateway.json</c>.</summary>
/// <param name="Pid">The process id.</param>
/// <param name="StartUtc">The start time of that process (guards against pid reuse).</param>
internal sealed record UpGatewayRecord(int Pid, DateTime StartUtc);
