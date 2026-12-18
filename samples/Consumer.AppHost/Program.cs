// The Consumer AppHost (a different "repository" in real life). It reaches Identity by its stable name, so it keeps
// working when the Identity AppHost restarts on other ports. Environment overrides exist only for the end-to-end script.
var builder = DistributedApplication.CreateBuilder(args);

var name = Environment.GetEnvironmentVariable("SAMPLE_CONSUMER_NAME") ?? "consumer";
var reference = Environment.GetEnvironmentVariable("SAMPLE_REFERENCE") ?? "identity";
var mode = Enum.Parse<WorkspaceReferenceMode>(Environment.GetEnvironmentVariable("SAMPLE_MODE") ?? nameof(WorkspaceReferenceMode.StableName));
var timeout = TimeSpan.FromSeconds(double.Parse(Environment.GetEnvironmentVariable("SAMPLE_DIRECT_TIMEOUT_SECONDS") ?? "30", System.Globalization.CultureInfo.InvariantCulture));

builder.AddDotnetProject(name, "../Consumer.Api/Consumer.Api.csproj")
    .WithHttpEndpoint()
    .WithHttpsEndpoint()
    .WithWorkspaceEnvironment()
    .ReferenceWorkspace(reference, envVar: "IDENTITY_URL", mode: mode, timeout: timeout)
    .PublishToWorkspace(name);

builder.Build().Run();
