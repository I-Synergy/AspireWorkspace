namespace AspireWorkspace.Control.Gateway;

/// <summary>Describes the running gateway; stored in <c>gateway.json</c> next to the endpoint directory.</summary>
internal sealed record GatewayLockInfo(int Pid, DateTime StartUtc, int Port);
