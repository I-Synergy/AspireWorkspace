using AspireWorkspace.Endpoints;
using Microsoft.Extensions.Logging;
using Yarp.ReverseProxy.Configuration;

namespace AspireWorkspace.Tool.Gateway;

/// <summary>
/// Feeds YARP from the endpoint directory: a debounced <see cref="FileSystemWatcher"/> reacts to file changes and a slow poll notices
/// AppHosts that died without touching a file.
/// </summary>
internal sealed class DirectoryProxyConfigProvider : IProxyConfigProvider, IDisposable
{
    private readonly EndpointDirectoryReader _reader;
    private readonly string _domain;
    private readonly ILogger<DirectoryProxyConfigProvider> _logger;
    private readonly TimeSpan _debounce;
    private readonly FileSystemWatcher? _watcher;
    private readonly Timer _debounceTimer;
    private readonly Timer _pollTimer;
    private readonly Lock _gate = new();
    private ProxyConfigSnapshot _current;

    public DirectoryProxyConfigProvider(WorkspaceSettings settings, ILogger<DirectoryProxyConfigProvider> logger, TimeSpan? debounce = null, TimeSpan? pollInterval = null)
    {
        _domain = settings.Domain;
        _logger = logger;
        _debounce = debounce ?? TimeSpan.FromMilliseconds(150);
        DirectoryPermissions.Create(settings.DirectoryPath);
        _reader = new EndpointDirectoryReader(settings.DirectoryPath);

        _current = new ProxyConfigSnapshot(RouteTable.Build(_reader.ReadLiveByName(), _domain));
        LogTable("Loaded", _current.Table);

        _debounceTimer = new Timer(_ => Reload(), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(settings.DirectoryPath, "*.json")
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.DirectoryName,
        };
        _watcher.Changed += OnFileEvent;
        _watcher.Created += OnFileEvent;
        _watcher.Deleted += OnFileEvent;
        _watcher.Renamed += OnFileEvent;
        _watcher.EnableRaisingEvents = true;

        var poll = pollInterval ?? TimeSpan.FromSeconds(2);
        _pollTimer = new Timer(_ => Reload(), null, poll, poll);
    }

    public IProxyConfig GetConfig() => _current;

    /// <summary>The names currently routed, for the 404 page and the health endpoint.</summary>
    public IReadOnlyList<string> ServiceNames => _current.Table.ServiceNames;

    public void Reload()
    {
        lock (_gate)
        {
            RouteTable table;
            try
            {
                table = RouteTable.Build(_reader.ReadLiveByName(), _domain);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("Could not read the endpoint directory: {Message}", ex.Message);
                return;
            }

            if (table.Signature == _current.Table.Signature)
            {
                return;
            }

            var previous = _current;
            _current = new ProxyConfigSnapshot(table);
            LogDiff(previous.Table, table);
            previous.SignalChanged();
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounceTimer.Dispose();
        _pollTimer.Dispose();
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e) => _debounceTimer.Change(_debounce, Timeout.InfiniteTimeSpan);

    private void LogTable(string verb, RouteTable table)
    {
        _logger.LogInformation("{Verb}: {Services}", verb, table.Clusters.Count == 0 ? "no services" : string.Join(", ", table.Clusters.Select(Describe)));
        foreach (var skipped in table.Skipped)
        {
            _logger.LogWarning("Ignored {Reason}", skipped);
        }
    }

    private void LogDiff(RouteTable before, RouteTable after)
    {
        var old = before.Clusters.ToDictionary(c => c.ClusterId, Describe);
        var now = after.Clusters.ToDictionary(c => c.ClusterId, Describe);
        foreach (var name in now.Keys.Except(old.Keys).Order())
        {
            _logger.LogInformation("+ {Service}", now[name]);
        }

        foreach (var name in old.Keys.Except(now.Keys).Order())
        {
            _logger.LogInformation("- {Service}", name);
        }

        foreach (var name in now.Keys.Intersect(old.Keys).Where(n => now[n] != old[n]).Order())
        {
            _logger.LogInformation("~ {Service}", now[name]);
        }

        foreach (var skipped in after.Skipped.Except(before.Skipped))
        {
            _logger.LogWarning("Ignored {Reason}", skipped);
        }
    }

    private string Describe(ClusterConfig cluster)
    {
        var addresses = cluster.Destinations!.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => d.Value.Address).ToList();
        var extra = addresses.Count > 1 ? $" (+{addresses.Count - 1} fallback)" : string.Empty;
        return $"{cluster.ClusterId}.{_domain} -> {addresses[0]}{extra}";
    }
}
