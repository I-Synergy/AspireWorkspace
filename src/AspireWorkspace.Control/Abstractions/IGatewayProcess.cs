namespace AspireWorkspace.Control.Abstractions;

/// <summary>The operating-system operations behind starting and stopping the gateway for <c>up</c> and <c>down</c>; replaced in tests.</summary>
internal interface IGatewayProcess
{
    /// <summary>Starts the gateway (<c>aspire-workspace start</c>) detached and returns its process id and start time (UTC).</summary>
    (int Pid, DateTime StartUtc) Start();

    /// <summary>True when the process exists and started at the recorded time.</summary>
    /// <param name="pid">The process id.</param>
    /// <param name="startUtc">The recorded start time.</param>
    bool IsAlive(int pid, DateTime startUtc);

    /// <summary>Stops the process.</summary>
    /// <param name="pid">The process id.</param>
    void Kill(int pid);
}
