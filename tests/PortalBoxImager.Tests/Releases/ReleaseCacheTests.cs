using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using PortalBoxImager.Core.Bundles;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;

namespace PortalBoxImager.Tests.Releases;

public sealed class ReleaseCacheTests : IDisposable
{
    private static readonly RepoRef Repo = FakeGitHub.Repo;
    private readonly string dir = Directory.CreateTempSubdirectory("pbi-releases-").FullName;
    private readonly AppPaths paths;
    private readonly ReleaseCache cache;

    public ReleaseCacheTests()
    {
        paths = new AppPaths(Path.Combine(dir, "roaming"), Path.Combine(dir, "local"));
        cache = new ReleaseCache(paths);
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private static DateTimeOffset At(string iso) => DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture);

    internal static ReleaseFiles Files(string tag = "v0.2.0") => new(
        tag,
        [0xE9, 0x00, 0x01, 0x02, 0xFF],
        Bundle.Read(Fixture.Bytes("v0.2.0", "portalbox.bundle")),
        "# pins\r\nLED = 5  # café\n" + (char)0xFEFF + "LAST = 1",
        Fixture.Text("v0.2.0", "settings.py"));

    private string TagDir(string folder) => Path.Combine(paths.Releases, "o", "r", folder);

    [Fact]
    public void Put_ThenTryGet_RoundTripsExactly()
    {
        var files = Files();
        cache.Put(Repo, files, At("2026-11-23T01:14:21Z"));

        var got = cache.TryGet(Repo, "v0.2.0");

        Assert.NotNull(got);
        Assert.Equal("v0.2.0", got.Tag);
        Assert.Equal(files.Firmware, got.Firmware);
        Assert.Equal(files.Bundle.Data.ToArray(), got.Bundle.Data.ToArray());
        Assert.Equal(files.PinsPy, got.PinsPy);
        Assert.Equal(files.SettingsPy, got.SettingsPy);
    }

    [Fact]
    public void Put_WritesThePlannedFiles()
    {
        var files = Files();
        cache.Put(Repo, files, At("2026-11-23T01:14:21Z"));

        var tagDir = TagDir("v0.2.0");
        Assert.Equal(files.Firmware, File.ReadAllBytes(Path.Combine(tagDir, "portalbox-firmware-esp32s3.bin")));
        Assert.Equal(files.Bundle.Data.ToArray(), File.ReadAllBytes(Path.Combine(tagDir, "portalbox.bundle")));
        Assert.Equal(new UTF8Encoding(false).GetBytes(files.PinsPy), File.ReadAllBytes(Path.Combine(tagDir, "pins.py")));
        Assert.Equal(new UTF8Encoding(false).GetBytes(files.SettingsPy), File.ReadAllBytes(Path.Combine(tagDir, "settings.py")));
        var complete = JsonNode.Parse(File.ReadAllText(Path.Combine(tagDir, "complete")))!.AsObject();
        Assert.Equal(At("2026-11-23T01:14:21Z"), DateTimeOffset.Parse((string)complete["published"]!, CultureInfo.InvariantCulture));
        Assert.Equal(
            ["complete", "pins.py", "portalbox-firmware-esp32s3.bin", "portalbox.bundle", "settings.py"],
            Directory.GetFiles(tagDir).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TryGet_NothingCached_IsNull() =>
        Assert.Null(cache.TryGet(Repo, "v0.2.0"));

    [Fact]
    public void TryGet_WithoutCompleteMarker_IsNull()
    {
        cache.Put(Repo, Files(), At("2026-11-23T01:14:21Z"));
        File.Delete(Path.Combine(TagDir("v0.2.0"), "complete"));

        Assert.Null(cache.TryGet(Repo, "v0.2.0"));
        Assert.Empty(cache.Tags(Repo));
    }

    [Theory]
    [InlineData("portalbox-firmware-esp32s3.bin")]
    [InlineData("portalbox.bundle")]
    [InlineData("pins.py")]
    [InlineData("settings.py")]
    public void TryGet_FileChangedOnDisk_IsNull(string name)
    {
        cache.Put(Repo, Files(), At("2026-11-23T01:14:21Z"));
        var path = Path.Combine(TagDir("v0.2.0"), name);
        var bytes = File.ReadAllBytes(path);
        bytes[^1] ^= 0x20;
        File.WriteAllBytes(path, bytes);

        Assert.Null(cache.TryGet(Repo, "v0.2.0"));
    }

    [Fact]
    public void TryGet_FileMissing_IsNull()
    {
        cache.Put(Repo, Files(), At("2026-11-23T01:14:21Z"));
        File.Delete(Path.Combine(TagDir("v0.2.0"), "settings.py"));

        Assert.Null(cache.TryGet(Repo, "v0.2.0"));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"published\":\"yesterday\"}")]
    public void DamagedMarker_IsNotCached(string marker)
    {
        cache.Put(Repo, Files(), At("2026-11-23T01:14:21Z"));
        File.WriteAllText(Path.Combine(TagDir("v0.2.0"), "complete"), marker);

        Assert.Null(cache.TryGet(Repo, "v0.2.0"));
        Assert.Empty(cache.Tags(Repo));
    }

    [Fact]
    public void Tags_NewestPublishedFirst()
    {
        cache.Put(Repo, Files("v1"), At("2026-01-01T00:00:00Z"));
        cache.Put(Repo, Files("v3"), At("2026-03-01T00:00:00Z"));
        cache.Put(Repo, Files("v2"), At("2026-02-01T00:00:00Z"));

        Assert.Equal(["v3", "v2", "v1"], cache.Tags(Repo));
    }

    [Fact]
    public void Tags_OnlyThisRepository()
    {
        cache.Put(Repo, Files("v1"), At("2026-01-01T00:00:00Z"));
        cache.Put(new RepoRef("o", "fork"), Files("v9"), At("2026-01-01T00:00:00Z"));

        Assert.Equal(["v1"], cache.Tags(Repo));
        Assert.Empty(cache.Tags(new RepoRef("someone", "else")));
        Assert.Null(cache.TryGet(Repo, "v9"));
    }

    [Fact]
    public void Put_Again_Replaces()
    {
        cache.Put(Repo, Files(), At("2026-11-23T01:14:21Z"));
        var newer = Files() with { Firmware = [1, 2, 3] };

        cache.Put(Repo, newer, At("2026-11-24T00:00:00Z"));

        Assert.Equal([1, 2, 3], cache.TryGet(Repo, "v0.2.0")!.Firmware);
    }

    [Fact]
    public void TagWithSlashOrColon_StaysInsideRepoFolder_AndRoundTrips()
    {
        cache.Put(Repo, Files("release/1.0:rc"), At("2026-11-23T01:14:21Z"));

        Assert.Equal(["release/1.0:rc"], cache.Tags(Repo));
        Assert.NotNull(cache.TryGet(Repo, "release/1.0:rc"));
        Assert.Single(Directory.GetDirectories(Path.Combine(paths.Releases, "o", "r")));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    public void UnsafeTag_Refused(string tag)
    {
        Assert.Throws<ArgumentException>(() => cache.Put(Repo, Files(tag), At("2026-11-23T01:14:21Z")));
        Assert.Throws<ArgumentException>(() => cache.TryGet(Repo, tag));
    }

    [Fact]
    public void Put_UsesTheFilesTagForTheFolder()
    {
        cache.Put(Repo, Files("v7"), At("2026-11-23T01:14:21Z"));

        Assert.True(Directory.Exists(TagDir("v7")));
    }
}
