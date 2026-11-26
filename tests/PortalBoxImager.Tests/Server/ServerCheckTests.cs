using System.Security.Cryptography.X509Certificates;
using PortalBoxImager.Core.Server;

namespace PortalBoxImager.Tests.Server;

public sealed class ServerCheckTests
{
    [Theory]
    [InlineData("http://portal.example.edu")]
    [InlineData("portal.example.edu")]
    [InlineData("")]
    public async Task NotHttps_NoRequest(string url)
    {
        var (result, detail) = await ServerCheck.CheckAsync(url, TestContext.Current.CancellationToken);

        Assert.Equal(ServerCheckResult.NotHttps, result);
        Assert.Equal("The address must start with https:// for a box to use it.", detail);
    }

    [Fact]
    public async Task NothingListening_Unreachable()
    {
        var (result, detail) = await ServerCheck.CheckAsync("https://127.0.0.1:1/", TestContext.Current.CancellationToken);

        Assert.Equal(ServerCheckResult.Unreachable, result);
        Assert.StartsWith("Could not reach 127.0.0.1: ", detail, StringComparison.Ordinal);
    }

    // The box does not follow redirects, so the portal's own certificate is the one that counts.
    [Theory]
    [InlineData(false, true, ServerCheckResult.WrongRoot)]
    [InlineData(true, false, ServerCheckResult.Ok)]
    public async Task Redirect_JudgesThePortal_NotWhereItSends(bool portalTrusted, bool targetTrusted, ServerCheckResult expected)
    {
        using var trusted = TestCerts.Root("Trusted Root");
        using var other = TestCerts.Root("Other Root");
        using var portalCert = TestCerts.Issue(portalTrusted ? trusted : other, "portal", isCa: false);
        using var targetCert = TestCerts.Issue(targetTrusted ? trusted : other, "sso", isCa: false);
        await using var target = new TlsServer(targetCert, "HTTP/1.1 200 OK\r\n");
        await using var portal = new TlsServer(portalCert, $"HTTP/1.1 302 Found\r\nLocation: {target.Url}\r\n");
        using var publicRoot = X509CertificateLoader.LoadCertificate(trusted.RawData);

        var (result, _) = await ServerCheck.CheckAsync(portal.Url, [publicRoot], TestContext.Current.CancellationToken);

        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task NoRedirect_TrustedChain_Ok()
    {
        using var trusted = TestCerts.Root("Trusted Root");
        using var portalCert = TestCerts.Issue(trusted, "portal", isCa: false);
        await using var portal = new TlsServer(portalCert, "HTTP/1.1 200 OK\r\n");
        using var publicRoot = X509CertificateLoader.LoadCertificate(trusted.RawData);

        var (result, detail) = await ServerCheck.CheckAsync(portal.Url, [publicRoot], TestContext.Current.CancellationToken);

        Assert.Equal((ServerCheckResult.Ok, ServerCheck.OkDetail), (result, detail));
    }

    [Fact]
    public void Detail_WrongRoot_SaysEveryCardIsRefused() =>
        Assert.Equal(
            "This server's certificate does not come from Let's Encrypt (ISRG Root X1) or Sectigo (USERTrust ECC); every box will refuse every card.",
            ServerCheck.WrongRootDetail);

    [Fact]
    [Trait("live", "github")]
    public async Task Live_GitHub_EndsAtAnEmbeddedRoot()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("PBI_LIVE_GITHUB") == "1", "set PBI_LIVE_GITHUB=1 to run");

        var (result, detail) = await ServerCheck.CheckAsync("https://github.com", TestContext.Current.CancellationToken);

        Assert.Equal(ServerCheckResult.Ok, result);
        Assert.Equal("The server answered, and its certificate comes from a root every box trusts.", detail);
    }
}
