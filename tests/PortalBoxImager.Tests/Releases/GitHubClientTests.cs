using System.Globalization;
using System.Net;
using System.Text;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Tests.Fakes;

namespace PortalBoxImager.Tests.Releases;

public sealed class GitHubClientTests
{
    private static readonly RepoRef Repo = FakeGitHub.Repo;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (GitHubClient Client, FakeHttpHandler Handler) Answering(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new FakeHttpHandler(respond);
        return (new GitHubClient(new HttpClient(handler)), handler);
    }

    private static (GitHubClient Client, FakeHttpHandler Handler) Listing(string json) =>
        Answering(_ => FakeHttpHandler.Text(json));

    private static async Task<GitHubException> ListFails(HttpResponseMessage response)
    {
        var (client, _) = Answering(_ => response);
        return await Assert.ThrowsAsync<GitHubException>(() => client.ListReleasesAsync(Repo, null, Ct));
    }

    [Fact]
    public async Task List_SkipsDraftsPrereleasesAndMissingAssets()
    {
        var (client, _) = Listing(Fixture.Text("releases.json"));

        var releases = await client.ListReleasesAsync(Repo, null, Ct);

        var only = Assert.Single(releases);
        Assert.Equal(
            new ReleaseInfo(
                "v0.2.0",
                DateTimeOffset.Parse("2026-11-23T01:14:21Z", CultureInfo.InvariantCulture),
                new ReleaseAsset(781056226, 1786592, "4a8f3d1dec6a31612746b1d26405f16f6483c312da67b3959d137218a44edbd7"),
                new ReleaseAsset(781056225, 88352, "9f32d463650e4c8674eb38aa26917f16bf7c100c79ba3ac9544f20110baaf124")),
            only);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("md5:0123", null)]
    [InlineData("sha256:ABCDEF", "abcdef")]
    public async Task List_DigestOnlyWhenSha256(string? digest, string? expected)
    {
        var (client, _) = Listing(FakeGitHub.List(
            FakeGitHub.Release("v9", "2026-11-24T00:00:00Z", firmwareSize: 5, bundleSize: 6, firmwareDigest: digest, bundleDigest: digest)));

        var only = Assert.Single(await client.ListReleasesAsync(Repo, null, Ct));

        Assert.Equal(new ReleaseAsset(FakeGitHub.FirmwareId, 5, expected), only.Firmware);
        Assert.Equal(new ReleaseAsset(FakeGitHub.BundleId, 6, expected), only.Bundle);
    }

    [Fact]
    public async Task List_DigestFieldAbsentOrNotText_IsNull()
    {
        var (client, _) = Listing("""[{"tag_name":"v9","draft":false,"prerelease":false,"published_at":"2026-11-24T00:00:00Z","assets":[{"id":1,"name":"portalbox-firmware-esp32s3.bin","size":3},{"id":2,"name":"portalbox.bundle","size":4,"digest":5}]}]""");

        var only = Assert.Single(await client.ListReleasesAsync(Repo, null, Ct));

        Assert.Equal((new ReleaseAsset(1, 3, null), new ReleaseAsset(2, 4, null)), (only.Firmware, only.Bundle));
    }

    [Fact]
    public async Task List_DraftWithPublishedDate_Skipped()
    {
        var (client, _) = Listing(FakeGitHub.List(FakeGitHub.Release("v9", "2026-11-24T00:00:00Z", draft: true)));

        Assert.Empty(await client.ListReleasesAsync(Repo, null, Ct));
    }

