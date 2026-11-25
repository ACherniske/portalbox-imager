using System.Net;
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

    public FakeGitHub()
    {
        Handler = new FakeHttpHandler(Answer);
        Client = new GitHubClient(new HttpClient(Handler));
    }

    public static RepoRef Repo { get; } = new("o", "r");

    public FakeHttpHandler Handler { get; }

    public GitHubClient Client { get; }

    public string ReleasesJson { get; set; } = Fixture.Text("releases.json");

    public byte[] Firmware { get; set; } = Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7)).ToArray();

    public byte[] Bundle { get; set; } = Fixture.Bytes("v0.2.0", "portalbox.bundle");

    public string PinsPy { get; set; } = Fixture.Text("v0.2.0", "pins.py");

    public string SettingsPy { get; set; } = Fixture.Text("v0.2.0", "settings.py");

    public bool Offline { get; set; }

    /// <summary>URL paths (no query) that answer 404 even though the release has them.</summary>
    public HashSet<string> Missing { get; } = [];

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (Offline)
            throw new HttpRequestException("No such host is known.");
        if (Missing.Contains(request.RequestUri!.AbsolutePath))
            return FakeHttpHandler.Status(HttpStatusCode.NotFound);
        return request.RequestUri!.PathAndQuery switch
        {
            "/repos/o/r/releases?per_page=100" => FakeHttpHandler.Text(ReleasesJson),
            "/repos/o/r/releases/assets/781056226" => FakeHttpHandler.Bytes(Firmware),
            "/repos/o/r/releases/assets/781056225" => FakeHttpHandler.Bytes(Bundle),
            "/repos/o/r/contents/src/config/pins.py?ref=v0.2.0" => FakeHttpHandler.Text(PinsPy),
            "/repos/o/r/contents/src/config/settings.py?ref=v0.2.0" => FakeHttpHandler.Text(SettingsPy),
            _ => FakeHttpHandler.Status(HttpStatusCode.NotFound),
        };
    }

    /// <summary>One release entry in GitHub's shape, for lists built inside a test.</summary>
    public static string Release(
        string tag, string? published, bool draft = false, bool prerelease = false,
        long firmwareId = FirmwareId, long bundleId = BundleId, bool firmware = true, bool bundle = true)
    {
        var assets = new List<string>();
        if (firmware)
            assets.Add($$"""{"id":{{firmwareId}},"name":"portalbox-firmware-esp32s3.bin","size":10}""");
        if (bundle)
            assets.Add($$"""{"id":{{bundleId}},"name":"portalbox.bundle","size":10}""");
        var when = published is null ? "null" : $"\"{published}\"";
        return $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(prerelease ? "true" : "false")}},"published_at":{{when}},"assets":[{{string.Join(",", assets)}}]}""";
    }

    public static string List(params string[] releases) => "[" + string.Join(",", releases) + "]";
}
