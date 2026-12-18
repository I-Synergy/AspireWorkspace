namespace AspireWorkspace.Control.Workspace;

/// <summary>The result of <c>up</c> for one AppHost.</summary>
internal sealed record UpResult(string Name, UpOutcome Outcome, string Detail);
