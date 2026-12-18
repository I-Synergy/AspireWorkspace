namespace AspireWorkspace;

/// <summary>Builds the stable <c>https://&lt;service&gt;.&lt;domain&gt;</c> URLs.</summary>
public static class StableUrl
{
    /// <summary>Builds the stable URL of a service. The port is omitted when it is 443.</summary>
    /// <param name="serviceName">The service name (a DNS label).</param>
    /// <param name="domain">The workspace domain.</param>
    /// <param name="gatewayPort">The gateway port.</param>
    /// <exception cref="ArgumentException">The service name is not a valid DNS label.</exception>
    public static string Build(string serviceName, string domain, int gatewayPort)
    {
        ServiceName.EnsureValid(serviceName);
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        ArgumentOutOfRangeException.ThrowIfLessThan(gatewayPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(gatewayPort, 65535);
        return gatewayPort == 443 ? $"https://{serviceName}.{domain}" : $"https://{serviceName}.{domain}:{gatewayPort}";
    }
}