    [Fact]
    public async Task List_NoPublishedDate_Skipped()
    {
        var (client, _) = Listing(FakeGitHub.List(FakeGitHub.Release("v9", null)));

        Assert.Empty(await client.ListReleasesAsync(Repo, null, Ct));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task List_OneAssetMissing_Skipped(bool firmware, bool bundle)
    {
        var (client, _) = Listing(FakeGitHub.List(
            FakeGitHub.Release("v9", "2026-11-24T00:00:00Z", firmware: firmware, bundle: bundle)));

        Assert.Empty(await client.ListReleasesAsync(Repo, null, Ct));
    }

    [Fact]
    public async Task List_AssetIdsComeFromTheMatchingNames()
    {
        var (client, _) = Listing(FakeGitHub.List(
            FakeGitHub.Release("v9", "2026-11-24T00:00:00Z", firmwareId: 11, bundleId: 22)));

        var only = Assert.Single(await client.ListReleasesAsync(Repo, null, Ct));
        Assert.Equal((11L, 22L), (only.Firmware.Id, only.Bundle.Id));
    }

    [Fact]
    public async Task List_NewestPublishedFirst()
    {
        var (client, _) = Listing(FakeGitHub.List(
            FakeGitHub.Release("v1", "2026-01-01T00:00:00Z"),
            FakeGitHub.Release("v3", "2026-03-01T00:00:00Z"),
            FakeGitHub.Release("v2", "2026-02-01T00:00:00Z")));

        var releases = await client.ListReleasesAsync(Repo, null, Ct);

        Assert.Equal(["v3", "v2", "v1"], releases.Select(r => r.Tag));
    }

    [Fact]
    public async Task List_SendsGitHubHeaders()
    {
        var (client, handler) = Listing("[]");

        await client.ListReleasesAsync(Repo, null, Ct);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.github.com/repos/o/r/releases?per_page=100", request.RequestUri!.AbsoluteUri);
        Assert.Equal("PortalBoxImager", request.Headers.UserAgent.ToString());
        Assert.Equal("application/vnd.github+json", request.Headers.Accept.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task List_NoToken_NoAuthorization(string? token)
    {
        var (client, handler) = Listing("[]");

        await client.ListReleasesAsync(Repo, token, Ct);

        Assert.Null(Assert.Single(handler.Requests).Headers.Authorization);
    }

    [Fact]
    public async Task List_SendsBearerTokenOnlyWhenSet()
    {
        var (client, handler) = Listing("[]");

        await client.ListReleasesAsync(Repo, " ghp_example ", Ct);

        Assert.Equal("Bearer ghp_example", Assert.Single(handler.Requests).Headers.Authorization!.ToString());
    }

    [Theory]
    [InlineData("ghp_exa\nmple")]
    [InlineData("ghp exa")]
    [InlineData("ghp_é")]
    public async Task List_TokenWithBadCharacters_SaysCheckToken(string token)
    {
        var (client, handler) = Listing("[]");

        var e = await Assert.ThrowsAsync<GitHubException>(() => client.ListReleasesAsync(Repo, token, Ct));

        Assert.Equal(GitHubFailure.Other, e.Kind);
        Assert.Equal("GitHub refused the location's token.", e.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task List_NotFound_SaysCheckRepositoryOrToken()
    {
        var e = await ListFails(FakeHttpHandler.Status(HttpStatusCode.NotFound));

        Assert.Equal(GitHubFailure.NotFound, e.Kind);
        Assert.Equal("GitHub has no repository o/r, or it is private.", e.Message);
        Assert.Equal("Check the repository name and token in the location's Updates tab.", e.NextAction);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task List_RateLimited_CarriesResetTime(HttpStatusCode code)
    {
        var e = await ListFails(FakeHttpHandler.Status(code,
            ("x-ratelimit-remaining", "0"), ("x-ratelimit-reset", "1795400000")));

        var reset = DateTimeOffset.FromUnixTimeSeconds(1795400000);
        Assert.Equal(GitHubFailure.RateLimited, e.Kind);
        Assert.Equal(reset, e.ResetAt);
        Assert.Equal($"GitHub asked us to wait until {reset.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)}.", e.Message);
        Assert.Equal("Try again after that time, or add a token to the location.", e.NextAction);
    }

    [Fact]
    public async Task List_TooManyRequestsWithoutHeaders_IsRateLimitedWithoutTime()
    {
        var e = await ListFails(FakeHttpHandler.Status(HttpStatusCode.TooManyRequests));

        Assert.Equal(GitHubFailure.RateLimited, e.Kind);
        Assert.Null(e.ResetAt);
        Assert.Equal("GitHub asked us to wait a few minutes.", e.Message);
    }

    [Fact]
    public async Task List_ForbiddenWithRequestsLeft_IsNotRateLimit()
    {
        var e = await ListFails(FakeHttpHandler.Status(HttpStatusCode.Forbidden,
            ("x-ratelimit-remaining", "12"), ("x-ratelimit-reset", "1795400000")));

        Assert.Equal(GitHubFailure.Other, e.Kind);
        Assert.Equal("GitHub answered with an error (HTTP 403).", e.Message);
    }

    [Fact]
    public async Task List_Unauthorized_SaysCheckToken()
    {
        var e = await ListFails(FakeHttpHandler.Status(HttpStatusCode.Unauthorized));

        Assert.Equal(GitHubFailure.Other, e.Kind);
        Assert.Equal("GitHub refused the location's token.", e.Message);
        Assert.Equal("Check the token in the location's Updates tab.", e.NextAction);
    }

    [Fact]
    public async Task List_ServerError_NamesStatus()
    {
        var e = await ListFails(FakeHttpHandler.Status(HttpStatusCode.ServiceUnavailable));

        Assert.Equal(GitHubFailure.Other, e.Kind);
        Assert.Equal("GitHub answered with an error (HTTP 503).", e.Message);
    }

    [Fact]
    public async Task List_NoNetwork_IsOffline()
    {
        var (client, _) = Answering(_ => throw new HttpRequestException("No such host is known."));

        var e = await Assert.ThrowsAsync<GitHubException>(() => client.ListReleasesAsync(Repo, null, Ct));

        Assert.Equal(GitHubFailure.Offline, e.Kind);
        Assert.Equal("Cannot reach GitHub.", e.Message);
        Assert.Equal("Check the internet connection; cached releases still work.", e.NextAction);
        Assert.IsType<HttpRequestException>(e.InnerException);
    }

    [Fact]
    public async Task List_Timeout_IsOffline()
    {
        var (client, _) = Answering(_ => throw new TaskCanceledException("timed out"));

        var e = await Assert.ThrowsAsync<GitHubException>(() => client.ListReleasesAsync(Repo, null, Ct));

        Assert.Equal(GitHubFailure.Offline, e.Kind);
    }

    [Fact]
    public async Task List_Cancelled_IsNotAFailure()
    {
        var (client, _) = Listing("[]");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ListReleasesAsync(Repo, null, cts.Token));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[{\"tag_name\":5}]")]
    [InlineData("BAD DATE")]
    public async Task List_UnreadableReply_SaysSo(string json)
    {
        if (json == "BAD DATE")
            json = FakeGitHub.List(FakeGitHub.Release("v1", "yesterday"));
        var (client, _) = Listing(json);

        var e = await Assert.ThrowsAsync<GitHubException>(() => client.ListReleasesAsync(Repo, null, Ct));

        Assert.Equal(GitHubFailure.Other, e.Kind);
        Assert.Equal("GitHub sent a reply we could not read.", e.Message);
    }

    [Fact]
    public async Task Download_AsksForBytesAndReportsProgress()
    {
        var body = Enumerable.Range(0, 300_000).Select(i => (byte)i).ToArray();
        var (client, handler) = Answering(_ => FakeHttpHandler.Bytes(body));
        var progress = new RecordingProgress();

        var bytes = await client.DownloadAssetAsync(Repo, 42, "ghp_example", progress, Ct);

        Assert.Equal(body, bytes);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.github.com/repos/o/r/releases/assets/42", request.RequestUri!.AbsoluteUri);
        Assert.Equal("application/octet-stream", request.Headers.Accept.ToString());
        Assert.Equal("Bearer ghp_example", request.Headers.Authorization!.ToString());
        Assert.Equal("PortalBoxImager", request.Headers.UserAgent.ToString());
        Assert.True(progress.Values.Count >= 3, $"only {progress.Values.Count} progress reports");
        Assert.Equal(progress.Values.Order(), progress.Values);
        Assert.Equal(progress.Values.Count, progress.Values.Distinct().Count());
        Assert.InRange(progress.Values[0], 0.0, 0.5);
        Assert.Equal(1.0, progress.Values[^1]);
    }

    [Fact]
    public async Task Download_NotFound_SaysCheckRepositoryOrToken()
    {
        var (client, _) = Answering(_ => FakeHttpHandler.Status(HttpStatusCode.NotFound));

        var e = await Assert.ThrowsAsync<GitHubException>(() => client.DownloadAssetAsync(Repo, 42, null, null, Ct));

        Assert.Equal(GitHubFailure.NotFound, e.Kind);
        Assert.Equal("GitHub has no repository o/r, or it is private.", e.Message);
    }

    [Fact]
    public async Task GetFile_AsksForRawFileAtTag_TextExact()
    {
        var text = "# pins\r\nLED = 5  # café\n" + (char)0xFEFF + "X = 1\n";
        var (client, handler) = Answering(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent(new UTF8Encoding(false).GetBytes(text)) });

        var got = await client.GetFileAsync(Repo, "config/pins.py", "v0.2.0", "ghp_example", Ct);

        Assert.Equal(text, got);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.github.com/repos/o/r/contents/config/pins.py?ref=v0.2.0", request.RequestUri!.AbsoluteUri);
        Assert.Equal("application/vnd.github.raw", request.Headers.Accept.ToString());
        Assert.Equal("Bearer ghp_example", request.Headers.Authorization!.ToString());
        Assert.Equal("PortalBoxImager", request.Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task GetFile_EscapesTagAndPathParts()
    {
        var (client, handler) = Answering(_ => FakeHttpHandler.Text(""));

        // '#' and '?' would end the path if sent raw; Uri itself only fixes spaces.
        await client.GetFileAsync(Repo, "config/my pins#1?.py", "release/1 0&x", null, Ct);

        Assert.Equal("/repos/o/r/contents/config/my%20pins%231%3F.py?ref=release%2F1%200%26x",
            Assert.Single(handler.Requests).RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task GetFile_NotFound_NamesFileAndTag()
    {
        var (client, _) = Answering(_ => FakeHttpHandler.Status(HttpStatusCode.NotFound));

        var e = await Assert.ThrowsAsync<GitHubException>(() => client.GetFileAsync(Repo, "config/pins.py", "v0.2.0", null, Ct));

        Assert.Equal(GitHubFailure.NotFound, e.Kind);
        Assert.Equal("o/r has no config/pins.py at v0.2.0.", e.Message);
    }

    [Fact]
    public async Task GetFile_NoNetwork_IsOffline()
    {
        var (client, _) = Answering(_ => throw new HttpRequestException("No such host is known."));

        var e = await Assert.ThrowsAsync<GitHubException>(() => client.GetFileAsync(Repo, "config/pins.py", "v0.2.0", null, Ct));

        Assert.Equal(GitHubFailure.Offline, e.Kind);
    }
}
