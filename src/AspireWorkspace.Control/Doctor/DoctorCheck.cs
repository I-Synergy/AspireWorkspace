namespace AspireWorkspace.Control.Doctor;

/// <summary>The result of one <c>doctor</c> check.</summary>
/// <param name="Id">Stable machine id (for example <c>certificates</c> or <c>service:identity:4711</c>); never localised or reworded.</param>
/// <param name="Name">Display name.</param>
/// <param name="Status">Outcome.</param>
/// <param name="Detail">Human-readable explanation.</param>
/// <param name="Fix">The CLI command that addresses a non-ok result (<c>init</c>, <c>trust</c> or <c>start</c>), or <see langword="null"/>. Informational only: a UI offers it as a button that runs the real command, which asks for its own confirmation.</param>
internal sealed record DoctorCheck(string Id, string Name, DoctorStatus Status, string Detail, string? Fix = null);
