using System.Security.Cryptography.X509Certificates;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Core.Server;

/// <summary>
/// The site editor's Test button: one HTTPS request to the Maker Portal address, then
/// <see cref="RootCheck"/> on the certificates the server sent. The HTTP answer itself does not matter.
/// </summary>
public static class ServerCheck
{
    public const string OkDetail = "The server answered, and its certificate comes from a root every box trusts.";

    public const string WrongRootDetail =
        "This server's certificate does not come from Let's Encrypt (ISRG Root X1) or Sectigo (USERTrust ECC); every box will refuse every card.";

    public const string NotHttpsDetail = "The address must start with https:// for a box to use it.";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public static async Task<(ServerCheckResult Result, string Detail)> CheckAsync(string url, CancellationToken ct)
    {
        var roots = RootCheck.EmbeddedRoots();
        try
        {
            return await CheckAsync(url, roots, ct).ConfigureAwait(false);
        }
        finally
        {
            foreach (var root in roots)
                root.Dispose();
        }
    }

    /// <summary>As the Test button, with <paramref name="roots"/> as the roots a box trusts (the caller disposes them).</summary>
    public static async Task<(ServerCheckResult Result, string Detail)> CheckAsync(
        string url, X509Certificate2Collection roots, CancellationToken ct)
    {
        if (!SiteProfile.IsHttpsAddress(url))
            return (ServerCheckResult.NotHttps, NotHttpsDetail);

        var uri = new Uri(url.Trim());
        X509Certificate2? leaf = null;
        var sent = new X509Certificate2Collection();
        using var handler = new HttpClientHandler
        {
            // The box does not follow redirects: only the portal's own certificate counts.
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, cert, chain, _) =>
            {
                // Copies: the handshake's own objects are disposed after the callback.
                if (cert is not null)
                    leaf = X509CertificateLoader.LoadCertificate(cert.RawData);
                foreach (var c in chain?.ChainPolicy.ExtraStore ?? [])
                    sent.Add(X509CertificateLoader.LoadCertificate(c.RawData));

                // Accept any certificate: the root check below decides, as the box would.
                return true;
            },
        };
        using var http = new HttpClient(handler) { Timeout = Timeout };
        string? failure = null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            failure = e.Message;
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            failure = $"no answer in {Timeout.TotalSeconds:0} seconds.";
        }

        // A handshake that got as far as the certificate is judged even if the request then failed.
        if (leaf is null)
        {
            Dispose(leaf, sent);
            return (ServerCheckResult.Unreachable, $"Could not reach {uri.Host}: {failure ?? "it sent no certificate."}");
        }

        try
        {
            return RootCheck.EndsAtTrustedRoot(leaf, sent, roots)
                ? (ServerCheckResult.Ok, OkDetail)
                : (ServerCheckResult.WrongRoot, WrongRootDetail);
        }
        finally
        {
            Dispose(leaf, sent);
        }
    }

    private static void Dispose(X509Certificate2? leaf, X509Certificate2Collection sent)
    {
        leaf?.Dispose();
        foreach (var c in sent)
            c.Dispose();
    }
}
