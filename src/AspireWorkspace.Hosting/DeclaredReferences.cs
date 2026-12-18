using System.Runtime.CompilerServices;

namespace Aspire.Hosting;

/// <summary>
/// Remembers, per resource, the workspace services it declared through <c>ReferenceWorkspace</c>, so <c>PublishToWorkspace</c> can write them into
/// the entry whatever the order of the two calls. The entry is written when the endpoints are allocated, after the model is fully built.
/// </summary>
internal static class DeclaredReferences
{
    private static readonly ConditionalWeakTable<object, List<string>> Table = new();

    public static void Add(object resource, string name)
    {
        var list = Table.GetOrCreateValue(resource);
        lock (list)
        {
            list.Add(name);
        }
    }

    public static IReadOnlyList<string> Get(object resource)
    {
        if (!Table.TryGetValue(resource, out var list))
        {
            return [];
        }

        lock (list)
        {
            return list.ToArray();
        }
    }
}
