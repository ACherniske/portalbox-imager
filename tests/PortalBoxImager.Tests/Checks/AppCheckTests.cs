using PortalBoxImager.Core.Checks;
using PortalBoxImager.Core.Deploy;
using PortalBoxImager.Tests.Runs;

namespace PortalBoxImager.Tests.Checks;

public sealed class AppCheckTests
{
    private static readonly IReadOnlyDictionary<string, string> Release = RunHarness.Release.Hashes;

    private static readonly string[] Mpys = [.. Release.Keys.Where(p => p.EndsWith(".mpy", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    private static Dictionary<string, string> SameAsRelease() => new(Release, StringComparer.Ordinal);

    private static AppCheckResult Check(Dictionary<string, string> files) =>
        AppCheck.Compare(new BoxInfo(files, 11014, "v0.2.0"), RunHarness.Release);

    [Fact]
    public void SameFiles_Matches()
    {
        var result = Check(SameAsRelease());

        Assert.Equal(("Matches v0.2.0", 0), (result.Summary("v0.2.0"), result.Differ.Count));
    }

    [Fact]
    public void TheBoxsOwnFiles_StillMatch()
    {
        var files = SameAsRelease();
        files["config/wifi_config.json"] = "1";
        files["config/pins.py"] = "2";
        files["ca-cert.pem"] = "3";

        Assert.Equal("Matches v0.2.0", Check(files).Summary("v0.2.0"));
    }

    [Fact]
    public void ChangedMissingAndStalePy_AllListed_CopiesThenDeletes()
    {
        var files = SameAsRelease();
        files[Mpys[0]] = "0000000000000000000000000000000000000000";
        files.Remove(Mpys[1]);
        var stale = Mpys[2][..^4] + ".py";
        files[stale] = "1";

        var result = Check(files);

        Assert.Equal([Mpys[0], Mpys[1], stale], result.Differ);
        Assert.Equal("3 files differ", result.Summary("v0.2.0"));
    }

    [Fact]
    public void ExtraAppFiles_ListedLast_InOrder()
    {
        // Modules left from an older release: Load App leaves them, but the box is not the release.
        var files = SameAsRelease();
        files["lib/z.py"] = "1";
        files["core/old.mpy"] = "2";
        files.Remove(Mpys[0]);

        var result = Check(files);

        Assert.Equal([Mpys[0], "core/old.mpy", "lib/z.py"], result.Differ);
        Assert.Equal("3 files differ", result.Summary("v0.2.0"));
    }

    [Fact]
    public void StalePy_ListedOnce()
    {
        var files = SameAsRelease();
        var stale = Mpys[0][..^4] + ".py";
        files[stale] = "1";

        Assert.Equal([stale], Check(files).Differ);
    }

    [Fact]
    public void OneFile_IsSingular()
    {
        var files = SameAsRelease();
        files.Remove(Mpys[0]);

        Assert.Equal("1 file differs", Check(files).Summary("v0.2.0"));
    }

    [Fact]
    public void BlankBox_EveryReleaseFileDiffers() =>
        Assert.Equal(Release.Count, Check([]).Differ.Count);
}
