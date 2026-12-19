using System.Collections.Concurrent;

namespace AspireWorkspace.Tool.Gateway;

/// <summary>
/// Per-service request counters over a sliding window (one bucket per second). Only names the caller passes in are counted, and at most
/// <see cref="MaxServices"/> of them, so the memory use does not depend on what clients send.
/// </summary>
internal sealed class TrafficCounters(TimeProvider time, int windowSeconds = TrafficCounters.DefaultWindowSeconds)
{
    public const int DefaultWindowSeconds = 60;
    public const int MaxServices = 256;

    private readonly ConcurrentDictionary<string, Series> _series = new(StringComparer.Ordinal);

    public int WindowSeconds { get; } = windowSeconds;

    public void Record(string service, bool isError)
    {
        if (!_series.TryGetValue(service, out var series))
        {
            if (_series.Count >= MaxServices)
            {
                return;
            }

            series = _series.GetOrAdd(service, _ => new Series(WindowSeconds));
        }

        series.Add(Second(), isError);
    }

    /// <summary>The totals of every service seen, over the last <see cref="WindowSeconds"/> seconds.</summary>
    public IReadOnlyDictionary<string, TrafficSnapshot> Snapshot()
    {
        var now = Second();
        var result = new SortedDictionary<string, TrafficSnapshot>(StringComparer.Ordinal);
        foreach (var (name, series) in _series)
        {
            var (requests, errors) = series.Total(now);
            result[name] = new TrafficSnapshot(
                requests,
                errors,
                Math.Round((double)requests / WindowSeconds, 3),
                requests == 0 ? 0 : Math.Round((double)errors / requests, 3));
        }

        return result;
    }

    private long Second() => time.GetUtcNow().ToUnixTimeSeconds();

    private sealed class Series(int size)
    {
        private readonly long[] _seconds = new long[size];
        private readonly int[] _requests = new int[size];
        private readonly int[] _errors = new int[size];
        private readonly object _gate = new();

        public void Add(long second, bool isError)
        {
            lock (_gate)
            {
                var slot = (int)(second % size);
                if (_seconds[slot] != second)
                {
                    _seconds[slot] = second;
                    _requests[slot] = 0;
                    _errors[slot] = 0;
                }

                _requests[slot]++;
                if (isError)
                {
                    _errors[slot]++;
                }
            }
        }

        public (int Requests, int Errors) Total(long now)
        {
            lock (_gate)
            {
                int requests = 0, errors = 0;
                for (var i = 0; i < size; i++)
                {
                    if (_seconds[i] > now - size && _seconds[i] <= now)
                    {
                        requests += _requests[i];
                        errors += _errors[i];
                    }
                }

                return (requests, errors);
            }
        }
    }
}

/// <summary>Requests and 5xx responses of one service in the window, with the derived rates.</summary>
internal sealed record TrafficSnapshot(int Requests, int Errors, double PerSecond, double ErrorRate);
