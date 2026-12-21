namespace AspireWorkspace.Control.Workspace;

/// <summary>One AppHost of a workspace file as recorded by <c>up</c>.</summary>
/// <param name="WorkspaceFile">The absolute path of the workspace file that listed it.</param>
/// <param name="Name">The service name.</param>
/// <param name="Pid">The pid of the process <c>up</c> started, or 0 when it reused a running AppHost.</param>
/// <param name="StartUtc">The start time of that process (guards against pid reuse).</param>
/// <param name="AppHostPid">
/// The pid of the AppHost process that published the service, or 0 when it is not known. It is a different process from <paramref name="Pid"/>:
/// <c>dotnet run</c> hands an AppHost over to the Aspire CLI, which runs it (and its services) outside the tree of the process <c>up</c> started.
/// </param>
/// <param name="AppHostStartUtc">The start time of the AppHost process (guards against pid reuse).</param>
internal sealed record UpRecord(string WorkspaceFile, string Name, int Pid, DateTime StartUtc, int AppHostPid = 0, DateTime AppHostStartUtc = default)
{
    /// <summary>True when <c>up</c> started the process itself (and so may stop it).</summary>
    public bool StartedByUp => Pid > 0;
}
