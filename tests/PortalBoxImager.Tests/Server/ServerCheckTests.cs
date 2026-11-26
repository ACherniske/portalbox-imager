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
