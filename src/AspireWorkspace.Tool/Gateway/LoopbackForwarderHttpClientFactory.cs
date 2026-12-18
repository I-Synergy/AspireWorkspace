using Yarp.ReverseProxy.Forwarder;

namespace AspireWorkspace.Tool.Gateway;

/// <summary>
/// Accepts any backend certificate. This is only safe because <see cref="RouteTable"/> admits loopback destinations exclusively:
/// the traffic never leaves the machine, and dev certificates of Aspire projects are not trusted by the gateway process.
/// </summary>
internal sealed class LoopbackForwarderHttpClientFactory : ForwarderHttpClientFactory
{
    protected override void ConfigureHandler(ForwarderHttpClientContext context, SocketsHttpHandler handler)
    {
        base.ConfigureHandler(context, handler);
        handler.SslOptions.RemoteCertificateValidationCallback = static (_, _, _, _) => true;
    }
}
