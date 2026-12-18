using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using AspireWorkspace.Http;

namespace AspireWorkspace.Certificates;

[TestClass]
public sealed class WorkspaceHttpTests
{
    [TestMethod]
    public async Task TrustingValidation_AcceptsWorkspaceLeaf_AndRejectsForeignCa()
    {
        using var temp = new TempDirectory();
        var store = new WorkspaceCertificateStore(temp.Combine("certs"));
        store.Ensure("dev.localhost");
        using var foreign = new TempDirectory();
        var foreignStore = new WorkspaceCertificateStore(foreign.Combine("certs"));
        foreignStore.Ensure("dev.localhost");

        using var server = store.LoadServerCertificate();
        using var ca = store.LoadCaCertificate();
        using var foreignCa = foreignStore.LoadCaCertificate();

        Assert.IsTrue(await HandshakeAsync(server, ca, "identity.dev.localhost"));
        Assert.IsFalse(await HandshakeAsync(server, foreignCa, "identity.dev.localhost"));
        Assert.IsFalse(await HandshakeAsync(server, ca, "identity.other.localhost"), "name mismatch must still fail");
    }

    [TestMethod]
    public void CreateTrustingHandler_ReadsCaFromSettings()
    {
        using var temp = new TempDirectory();
        var settings = WorkspaceSettings.Resolve(_ => null, temp.Path);
        new WorkspaceCertificateStore(settings.CertificatesPath).Ensure(settings.Domain);
        using var handler = WorkspaceHttp.CreateTrustingHandler(settings);
        Assert.IsNotNull(handler.SslOptions.RemoteCertificateValidationCallback);
    }

    private static async Task<bool> HandshakeAsync(System.Security.Cryptography.X509Certificates.X509Certificate2 serverCert, System.Security.Cryptography.X509Certificates.X509Certificate2 trustedCa, string host)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var serverTask = Task.Run(async () =>
            {
                using var tcp = await listener.AcceptTcpClientAsync();
                using var ssl = new SslStream(tcp.GetStream());
                try
                {
                    await ssl.AuthenticateAsServerAsync(serverCert);
                    _ = await ssl.ReadAsync(new byte[1]);
                }
                catch (Exception ex) when (ex is System.Security.Authentication.AuthenticationException or IOException)
                {
                }
            });

            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port);
            using var clientSsl = new SslStream(client.GetStream());
            var options = new SslClientAuthenticationOptions { TargetHost = host };
            WorkspaceHttp.Configure(options, trustedCa);
            try
            {
                await clientSsl.AuthenticateAsClientAsync(options);
                clientSsl.WriteByte(1);
                return true;
            }
            catch (System.Security.Authentication.AuthenticationException)
            {
                return false;
            }
            finally
            {
                client.Close();
                await serverTask;
            }
        }
        finally
        {
            listener.Stop();
        }
    }
}
