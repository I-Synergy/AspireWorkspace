using Microsoft.Extensions.Primitives;
using Yarp.ReverseProxy.Configuration;

namespace AspireWorkspace.Tool.Gateway;

internal sealed class ProxyConfigSnapshot : IProxyConfig
{
    private readonly CancellationTokenSource _changed = new();

    public ProxyConfigSnapshot(RouteTable table)
    {
        Table = table;
        ChangeToken = new CancellationChangeToken(_changed.Token);
    }

    public RouteTable Table { get; }

    public IReadOnlyList<RouteConfig> Routes => Table.Routes;

    public IReadOnlyList<ClusterConfig> Clusters => Table.Clusters;

    public IChangeToken ChangeToken { get; }

    public void SignalChanged() => _changed.Cancel();
}
