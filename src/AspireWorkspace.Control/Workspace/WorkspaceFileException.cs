namespace AspireWorkspace.Control.Workspace;

/// <summary>A workspace file is missing, unreadable or invalid. The message is safe to show to the user.</summary>
internal sealed class WorkspaceFileException : Exception
{
    public WorkspaceFileException(string message) : base(message)
    {
    }

    public WorkspaceFileException(string message, Exception inner) : base(message, inner)
    {
    }

    public WorkspaceFileException()
    {
    }
}
