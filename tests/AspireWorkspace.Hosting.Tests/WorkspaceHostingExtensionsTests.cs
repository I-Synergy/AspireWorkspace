using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Eventing;
using AspireWorkspace.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Aspire.Hosting;

[TestClass]
[DoNotParallelize]
public sealed class WorkspaceHostingExtensionsTests
{
    private static async Task<Dictionary<string, string>> EvaluateEnvironmentAsync(IResource resource)
    {
        var values = new Dictionary<string, object>();
        var context = new EnvironmentCallbackContext(new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run), environmentVariables: values);
        Assert.IsTrue(resource.TryGetAnnotationsOfType<EnvironmentCallbackAnnotation>(out var annotations));
        foreach (var annotation in annotations)
        {
            await annotation.Callback(context);
        }

        return values.ToDictionary(kv => kv.Key, kv => kv.Value.ToString()!);
    }

    [TestMethod]
    public void EntryFactory_BuildsEntryWithEndpoints()
    {
        var entry = WorkspaceEntryFactory.Create("identity", 42, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), [("http", "http://localhost:5000"), ("https", "https://localhost:5001")]);
        Assert.AreEqual("identity", entry.Name);
        Assert.AreEqual(42, entry.AppHostPid);
        Assert.HasCount(2, entry.Endpoints);
        Assert.AreEqual("https://localhost:5001", entry.PreferredEndpoint!.Url);
    }

    [TestMethod]
    [DataRow("identity", "IDENTITY_URL")]
    [DataRow("my-api", "MY_API_URL")]
    public void DefaultEnvironmentVariable_IsUpperSnakeUrl(string name, string expected) =>
        Assert.AreEqual(expected, WorkspaceEntryFactory.DefaultEnvironmentVariable(name));

    [TestMethod]
    public async Task ReferenceWorkspace_StableName_SetsStableUrlWithoutWaiting()
    {
        using var env = new WorkspaceEnvironment(port: 8443);
        var builder = DistributedApplication.CreateBuilder();
        var consumer = builder.AddContainer("consumer", "image").ReferenceWorkspace("identity");
        var values = await EvaluateEnvironmentAsync(consumer.Resource);
        Assert.AreEqual("https://identity.dev.localhost:8443", values["IDENTITY_URL"]);
    }

    [TestMethod]
    public async Task ReferenceWorkspace_StableName_OmitsPort443_AndHonoursCustomVariableAndDomain()
    {
        using var env = new WorkspaceEnvironment(domain: "corp.localhost", port: 443);
        var builder = DistributedApplication.CreateBuilder();
        var consumer = builder.AddContainer("consumer", "image").ReferenceWorkspace("identity", "AUTHORITY");
        var values = await EvaluateEnvironmentAsync(consumer.Resource);
        Assert.AreEqual("https://identity.corp.localhost", values["AUTHORITY"]);
    }

    [TestMethod]
    public async Task ReferenceWorkspace_Direct_UsesLiveEntry()
    {
        using var env = new WorkspaceEnvironment();
        new EndpointDirectoryWriter(env.Directory).Write(WorkspaceEntryFactory.Create("identity", Environment.ProcessId, ProcessLiveness.CurrentProcessStartUtc(), [("https", "https://localhost:6789")]));
        var builder = DistributedApplication.CreateBuilder();
        var consumer = builder.AddContainer("consumer", "image").ReferenceWorkspace("identity", mode: WorkspaceReferenceMode.Direct);
        var values = await EvaluateEnvironmentAsync(consumer.Resource);
        Assert.AreEqual("https://localhost:6789", values["IDENTITY_URL"]);
    }

    [TestMethod]
    public async Task ReferenceWorkspace_Direct_ThrowsDescriptiveErrorOnTimeout()
    {
        using var env = new WorkspaceEnvironment();
        var builder = DistributedApplication.CreateBuilder();
        var consumer = builder.AddContainer("consumer", "image").ReferenceWorkspace("identity", mode: WorkspaceReferenceMode.Direct, timeout: TimeSpan.FromMilliseconds(400));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => EvaluateEnvironmentAsync(consumer.Resource));
        StringAssert.Contains(ex.Message, "'consumer'");
        StringAssert.Contains(ex.Message, "'identity'");
        StringAssert.Contains(ex.Message, "StableName");
    }

    [TestMethod]
    public async Task WithWorkspaceEnvironment_SetsDomainPortAndCa()
    {
        using var env = new WorkspaceEnvironment(domain: "dev.localhost", port: 8443);
        var builder = DistributedApplication.CreateBuilder();
        var api = builder.AddContainer("api", "image").WithWorkspaceEnvironment();
        var values = await EvaluateEnvironmentAsync(api.Resource);
        Assert.AreEqual("dev.localhost", values["ASPIRE_WORKSPACE_DOMAIN"]);
        Assert.AreEqual("8443", values["ASPIRE_WORKSPACE_PORT"]);
        Assert.AreEqual(Path.Combine(env.CertificatesPath, "ca.pem"), values["ASPIRE_WORKSPACE_CA"]);
    }

    [TestMethod]
    public void PublishToWorkspace_RejectsInvalidNames()
    {
        var builder = DistributedApplication.CreateBuilder();
        var resource = builder.AddContainer("api", "image");
        Assert.Throws<ArgumentException>(() => resource.PublishToWorkspace("Bad Name"));
    }

    [TestMethod]
    public async Task PublishToWorkspace_WritesPerPidEntryOnAllocation_AndRemovesItOnStop()
    {
        using var env = new WorkspaceEnvironment();
        var builder = DistributedApplication.CreateBuilder();
        var container = builder.AddContainer("api", "image").WithHttpsEndpoint(targetPort: 8080, name: "https");
        var before = builder.Services.ToHashSet();
        var api = container.PublishToWorkspace("api");
        var added = builder.Services.Where(d => !before.Contains(d)).ToList();
        var endpoint = api.Resource.Annotations.OfType<EndpointAnnotation>().Single();
        endpoint.AllocatedEndpoint = new AllocatedEndpoint(endpoint, "localhost", 5443);

        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await builder.Eventing.PublishAsync(new ResourceEndpointsAllocatedEvent(api.Resource, services));

        var entries = new EndpointDirectoryReader(env.Directory).ReadAll();
        Assert.HasCount(1, entries);
        Assert.AreEqual("api", entries[0].Name);
        Assert.AreEqual(Environment.ProcessId, entries[0].AppHostPid);
        Assert.AreEqual("https://localhost:5443", entries[0].PreferredEndpoint!.Url);

        // The cleanup hosted service is registered by PublishToWorkspace; instantiate just that one (the full host needs DCP).
        var cleanup = (IHostedService)added.Single(d => d.ServiceType == typeof(IHostedService)).ImplementationFactory!(services);
        Assert.IsInstanceOfType<WorkspaceCleanupService>(cleanup);
        await cleanup.StopAsync(CancellationToken.None);

        Assert.IsEmpty(new EndpointDirectoryReader(env.Directory).ReadAll());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task PublishToWorkspace_WritesDeclaredReferencesIntoTheEntry_WhateverTheCallOrder(bool referenceFirst)
    {
        using var env = new WorkspaceEnvironment();
        var builder = DistributedApplication.CreateBuilder();
        var container = builder.AddContainer("api", "image").WithHttpsEndpoint(targetPort: 8080, name: "https");
        var api = referenceFirst
            ? container.ReferenceWorkspace("identity").ReferenceWorkspace("billing").PublishToWorkspace("api")
            : container.PublishToWorkspace("api").ReferenceWorkspace("identity").ReferenceWorkspace("billing");
        var endpoint = api.Resource.Annotations.OfType<EndpointAnnotation>().Single();
        endpoint.AllocatedEndpoint = new AllocatedEndpoint(endpoint, "localhost", 5443);

        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await builder.Eventing.PublishAsync(new ResourceEndpointsAllocatedEvent(api.Resource, services));

        var entry = new EndpointDirectoryReader(env.Directory).ReadAll().Single();
        CollectionAssert.AreEquivalent(new[] { "identity", "billing" }, entry.References.ToArray());
    }

    [TestMethod]
    public void EntryFactory_NormalizesReferences()
    {
        var entry = WorkspaceEntryFactory.Create("api", 1, DateTime.UtcNow, [], ["identity", "identity", "Not Valid"]);
        CollectionAssert.AreEqual(new[] { "identity" }, entry.References.ToArray());
    }
}
