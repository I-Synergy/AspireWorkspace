// The Identity AppHost: one service on dynamic ports, published under the stable name "identity"
// (https://identity.dev.localhost). Nothing here pins a port.
var builder = DistributedApplication.CreateBuilder(args);

builder.AddDotnetProject("identity", "../Identity.Api/Identity.Api.csproj")
    .WithHttpEndpoint()
    .WithHttpsEndpoint()
    .WithWorkspaceEnvironment()
    .PublishToWorkspace("identity");

builder.Build().Run();
