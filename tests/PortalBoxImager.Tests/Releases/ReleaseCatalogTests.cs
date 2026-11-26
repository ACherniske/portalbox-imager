using System.Globalization;
using System.Net;
using PortalBoxImager.Core.Bundles;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Tests.Fakes;

namespace PortalBoxImager.Tests.Releases;

public sealed class ReleaseCatalogTests : IDisposable
{
    private static readonly RepoRef Repo = FakeGitHub.Repo;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string dir = Directory.CreateTempSubdirectory("pbi-catalog-").FullName;
    private readonly FakeGitHub github = new();
    private readonly ReleaseCache cache;
    private readonly ReleaseCatalog catalog;

    public ReleaseCatalogTests()
    {
        cache = new ReleaseCache(new AppPaths(Path.Combine(dir, "roaming"), Path.Combine(dir, "local")));
        catalog = new ReleaseCatalog(github.Client, cache);
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private static DateTimeOffset At(string iso) => DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture);

    private static string TwoGoodReleases => FakeGitHub.List(
        FakeGitHub.Release("v0.1.5", "2026-11-10T00:00:00Z"),
        FakeGitHub.Release("v0.2.0", "2026-11-23T01:14:21Z"));

    [Fact]
    public async Task Catalog_UpdatesOn_OffersLatestOnly()
    {
        github.ReleasesJson = TwoGoodReleases;

        var result = await catalog.ListAsync(Repo, null, updatesOn: true, Ct);

        Assert.Equal(new[] { "v0.2.0" }, result.Tags);
        Assert.False(result.FromCache);
        Assert.Null(result.Notice);
    }

    [Fact]
    public async Task Catalog_UpdatesOff_OffersAllNewestFirst()
    {
        github.ReleasesJson = TwoGoodReleases;

        var result = await catalog.ListAsync(Repo, null, updatesOn: false, Ct);

        Assert.Equal(new[] { "v0.2.0", "v0.1.5" }, result.Tags);
        Assert.False(result.FromCache);
        Assert.Null(result.Notice);
    }

