namespace AspireWorkspace.Tool.Doctor;

/// <summary>The result of one <c>doctor</c> check.</summary>
internal sealed record DoctorCheck(string Name, DoctorStatus Status, string Detail);
