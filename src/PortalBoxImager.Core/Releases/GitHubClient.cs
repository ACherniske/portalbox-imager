using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PortalBoxImager.Core.Releases;

/// <summary>
/// The few GitHub REST calls the tool makes: list releases, download an asset, read a repo file at a tag.
/// Every failure comes out as a <see cref="GitHubException"/>; cancelling through the token is not a failure
/// and comes out as <see cref="OperationCanceledException"/>.
/// </summary>
public sealed class GitHubClient(HttpClient http)
{
    private const string Api = "https://api.github.com";
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Releases a run may use: not drafts, not prereleases, carrying both assets; newest first.</summary>
    public async Task<IReadOnlyList<ReleaseInfo>> ListReleasesAsync(RepoRef repo, string? token, CancellationToken ct)
    {
        // One page of 100 covers years of releases; older ones beyond that are not offered.
        var body = await SendAsync(
            $"{Api}/repos/{repo.Owner}/{repo.Name}/releases?per_page=100", "application/vnd.github+json",
            token, () => GitHubException.NotFound(repo), null, ct).ConfigureAwait(false);
        return ParseReleases(body);
    }

    /// <summary>One release asset's bytes, reporting progress from 0 to 1 when GitHub gives the size.</summary>
    public Task<byte[]> DownloadAssetAsync(
        RepoRef repo, long assetId, string? token, IProgress<double>? progress, CancellationToken ct) =>
        SendAsync(
            $"{Api}/repos/{repo.Owner}/{repo.Name}/releases/assets/{assetId.ToString(CultureInfo.InvariantCulture)}",
            "application/octet-stream", token, () => GitHubException.NotFound(repo), progress, ct);

    /// <summary>A repo file's text at a tag, exactly as stored (UTF-8; a leading BOM is kept).</summary>
    public async Task<string> GetFileAsync(RepoRef repo, string path, string tag, string? token, CancellationToken ct)
    {
        var escapedPath = string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
        var body = await SendAsync(
            $"{Api}/repos/{repo.Owner}/{repo.Name}/contents/{escapedPath}?ref={Uri.EscapeDataString(tag)}",
            "application/vnd.github.raw", token, () => GitHubException.FileMissing(repo, path, tag), null, ct)
            .ConfigureAwait(false);
        return Utf8.GetString(body);
    }

    private async Task<byte[]> SendAsync(
        string url, string accept, string? token, Func<GitHubException> notFound,
        IProgress<double>? progress, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("PortalBoxImager", null));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        var trimmed = token?.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            // Visible ASCII only: anything else would be refused as a header or split it.
            if (trimmed.Any(c => c is < '!' or > '~'))
                throw GitHubException.BadToken();
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", trimmed);
        }

        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw Failure(response, notFound);
            return await ReadAllAsync(response.Content, progress, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            throw GitHubException.Offline(e);
        }
        catch (IOException e)
        {
            throw GitHubException.Offline(e);
        }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested)
        {
            // HttpClient's own timeout, not the caller cancelling.
            throw GitHubException.Offline(e);
        }
    }

    private static GitHubException Failure(HttpResponseMessage response, Func<GitHubException> notFound)
    {
        var code = (int)response.StatusCode;
        if (response.StatusCode == HttpStatusCode.NotFound)
            return notFound();
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            return GitHubException.BadToken();
        var exhausted = Header(response, "x-ratelimit-remaining") == "0";
        if (response.StatusCode == HttpStatusCode.TooManyRequests
            || (response.StatusCode == HttpStatusCode.Forbidden && exhausted))
        {
            DateTimeOffset? reset = exhausted
                && long.TryParse(Header(response, "x-ratelimit-reset"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
                ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                : null;
            return GitHubException.RateLimited(reset);
        }
        return GitHubException.Status(code);
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault()?.Trim() : null;

    private static async Task<byte[]> ReadAllAsync(HttpContent content, IProgress<double>? progress, CancellationToken ct)
    {
        var length = content.Headers.ContentLength;
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var buffer = length is > 0 and <= int.MaxValue ? new MemoryStream((int)length.Value) : new MemoryStream();
        var chunk = new byte[64 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (length > 0 && buffer.Length < length)
                progress?.Report((double)buffer.Length / length.Value);
        }
        progress?.Report(1.0);
        return buffer.ToArray();
    }

    private static List<ReleaseInfo> ParseReleases(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var releases = new List<ReleaseInfo>();
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean())
                    continue;
                ReleaseAsset? firmware = null, bundle = null;
                foreach (var asset in r.GetProperty("assets").EnumerateArray())
                {
                    var name = asset.GetProperty("name").GetString();
                    if (name == ReleaseAssets.Firmware)
                        firmware = Asset(asset);
                    else if (name == ReleaseAssets.Bundle)
                        bundle = Asset(asset);
                }
                var tag = r.GetProperty("tag_name").GetString()
                    ?? throw new InvalidOperationException("tag_name is null");
                var published = r.GetProperty("published_at");
                if (firmware is null || bundle is null || published.ValueKind == JsonValueKind.Null)
                    continue;
                releases.Add(new ReleaseInfo(
                    tag,
                    DateTimeOffset.Parse(published.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                    firmware,
                    bundle));
            }
            return [.. releases.OrderByDescending(r => r.Published)];
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException
                                       or FormatException)
        {
            throw GitHubException.Unreadable(e);
        }
    }

    // GitHub gives "digest": "sha256:<hex>" on newer assets, null or absent on older ones.
    private static ReleaseAsset Asset(JsonElement asset)
    {
        const string prefix = "sha256:";
        var digest = asset.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
        var sha256 = digest is not null && digest.StartsWith(prefix, StringComparison.Ordinal)
            ? digest[prefix.Length..].ToLowerInvariant()
            : null;
        return new ReleaseAsset(asset.GetProperty("id").GetInt64(), asset.GetProperty("size").GetInt64(), sha256);
    }
}