    [Fact]
    public async Task Catalog_PassesTokenThrough()
    {
        await catalog.ListAsync(Repo, "ghp_example", updatesOn: false, Ct);

        Assert.Equal("Bearer ghp_example", Assert.Single(github.Handler.Requests).Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task Catalog_Offline_FallsBackToCache()
    {
        cache.Put(Repo, ReleaseCacheTests.Files("v0.1.5"), At("2026-11-10T00:00:00Z"));
        cache.Put(Repo, ReleaseCacheTests.Files("v0.2.0"), At("2026-11-23T01:14:21Z"));
        github.Offline = true;

        var result = await catalog.ListAsync(Repo, null, updatesOn: false, Ct);

        Assert.Equal(new[] { "v0.2.0", "v0.1.5" }, result.Tags);
        Assert.True(result.FromCache);
        Assert.Equal("Offline: showing releases already downloaded.", result.Notice);
    }

    [Fact]
    public async Task Catalog_Offline_UpdatesOn_CachedLatestOnly()
    {
        cache.Put(Repo, ReleaseCacheTests.Files("v0.1.5"), At("2026-11-10T00:00:00Z"));
        cache.Put(Repo, ReleaseCacheTests.Files("v0.2.0"), At("2026-11-23T01:14:21Z"));
        github.Offline = true;

        var result = await catalog.ListAsync(Repo, null, updatesOn: true, Ct);

        Assert.Equal(new[] { "v0.2.0" }, result.Tags);
        Assert.True(result.FromCache);
    }

    [Fact]
    public async Task Catalog_Offline_NothingCached_SaysSo()
    {
        github.Offline = true;

        var result = await catalog.ListAsync(Repo, null, updatesOn: false, Ct);

        Assert.Empty(result.Tags);
        Assert.True(result.FromCache);
        Assert.Equal("Cannot reach GitHub, and no releases of o/r are downloaded yet. Check the internet connection.", result.Notice);
    }

    [Fact]
    public async Task List_NoUsableReleases_SaysSo()
    {
        github.ReleasesJson = FakeGitHub.List(FakeGitHub.Release("v0.1.0", "2026-11-07T04:21:45Z", firmware: false, bundle: false));

        var result = await catalog.ListAsync(Repo, null, updatesOn: false, Ct);

        Assert.Empty(result.Tags);
        Assert.False(result.FromCache);
        Assert.Equal("No usable releases in o/r.", result.Notice);
    }

    [Fact]
    public async Task List_SkipsReleasesMissingAssets()
    {
        var result = await catalog.ListAsync(Repo, null, updatesOn: false, Ct);

        Assert.Equal(new[] { "v0.2.0" }, result.Tags);
    }

    [Fact]
    public async Task Catalog_Online_IgnoresCache()
    {
        cache.Put(Repo, ReleaseCacheTests.Files("v0.0.9"), At("2026-12-01T00:00:00Z"));

        var result = await catalog.ListAsync(Repo, null, updatesOn: false, Ct);

        Assert.Equal(new[] { "v0.2.0" }, result.Tags);
        Assert.False(result.FromCache);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, GitHubFailure.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests, GitHubFailure.RateLimited)]
    [InlineData(HttpStatusCode.ServiceUnavailable, GitHubFailure.Other)]
    public async Task Catalog_OtherFailures_Propagate(HttpStatusCode code, GitHubFailure kind)
    {
        cache.Put(Repo, ReleaseCacheTests.Files("v0.2.0"), At("2026-11-23T01:14:21Z"));
        var handler = new FakeHttpHandler(_ => FakeHttpHandler.Status(code));
        var failing = new ReleaseCatalog(new GitHubClient(new HttpClient(handler)), cache);

        var e = await Assert.ThrowsAsync<GitHubException>(() => failing.ListAsync(Repo, null, updatesOn: false, Ct));

        Assert.Equal(kind, e.Kind);
    }

    [Fact]
    public async Task Get_DownloadsAllFour_AndCachesThem()
    {
        var files = await catalog.GetAsync(Repo, "v0.2.0", "ghp_example", null, Ct);

        Assert.Equal("v0.2.0", files.Tag);
        Assert.Equal(github.Firmware, files.Firmware);
        Assert.Equal(github.Bundle, files.Bundle.Data.ToArray());
        Assert.Equal(github.PinsPy, files.PinsPy);
        Assert.Equal(github.SettingsPy, files.SettingsPy);
        Assert.All(github.Handler.Requests, r => Assert.Equal("Bearer ghp_example", r.Headers.Authorization!.ToString()));
        var cached = cache.TryGet(Repo, "v0.2.0");
        Assert.NotNull(cached);
        Assert.Equal(github.Firmware, cached.Firmware);
        Assert.Equal(new[] { "v0.2.0" }, cache.Tags(Repo));
    }

    [Fact]
    public async Task Get_CachesWithThePublishedTime()
    {
        github.ReleasesJson = TwoGoodReleases.Replace("v0.1.5", "v0.3.0").Replace("2026-11-10", "2026-12-01");
        // Just after v0.2.0's own time: earlier than "now" and than the newest release in the list.
        cache.Put(Repo, ReleaseCacheTests.Files("v0.2.5"), At("2026-11-23T02:00:00Z"));

        await catalog.GetAsync(Repo, "v0.2.0", null, null, Ct);

        Assert.Equal(new[] { "v0.2.5", "v0.2.0" }, cache.Tags(Repo));
    }

    [Fact]
    public async Task Get_SecondCall_UsesCacheWithoutHttp()
    {
        await catalog.GetAsync(Repo, "v0.2.0", null, null, Ct);
        var before = github.Handler.Requests.Count;
        github.Offline = true;

        var again = await new ReleaseCatalog(github.Client, cache).GetAsync(Repo, "v0.2.0", null, null, Ct);

        Assert.Equal(before, github.Handler.Requests.Count);
        Assert.Equal(github.Firmware, again.Firmware);
    }

    [Fact]
    public async Task Get_CacheWriteFails_StillReturnsTheCheckedFiles()
    {
        var tagDir = Path.Combine(dir, "local", "releases", "o", "r", "v0.2.0");
        Directory.CreateDirectory(tagDir);
        var firmwarePath = Path.Combine(tagDir, ReleaseAssets.Firmware);
        File.WriteAllBytes(firmwarePath, [1]);
        using var held = new FileStream(firmwarePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var files = await catalog.GetAsync(Repo, "v0.2.0", null, null, Ct);

        Assert.Equal(github.Firmware, files.Firmware);
        Assert.Equal(github.SettingsPy, files.SettingsPy);
        Assert.Null(cache.TryGet(Repo, "v0.2.0"));
        Assert.Empty(cache.Tags(Repo));
    }

    public static TheoryData<string, string> Mismatches => new()
    {
        { "firmware size", ReleaseAssets.Firmware },
        { "firmware digest", ReleaseAssets.Firmware },
        { "bundle size", ReleaseAssets.Bundle },
        { "bundle digest", ReleaseAssets.Bundle },
    };

    [Theory]
    [MemberData(nameof(Mismatches))]
    public async Task Get_DownloadNotAsPublished_RefusedAndNotCached(string what, string file)
    {
        var fw = github.Firmware;
        var bundle = github.Bundle;
        var zeros = "sha256:" + new string('0', 64);
        github.ReleasesJson = FakeGitHub.List(FakeGitHub.Release(
            "v0.2.0", "2026-11-23T01:14:21Z",
            firmwareSize: what == "firmware size" ? fw.Length - 1 : fw.Length,
            firmwareDigest: what == "firmware digest" ? zeros : FakeGitHub.Digest(fw),
            bundleSize: what == "bundle size" ? bundle.Length + 1 : bundle.Length,
            bundleDigest: what == "bundle digest" ? zeros : FakeGitHub.Digest(bundle)));

        var e = await Assert.ThrowsAsync<GitHubException>(() => catalog.GetAsync(Repo, "v0.2.0", null, null, Ct));

        Assert.Equal(GitHubFailure.Other, e.Kind);
        Assert.Equal($"The download of {file} for v0.2.0 did not match what GitHub published.", e.Message);
        Assert.Equal("Try again; if it keeps failing, check the network connection.", e.NextAction);
        Assert.Null(cache.TryGet(Repo, "v0.2.0"));
    }

    [Fact]
    public async Task Get_NoDigestPublished_SizeAloneAccepted()
    {
        github.ReleasesJson = FakeGitHub.List(FakeGitHub.Release(
            "v0.2.0", "2026-11-23T01:14:21Z", firmwareDigest: null, bundleDigest: null));

        var files = await catalog.GetAsync(Repo, "v0.2.0", null, null, Ct);

        Assert.Equal(github.Firmware, files.Firmware);
    }

    [Fact]
    public async Task Get_UppercaseDigest_Accepted()
    {
        github.ReleasesJson = FakeGitHub.List(FakeGitHub.Release(
            "v0.2.0", "2026-11-23T01:14:21Z",
            firmwareDigest: FakeGitHub.Digest(github.Firmware).ToUpperInvariant().Replace("SHA256:", "sha256:")));

        await catalog.GetAsync(Repo, "v0.2.0", null, null, Ct);

        Assert.NotNull(cache.TryGet(Repo, "v0.2.0"));
    }

    [Fact]
    public async Task Get_BadBundle_NotCached()
    {
        var bundle = (byte[])github.Bundle.Clone();
        bundle[^1] ^= 0x01;
        github.Bundle = bundle;

        await Assert.ThrowsAsync<BundleException>(() => catalog.GetAsync(Repo, "v0.2.0", null, null, Ct));

        Assert.Null(cache.TryGet(Repo, "v0.2.0"));
        Assert.Empty(cache.Tags(Repo));
    }

    [Fact]
    public async Task Get_MissingSettingsFile_NotCached()
    {
        github.Missing.Add("/repos/o/r/contents/src/config/settings.py");

        var e = await Assert.ThrowsAsync<GitHubException>(() => catalog.GetAsync(Repo, "v0.2.0", null, null, Ct));

        Assert.Equal("o/r has no src/config/settings.py at v0.2.0.", e.Message);
        Assert.Null(cache.TryGet(Repo, "v0.2.0"));
        Assert.Empty(cache.Tags(Repo));
    }

    [Theory]
    [InlineData("v0.1.0")]
    [InlineData("v0.2.0-rc1")]
    [InlineData("v0.3.0-beta1")]
    [InlineData("v9.9.9")]
    public async Task Get_TagNotOffered_SaysPickAnother(string tag)
    {
        var e = await Assert.ThrowsAsync<GitHubException>(() => catalog.GetAsync(Repo, tag, null, null, Ct));

        Assert.Equal(GitHubFailure.NotFound, e.Kind);
        Assert.Equal($"o/r has no usable release {tag}.", e.Message);
        Assert.Equal("Pick another release from the Firmware list.", e.NextAction);
        Assert.Empty(cache.Tags(Repo));
    }

    [Fact]
    public async Task Get_Offline_NotCached_IsOffline()
    {
        github.Offline = true;

        var e = await Assert.ThrowsAsync<GitHubException>(() => catalog.GetAsync(Repo, "v0.2.0", null, null, Ct));

        Assert.Equal(GitHubFailure.Offline, e.Kind);
    }

    [Fact]
    public async Task Get_ReportsRisingProgressEndingAtOne()
    {
        var progress = new RecordingProgress();

        await catalog.GetAsync(Repo, "v0.2.0", null, progress, Ct);

        Assert.True(progress.Values.Count >= 3, $"only {progress.Values.Count} progress reports");
        Assert.Equal(progress.Values.Order(), progress.Values);
        Assert.All(progress.Values, v => Assert.InRange(v, 0.0, 1.0));
        Assert.Equal(1.0, progress.Values[^1]);
    }

    [Fact]
    public async Task Get_FromCache_ReportsDone()
    {
        await catalog.GetAsync(Repo, "v0.2.0", null, null, Ct);
        var progress = new RecordingProgress();

        await catalog.GetAsync(Repo, "v0.2.0", null, progress, Ct);

        Assert.Equal(new[] { 1.0 }, progress.Values);
    }
}
