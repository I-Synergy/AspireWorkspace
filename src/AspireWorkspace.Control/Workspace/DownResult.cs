namespace AspireWorkspace.Control.Workspace;

/// <summary>The result of <c>down</c> for one AppHost.</summary>
/// <param name="Name">The service name.</param>
/// <param name="Outcome">What happened.</param>
/// <param name="UsedBy">Other workspace files that also use this AppHost (for the "also used by" message).</param>
internal sealed record DownResult(string Name, DownOutcome Outcome, IReadOnlyList<string> UsedBy);
