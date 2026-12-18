namespace AspireWorkspace.Control.Workspace;

/// <summary>What <c>up</c> did with one AppHost.</summary>
internal enum UpOutcome
{
    /// <summary>Started by this <c>up</c> and its service is published.</summary>
    Started,

    /// <summary>A live AppHost with that name already ran; it was reused.</summary>
    Reused,

    /// <summary>Started, but the service did not appear in time (it may still be starting).</summary>
    StartedNotReady,

    /// <summary>Could not be started (missing or invalid project).</summary>
    Failed,
}
