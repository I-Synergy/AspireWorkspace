namespace AspireWorkspace.Control.Workspace;

/// <summary>What <c>down</c> did with one AppHost.</summary>
internal enum DownOutcome
{
    /// <summary>The process that <c>up</c> started was stopped.</summary>
    Stopped,

    /// <summary>Left running: it was not started by this workspace file.</summary>
    Kept,

    /// <summary>Nothing to stop: the process that <c>up</c> started is gone.</summary>
    NotRunning,
}
