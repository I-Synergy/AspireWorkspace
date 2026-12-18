namespace AspireWorkspace.Control.Abstractions;

/// <summary>The operating-system operations behind <c>up</c> and <c>down</c>; replaced in tests.</summary>
internal interface IAppHostProcesses
{
    /// <summary>Starts the AppHost project detached and returns its process id and start time (UTC).</summary>
    /// <param name="projectPath">The AppHost project file.</param>
    (int Pid, DateTime StartUtc) Start(string projectPath);

    /// <summary>True when the process exists and started at the recorded time.</summary>
    /// <param name="pid">The process id.</param>
    /// <param name="startUtc">The recorded start time.</param>
    bool IsAlive(int pid, DateTime startUtc);

    /// <summary>Stops the process and everything it started.</summary>
    /// <param name="pid">The process id.</param>
    void Kill(int pid);
}
