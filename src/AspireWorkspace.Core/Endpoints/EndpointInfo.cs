namespace AspireWorkspace.Endpoints;

/// <summary>One endpoint of a published service.</summary>
/// <param name="Scheme">The URL scheme, for example <c>https</c>.</param>
/// <param name="Url">The absolute direct URL of the endpoint.</param>
public sealed record EndpointInfo(string Scheme, string Url);
