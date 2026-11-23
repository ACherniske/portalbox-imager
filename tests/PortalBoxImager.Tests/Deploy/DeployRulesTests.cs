using PortalBoxImager.Core.Deploy;

namespace PortalBoxImager.Tests.Deploy;

/// <summary>
/// The first seven cases are ported from the firmware's <c>scripts/tests/test_deploy.py</c>
/// with the same expected lists.
/// </summary>
public class DeployRulesTests
{
    static readonly Dictionary<string, string> BundleFiles = new(StringComparer.Ordinal)
    {
        ["boot.py"] = "b1",
        ["main.py"] = "m1",
        ["recovery.py"] = "r1",
        ["core/fsm.mpy"] = "f1",
        ["net/ota.mpy"] = "o1",
        ["certs/github_roots.pem"] = "c1",
    };

    static readonly Dictionary<string, string> Extras = new(StringComparer.Ordinal)
    {
        ["config/pins.py"] = "p1",
        ["config/settings.py"] = "s1",
        ["tools/configure_wifi.py"] = "w1",
    };

    /// <summary>Box equal to the bundle and extras, then <paramref name="changes"/> applied
    /// (path → sha, or null to remove it).</summary>
    static Dictionary<string, string> Box(params (string Path, string? Sha)[] changes)
    {
        var box = new Dictionary<string, string>(BundleFiles, StringComparer.Ordinal);
        foreach (var (path, sha) in Extras)
            box[path] = sha;
        foreach (var (path, sha) in changes)
        {
            if (sha is null)
                box.Remove(path);
            else
                box[path] = sha;
        }
        return box;
    }

    static DeployPlan Plan(Dictionary<string, string> box) => DeployRules.Plan(BundleFiles, box, Extras);

    [Fact]
    public void Plan_NothingWhenSame()
    {
        var plan = Plan(Box());
        Assert.Empty(plan.Copies);
        Assert.Empty(plan.Deletes);
    }

    [Fact]
    public void Plan_CopyChangedOnly()
    {
        var plan = Plan(Box(("core/fsm.mpy", "old"), ("net/ota.mpy", null), ("main.py", "old")));
        Assert.Equal(["core/fsm.mpy", "main.py", "net/ota.mpy"], plan.Copies);
        Assert.Empty(plan.Deletes);
    }

    [Fact]
    public void Plan_DeleteShadowedPy()
    {
        var plan = Plan(Box(("core/fsm.py", "src"), ("net/wifi.py", "src"))); // no net/wifi.mpy: kept
        Assert.Equal(["core/fsm.py"], plan.Deletes);
        Assert.DoesNotContain("main.py", plan.Deletes);
        Assert.Empty(plan.Copies);
    }

    [Fact]
    public void Plan_ConfigOnlyIfMissing()
    {
        var plan = Plan(Box(("config/settings.py", "box buzzer"), ("config/pins.py", null)));
        Assert.Contains("config/pins.py", plan.Copies);
        Assert.DoesNotContain("config/settings.py", plan.Copies);
    }

    [Fact]
    public void Plan_ConfigPyNeverDeleted()
    {
        var bundle = new Dictionary<string, string>(BundleFiles, StringComparer.Ordinal)
        {
            ["config/pins.mpy"] = "x", // never built, but never delete config either
        };
        var plan = DeployRules.Plan(bundle, Box(), Extras);
        Assert.DoesNotContain("config/pins.py", plan.Deletes);
    }

    [Fact]
    public void Plan_ToolCopiedWhenDifferent()
    {
        var plan = Plan(Box(("tools/configure_wifi.py", "old")));
        Assert.Contains("tools/configure_wifi.py", plan.Copies);
    }

    [Fact]
    public void Plan_DeleteManifest()
    {
        var plan = Plan(Box(("manifest.json", "m")));
        Assert.Equal(["manifest.json"], plan.Deletes);
    }

    [Fact]
    public void Plan_NewBox_CopiesEverything_DeletesNothing()
    {
        var plan = DeployRules.Plan(BundleFiles, new Dictionary<string, string>(), new Dictionary<string, string>());
        Assert.Equal(BundleFiles.Keys.Order(StringComparer.Ordinal), plan.Copies);
        Assert.Empty(plan.Deletes);
    }

    [Fact]
    public void Plan_AnchorPyNeverDeleted_EvenIfMpyListed()
    {
        var bundle = new Dictionary<string, string>(BundleFiles, StringComparer.Ordinal) { ["main.mpy"] = "x" };
        var plan = DeployRules.Plan(bundle, Box(("main.mpy", "x")), Extras);
        Assert.DoesNotContain("main.py", plan.Deletes);
    }

    [Fact]
    public void Plan_SortsOrdinal()
    {
        // Ordinal puts "Z" before "a"; a culture sort would not.
        var bundle = new Dictionary<string, string>(StringComparer.Ordinal) { ["a.mpy"] = "1", ["Z.mpy"] = "2" };
        var box = new Dictionary<string, string>(StringComparer.Ordinal) { ["a.py"] = "s", ["Z.py"] = "s" };
        var plan = DeployRules.Plan(bundle, box, new Dictionary<string, string>());
        Assert.Equal(["Z.mpy", "a.mpy"], plan.Copies);
        Assert.Equal(["Z.py", "a.py"], plan.Deletes);
    }

    [Fact]
    public void Anchors_MatchFirmware() =>
        Assert.Equal(["boot.py", "main.py", "recovery.py"], DeployRules.Anchors);
}
