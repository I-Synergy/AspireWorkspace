namespace Aspire.Hosting;

/// <summary>Sets the workspace environment variables for the duration of a test and restores them afterwards.</summary>
internal sealed class WorkspaceEnvironment : IDisposable
{
    private static readonly string[] Names = ["ASPIRE_WORKSPACE_DIR", "ASPIRE_WORKSPACE_DOMAIN", "ASPIRE_WORKSPACE_PORT", "ASPIRE_WORKSPACE_CRL_PORT"];
    private readonly Dictionary<string, string?> _previous = Names.ToDictionary(n => n, Environment.GetEnvironmentVariable);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "aw-hosting-" + Guid.NewGuid().ToString("N"));

    public WorkspaceEnvironment(string? domain = null, int? port = null)
    {
        Directory = Path.Combine(_root, "endpoints");
        Environment.SetEnvironmentVariable("ASPIRE_WORKSPACE_DIR", Directory);
        Environment.SetEnvironmentVariable("ASPIRE_WORKSPACE_DOMAIN", domain);
        Environment.SetEnvironmentVariable("ASPIRE_WORKSPACE_PORT", port?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Environment.SetEnvironmentVariable("ASPIRE_WORKSPACE_CRL_PORT", null);
    }

    public string Directory { get; }

    public string CertificatesPath => Path.Combine(_root, "certs");

    public void Dispose()
    {
        foreach (var (name, value) in _previous)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        try
        {
            System.IO.Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
