using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;

namespace PortalBoxImager.Tests.Releases;

/// <summary>
/// Talks to the real GitHub. Skipped unless <c>PBI_LIVE_GITHUB=1</c>, so the normal suite never needs
/// the network; run with that variable set and <c>--filter-trait "live=github"</c>.
/// </summary>
[Trait("live", "github")]
public sealed class LiveGitHubTests
{
    [Fact]
    public async Task Live_ListsAndCachesTheFirmwareRelease()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("PBI_LIVE_GITHUB") == "1", "set PBI_LIVE_GITHUB=1 to run");
        var ct = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("pbi-live-").FullName;
        try
        {
            using var http = new HttpClient();
            var cache = new ReleaseCache(new AppPaths(Path.Combine(dir, "roaming"), Path.Combine(dir, "local")));
            var catalog = new ReleaseCatalog(new GitHubClient(http), cache);

            var list = await catalog.ListAsync(RepoRef.Default, null, updatesOn: false, ct);
            Assert.Contains("v0.2.0", list.Tags);
            Assert.False(list.FromCache);

            var files = await catalog.GetAsync(RepoRef.Default, "v0.2.0", null, null, ct);
            Assert.Equal("v0.2.0", files.Bundle.Version);
            Assert.True(files.Firmware.Length > 1_000_000);
            Assert.Contains("=", files.PinsPy);
            Assert.Contains("=", files.SettingsPy);
            Assert.NotNull(cache.TryGet(RepoRef.Default, "v0.2.0"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
