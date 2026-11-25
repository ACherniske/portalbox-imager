using System.Security.Cryptography;
using PortalBoxImager.Core.Bundles;

namespace PortalBoxImager.Core.Releases;

/// <summary>
/// Which releases a run may use, and their files: online from GitHub, or from the cache when GitHub
/// cannot be reached. A release enters the cache only after its bundle checks out.
/// </summary>
public sealed class ReleaseCatalog(GitHubClient gh, ReleaseCache cache)
{
    // Share of the Get progress bar each download takes; the firmware image is ~20x the bundle.
    private const double FirmwareShare = 0.9;
    private const double BundleShare = 0.08;

    /// <summary>
    /// Tags for the Firmware list, newest first. With <paramref name="updatesOn"/> only the latest is offered
    /// (the box's first update check would replace an older one anyway). Offline falls back to the cache;
    /// NotFound, RateLimited and other GitHub failures propagate.
    /// </summary>
    public async Task<CatalogResult> ListAsync(RepoRef repo, string? token, bool updatesOn, CancellationToken ct)
    {
        IReadOnlyList<string> tags;
        bool fromCache;
        try
        {
            var releases = await gh.ListReleasesAsync(repo, token, ct).ConfigureAwait(false);
            tags = [.. releases.Select(r => r.Tag)];
            fromCache = false;
        }
        catch (GitHubException e) when (e.Kind == GitHubFailure.Offline)
        {
            tags = cache.Tags(repo);
            fromCache = true;
        }

        if (updatesOn)
            tags = [.. tags.Take(1)];
        var notice = (tags.Count, fromCache) switch
        {
            (0, true) => $"Cannot reach GitHub, and no releases of {repo} are downloaded yet. Check the internet connection.",
            (0, false) => $"No usable releases in {repo}.",
            (_, true) => "Offline: showing releases already downloaded.",
            _ => null,
        };
        return new CatalogResult(tags, fromCache, notice);
    }

    /// <summary>
    /// The four files of a release: from the cache, or downloaded (firmware, bundle, pins.py, settings.py),
    /// the bundle checked by <see cref="Bundle.Read"/>, then cached if the disk allows. Progress runs 0 to 1.
    /// </summary>
    public async Task<ReleaseFiles> GetAsync(
        RepoRef repo, string tag, string? token, IProgress<double>? progress, CancellationToken ct)
    {
        if (cache.TryGet(repo, tag) is { } cached)
        {
            progress?.Report(1.0);
            return cached;
        }

        var releases = await gh.ListReleasesAsync(repo, token, ct).ConfigureAwait(false);
        var release = releases.FirstOrDefault(r => string.Equals(r.Tag, tag, StringComparison.Ordinal))
            ?? throw GitHubException.ReleaseMissing(repo, tag);

        var firmware = await gh.DownloadAssetAsync(
            repo, release.Firmware.Id, token, Scaled(progress, 0, FirmwareShare), ct).ConfigureAwait(false);
        CheckAsPublished(firmware, release.Firmware, ReleaseAssets.Firmware, tag);
        var bundleBytes = await gh.DownloadAssetAsync(
            repo, release.Bundle.Id, token, Scaled(progress, FirmwareShare, BundleShare), ct).ConfigureAwait(false);
        CheckAsPublished(bundleBytes, release.Bundle, ReleaseAssets.Bundle, tag);
        var bundle = Bundle.Read(bundleBytes);
        var pins = await gh.GetFileAsync(repo, ReleaseAssets.PinsPath, tag, token, ct).ConfigureAwait(false);
        var settings = await gh.GetFileAsync(repo, ReleaseAssets.SettingsPath, tag, token, ct).ConfigureAwait(false);

        var files = new ReleaseFiles(tag, firmware, bundle, pins, settings);
        try
        {
            cache.Put(repo, files, release.Published);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: the files are downloaded and checked, so the run goes on. Without the
            // "complete" marker the half-written folder counts as not cached and is replaced next time.
        }
        progress?.Report(1.0);
        return files;
    }

    // A cut-short or altered download must never be cached and flashed: check the size GitHub
    // published, and its SHA-256 when GitHub gives one.
    private static void CheckAsPublished(byte[] bytes, ReleaseAsset published, string file, string tag)
    {
        if (bytes.Length != published.Size
            || (published.Sha256 is { } sha
                && !string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), sha, StringComparison.Ordinal)))
            throw GitHubException.NotAsPublished(file, tag);
    }

    private static IProgress<double>? Scaled(IProgress<double>? progress, double start, double share) =>
        progress is null ? null : new ScaledProgress(progress, start, share);

    private sealed class ScaledProgress(IProgress<double> inner, double start, double share) : IProgress<double>
    {
        public void Report(double value) => inner.Report(start + share * value);
    }
}
