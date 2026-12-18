using Aspire.Hosting.ApplicationModel;
using AspireWorkspace.Endpoints;

namespace Aspire.Hosting;

internal static class WorkspaceEntryFactory
{
    public static ServiceEntry Create(string name, int pid, DateTime appHostStartUtc, IEnumerable<(string Scheme, string Url)> endpoints, IEnumerable<string>? references = null) =>
        new(name, pid, appHostStartUtc, DateTime.UtcNow, endpoints.Select(e => new EndpointInfo(e.Scheme, e.Url)).ToList())
        {
            References = ServiceEntry.NormalizeReferences(references),
        };

    public static List<(string Scheme, string Url)> AllocatedEndpoints(IResourceWithEndpoints resource)
    {
        var result = new List<(string, string)>();
        foreach (var endpoint in resource.GetEndpoints())
        {
            if (endpoint.IsAllocated)
            {
                result.Add((endpoint.Scheme, endpoint.Url));
            }
        }

        return result;
    }

    public static string DefaultEnvironmentVariable(string serviceName) =>
        serviceName.ToUpperInvariant().Replace('-', '_') + "_URL";
}
