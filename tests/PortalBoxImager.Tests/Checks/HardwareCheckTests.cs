using PortalBoxImager.Core.Checks;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Settings;
using PortalBoxImager.Tests.Runs;

namespace PortalBoxImager.Tests.Checks;

public sealed class HardwareCheckTests
{
    private static readonly string Pins = Fixture.Text("v0.2.0", "pins.py");
    private static readonly string Settings = Fixture.Text("v0.2.0", "settings.py");
    private static readonly ReleaseFiles Release = new("v0.2.0", [], RunHarness.Release, Pins, Settings);

    private static readonly HardwareProfile RevC = Build("Rev C", pins: new() { ["RELAY_AC_PIN"] = new SettingValue.Int(5) });

    private static HardwareProfile Build(
        string name, Dictionary<string, SettingValue>? pins = null, Dictionary<string, SettingValue>? settings = null) =>
        new(name.ToLowerInvariant().Replace(' ', '-'), name, pins ?? [], settings ?? []);

    private static string Edit(string text, string line, string replacement)
    {
        Assert.Contains(line, text);
        return text.Replace(line, replacement, StringComparison.Ordinal);
    }

    [Fact]
    public void SameAsRelease_Defaults() =>
        Assert.Equal("Release defaults", HardwareCheck.Describe(Pins, Settings, Release, [RevC]));

    [Fact]
    public void SameAsRelease_LayoutAndCommentsDontMatter() =>
        Assert.Equal(
            "Release defaults",
            HardwareCheck.Describe(Edit(Pins, "RELAY_AC_PIN = const(18)", "RELAY_AC_PIN = const( 18 )   # changed comment"), Settings, Release, []));

    [Fact]
    public void HandEditedMultiLineExpression_IsACustomChange() =>
        Assert.Equal(
            "Custom: 1 change from v0.2.0 (Device Timeout Ms)",
            HardwareCheck.Describe(Pins, Edit(Settings, "60 * 60 * 1000", "30 * 60 * 1000"), Release, []));

    [Fact]
    public void SameAsABuild_NamesIt()
    {
        var pins = Edit(Pins, "RELAY_AC_PIN = const(18)", "RELAY_AC_PIN = const(5)");

        Assert.Equal("Same as Rev C", HardwareCheck.Describe(pins, Settings, Release, [Build("Other", settings: new() { ["LED_COUNT"] = new SettingValue.Int(3) }), RevC]));
    }

    [Fact]
    public void TwoBuildsMatch_FirstByName()
    {
        var pins = Edit(Pins, "RELAY_AC_PIN = const(18)", "RELAY_AC_PIN = const(5)");
        var copy = RevC with { Id = "a", Name = "A Copy" };

        Assert.Equal("Same as A Copy", HardwareCheck.Describe(pins, Settings, Release, [RevC, copy]));
    }

    [Fact]
    public void BuildOverrideTheReleaseLacks_Ignored()
    {
        var pins = Edit(Pins, "RELAY_AC_PIN = const(18)", "RELAY_AC_PIN = const(5)");
        var build = RevC with { Pins = new Dictionary<string, SettingValue>(RevC.Pins) { ["GONE_PIN"] = new SettingValue.Int(1) } };

        Assert.Equal("Same as Rev C", HardwareCheck.Describe(pins, Settings, Release, [build]));
    }

    [Fact]
    public void TwoChanges_CountsAndLabels_InReleaseOrder()
    {
        var settings = Edit(Settings, "ENABLE_BUZZER = const(1)", "ENABLE_BUZZER = const(0)");
        settings = Edit(settings, "LED_COUNT = const(10)", "LED_COUNT = const(7)");

        Assert.Equal(
            "Custom: 2 changes from v0.2.0 (Enable Buzzer, LED Count)",
            HardwareCheck.Describe(Pins, settings, Release, [RevC]));
    }

    [Fact]
    public void OneChange_IsSingular_PinsBeforeSettings()
    {
        var pins = Edit(Pins, "RELAY_AC_PIN = const(18)", "RELAY_AC_PIN = const(6)");

        Assert.Equal("Custom: 1 change from v0.2.0 (Relay AC Pin)", HardwareCheck.Describe(pins, Settings, Release, [RevC]));
    }

    [Fact]
    public void SettingMissingOnTheBox_IsAChange()
    {
        var settings = Edit(Settings, "LED_COUNT = const(10)  # Number of LEDs in the strip", "");

        Assert.Equal("Custom: 1 change from v0.2.0 (LED Count)", HardwareCheck.Describe(Pins, settings, Release, []));
    }

    [Fact]
    public void ExtraSettingOnTheBox_Ignored() =>
        Assert.Equal("Release defaults", HardwareCheck.Describe(Pins, Settings + "NEW_THING = const(4)\n", Release, []));

    [Fact]
    public void NoRelease_AsksForOne() =>
        Assert.Equal("Choose a Firmware release to compare.", HardwareCheck.Describe(Pins, Settings, null, [RevC]));

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void BoxFileMissing_Says(bool hasPins, bool hasSettings) =>
        Assert.Equal(
            "Hardware settings not found on the box.",
            HardwareCheck.Describe(hasPins ? Pins : null, hasSettings ? Settings : null, Release, []));
}
