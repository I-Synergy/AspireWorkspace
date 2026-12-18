using System.Net;

namespace AspireWorkspace.Tool.Gateway;

internal static class LoopbackAddress
{
    /// <summary>True for <c>localhost</c>, <c>*.localhost</c> and loopback IP literals.</summary>
    public static bool IsLoopback(Uri uri)
    {
        var host = uri.Host;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);
    }
}
