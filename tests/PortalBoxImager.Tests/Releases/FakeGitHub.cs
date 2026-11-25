using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Tests.Fakes;

namespace PortalBoxImager.Tests.Releases;

/// <summary>
/// GitHub as the tests see it: repo <c>o/r</c> with the fixture release list, v0.2.0's real bundle and
/// settings files, and a made-up firmware image. Anything else is 404. Set <see cref="Offline"/> to make
/// every request fail the way a missing network does.
/// </summary>
public sealed class FakeGitHub
{
    public const long FirmwareId = 781056226;
    public const long BundleId = 781056225;

    /// <summary>Marks a digest argument of <see cref="Release"/> as "the digest of the default bytes".</summary>
    public const string DefaultDigest = "default";

    private static readonly byte[] DefaultFirmware = Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7)).ToArray();
    private static readonly byte[] DefaultBundle = Fixture.Bytes("v0.2.0", "portalbox.bundle");

    public FakeGitHub()
    {
        Handler = new FakeHttpHandler(Answer);
        Client = new GitHubClient(new HttpClient(Handler));
    }

    public static RepoRef Repo { get; } = new("o", "r");

    public FakeHttpHandler Handler { get; }

    public GitHubClient Client { get; }

    /// <summary>
    /// The release list served. Null (the default) serves the fixture with v0.2.0's sizes and digests
    /// computed from <see cref="Firmware"/> and <see cref="Bundle"/> as they are at request time.
    /// </summary>
    public string? ReleasesJson { get; set; }

    public byte[] Firmware { get; set; } = (byte[])DefaultFirmware.Clone();

    public byte[] Bundle { get; set; } = (byte[])DefaultBundle.Clone();

    public string PinsPy { get; set; } = Fixture.Text("v0.2.0", "pins.py");

    public string SettingsPy { get; set; } = Fixture.Text("v0.2.0", "settings.py");

    public bool Offline { get; set; }

    /// <summary>URL paths (no query) that answer 404 even though the release has them.</summary>
    public HashSet<string> Missing { get; } = [];

    public static string Digest(byte[] bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (Offline)
            throw new HttpRequestException("No such host is known.");
        if (Missing.Contains(request.RequestUri!.AbsolutePath))
            return FakeHttpHandler.Status(HttpStatusCode.NotFound);
        return request.RequestUri!.PathAndQuery switch
        {
            "/repos/o/r/releases?per_page=100" => FakeHttpHandler.Text(ReleasesJson ?? FixtureMatchingBytes()),
            "/repos/o/r/releases/assets/781056226" => FakeHttpHandler.Bytes(Firmware),
            "/repos/o/r/releases/assets/781056225" => FakeHttpHandler.Bytes(Bundle),
            "/repos/o/r/contents/src/config/pins.py?ref=v0.2.0" => FakeHttpHandler.Text(PinsPy),
            "/repos/o/r/contents/src/config/settings.py?ref=v0.2.0" => FakeHttpHandler.Text(SettingsPy),
            _ => FakeHttpHandler.Status(HttpStatusCode.NotFound),
        };
    }

    private string FixtureMatchingBytes()
    {
        var list = JsonNode.Parse(Fixture.Text("releases.json"))!.AsArray();
        foreach (var asset in list.Where(r => (string)r!["tag_name"]! == "v0.2.0").SelectMany(r => r!["assets"]!.AsArray()))
        {
            var bytes = (string)asset!["name"]! == ReleaseAssets.Firmware ? Firmware : Bundle;
            asset["size"] = bytes.Length;
            asset["digest"] = Digest(bytes);
        }
        return list.ToJsonString();
    }

    /// <summary>
    /// One release entry in GitHub's shape, for lists built inside a test. Sizes and digests default to
    /// those of the default firmware and bundle; pass a null digest for an asset GitHub has none for.
    /// </summary>
    public static string Release(
        string tag, string? published, bool draft = false, bool prerelease = false,
        long firmwareId = FirmwareId, long bundleId = BundleId, bool firmware = true, bool bundle = true,
        long? firmwareSize = null, long? bundleSize = null,
        string? firmwareDigest = DefaultDigest, string? bundleDigest = DefaultDigest)
    {
        static string Asset(long id, string name, long size, string? digest) =>
            new JsonObject { ["id"] = id, ["name"] = name, ["size"] = size, ["digest"] = digest }.ToJsonString();

        var assets = new List<string>();
        if (firmware)
            assets.Add(Asset(firmwareId, ReleaseAssets.Firmware, firmwareSize ?? DefaultFirmware.Length,
                firmwareDigest == DefaultDigest ? Digest(DefaultFirmware) : firmwareDigest));
        if (bundle)
            assets.Add(Asset(bundleId, ReleaseAssets.Bundle, bundleSize ?? DefaultBundle.Length,
                bundleDigest == DefaultDigest ? Digest(DefaultBundle) : bundleDigest));
        var when = published is null ? "null" : $"\"{published}\"";
        return $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(prerelease ? "true" : "false")}},"published_at":{{when}},"assets":[{{string.Join(",", assets)}}]}""";
    }

    public static string List(params string[] releases) => "[" + string.Join(",", releases) + "]";
}
