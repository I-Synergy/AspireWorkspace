using System.Collections.Concurrent;
using AspireWorkspace.Endpoints;

namespace Aspire.Hosting;

/// <summary>Tracks the entries this process published so they can be removed on shutdown and on process exit.</summary>
internal static class WorkspaceRegistry
{
    private static readonly ConcurrentDictionary<(string Directory, string Name, int Pid), byte> Entries = new();
    private static int _hooked;

    public static void Track(string directory, string name, int pid)
    {
        Entries[(directory, name, pid)] = 0;
        if (Interlocked.Exchange(ref _hooked, 1) == 0)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => RemoveAll();
        }
    }

    public static void Remove(string directory, string name, int pid)
    {
        Entries.TryRemove((directory, name, pid), out _);
        new EndpointDirectoryWriter(directory).Remove(name, pid);
    }

    public static void RemoveAll()
    {
        foreach (var (directory, name, pid) in Entries.Keys.ToArray())
        {
            Remove(directory, name, pid);
        }
    }
}
