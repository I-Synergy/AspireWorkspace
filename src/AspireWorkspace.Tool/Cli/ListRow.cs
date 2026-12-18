namespace AspireWorkspace.Tool.Cli;

/// <summary>One live directory entry as shown by <c>list</c>.</summary>
internal sealed record ListRow(string Name, string? Https, string? Http, string StableUrl, int AppHostPid, DateTime UpdatedUtc, bool Active);
