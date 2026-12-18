namespace AspireWorkspace.Control.Services;

/// <summary>One live directory entry as shown by <c>list</c> and by the VS Code services view.</summary>
internal sealed record ListRow(string Name, string? Https, string? Http, string StableUrl, int AppHostPid, DateTime UpdatedUtc, bool Active);
