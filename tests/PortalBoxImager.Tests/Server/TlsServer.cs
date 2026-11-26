using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace PortalBoxImager.Tests.Server;

/// <summary>
/// An HTTPS server on 127.0.0.1 that shows <c>certificate</c> and answers every request with
/// <c>response</c> (status line and headers, no body), until disposed.
/// </summary>
public sealed class TlsServer : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly X509Certificate2 certificate;
    private readonly Task loop;

    /// <param name="certificate">Must hold its private key.</param>
    public TlsServer(X509Certificate2 certificate, string response)
    {
        // Windows TLS wants a key it can find again, not the ephemeral one a CertificateRequest made.
        this.certificate = X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);
        listener.Start();
        Url = $"https://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        loop = ServeAsync(response);
    }

    public string Url { get; }

    private async Task ServeAsync(string response)
    {
        try
        {
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync(stop.Token);
                try
                {
                    await using var tls = new SslStream(client.GetStream());
                    await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, stop.Token);
                    var buffer = new byte[4096];
                    var request = "";
                    while (!request.Contains("\r\n\r\n", StringComparison.Ordinal))
                    {
                        var n = await tls.ReadAsync(buffer, stop.Token);
                        if (n == 0)
                            break;
                        request += Encoding.ASCII.GetString(buffer, 0, n);
                    }

                    await tls.WriteAsync(Encoding.ASCII.GetBytes(response + "Content-Length: 0\r\nConnection: close\r\n\r\n"), stop.Token);
                }
                catch (Exception e) when (e is IOException or System.Security.Authentication.AuthenticationException)
                {
                    // The client gave up on this connection; serve the next.
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        listener.Stop();
        await loop;
        certificate.Dispose();
        stop.Dispose();
    }
}
