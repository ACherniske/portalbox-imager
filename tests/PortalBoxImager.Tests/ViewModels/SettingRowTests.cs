using PortalBoxImager.Core.Settings;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

public sealed class SettingRowTests
{
    private static SettingRow Row(string line, SettingValue? saved = null) =>
        new(SettingsFile.Parse(line + "\n").Settings.Single(), saved);

    // --- labels

    [Fact]
    public void Label_IsReadable_TooltipHasTheRawNameAndComment()
    {
        var row = Row("LED_COUNT = const(10)  # Number of LEDs in the strip");

        Assert.Equal(("LED Count", "LED_COUNT: Number of LEDs in the strip"), (row.Label, row.ToolTip));
        Assert.Equal("RELAY_AC_PIN", Row("RELAY_AC_PIN = const(18)").ToolTip);
    }

    // --- toggles

    [Fact]
    public void Toggle_ShowsOnOff_AndSavesOneOrZero()
    {
        var row = Row("ENABLE_BUZZER = const(1)");

        Assert.Equal((DisplayKind.Toggle, true, "On", false), (row.Kind, row.IsOn, row.Default, row.IsChanged));

        row.IsOn = false;

        Assert.True(row.IsChanged);
        Assert.Equal(new SettingValue.Int(0), row.Override);
        Assert.Equal("Off", Row("ENABLE_RFID = const(0)").Default);
    }

    [Fact]
    public void Toggle_SavedOff_StartsOff() =>
        Assert.False(Row("ENABLE_BUZZER = const(1)", new SettingValue.Int(0)).IsOn);

    // --- choices

    [Fact]
    public void Choice_OffersTheCommentsOptions()
    {
        var row = Row("LED_TYPE = \"dotstar\"  # 'dotstar' or 'neopixel'");

        Assert.Equal(DisplayKind.Choice, row.Kind);
        Assert.Equal(["dotstar", "neopixel"], row.Options);
        Assert.Equal("dotstar", row.Choice);

        row.Choice = "neopixel";

        Assert.Equal(new SettingValue.Str("neopixel"), row.Override);
    }

    [Fact]
    public void Choice_SavedValueNotOffered_IsAddedSoItShows()
    {
        var row = Row("LED_TYPE = \"dotstar\"  # 'dotstar' or 'neopixel'", new SettingValue.Str("apa102"));

        Assert.Equal(["dotstar", "neopixel", "apa102"], row.Options);
        Assert.Equal("apa102", row.Choice);
        Assert.True(row.IsChanged);
    }

    // --- durations

    [Theory]
    [InlineData("GRACE_TIMEOUT_MS = const(30000)", "30", "s", "30 s")]
    [InlineData("DEVICE_TIMEOUT_MS = const(60 * 60 * 1000)", "1", "h", "1 h")]
    [InlineData("WAIT_MS = const(90000)", "90", "s", "90 s")]
    [InlineData("RFID_DEBOUNCE_MS = const(250)", "250", "ms", "250 ms")]
    [InlineData("API_TIMEOUT_S = const(5)", "5", "s", "5 s")]
    [InlineData("IDLE_S = const(120)", "2", "min", "2 min")]
    [InlineData("ZERO_MS = 0", "0", "ms", "0 ms")]
    public void Duration_StartsInTheLargestUnitThatFits(string line, string amount, string unit, string text)
    {
        var row = Row(line);

        Assert.Equal((DisplayKind.Duration, amount, unit, text), (row.Kind, row.Amount, row.Unit, row.Default));
        Assert.False(row.IsChanged);
    }

    [Fact]
    public void Duration_Units_StartAtTheFilesUnit()
    {
        Assert.Equal(["ms", "s", "min", "h"], Row("A_MS = 1").Units);
        Assert.Equal(["s", "min", "h"], Row("A_S = 1").Units);
    }

    [Fact]
    public void Duration_AmountAndUnit_SavedInTheFilesUnit()
    {
        var row = Row("GRACE_TIMEOUT_MS = const(30000)");

        row.Amount = "2";
        row.Unit = "min";

        Assert.Equal(new SettingValue.Int(120_000), row.Override);
        Assert.True(row.IsChanged);
    }

    [Fact]
    public void Duration_SameTimeInAnotherUnit_IsNoChange()
    {
        var row = Row("GRACE_TIMEOUT_MS = const(30000)");

        row.Unit = "min";
        row.Amount = "0.5";

        Assert.Null(row.Override);
        Assert.False(row.IsChanged);
        Assert.Null(row.Error);
    }

    // The release's own number in another unit is another time, not the release's value.
    [Fact]
    public void Duration_DefaultNumberInAnotherUnit_IsAChange()
    {
        var row = Row("GRACE_TIMEOUT_MS = const(30000)");

        row.Unit = "min";

        Assert.Equal(("30", new SettingValue.Int(1_800_000)), (row.Amount, row.Override));
    }

    [Fact]
    public void Duration_SavedValue_ShownInItsLargestUnit()
    {
        var row = Row("GRACE_TIMEOUT_MS = const(30000)", new SettingValue.Int(120_000));

        Assert.Equal(("2", "min", true), (row.Amount, row.Unit, row.IsChanged));
    }

    [Theory]
    [InlineData("A_MS = 1000", "abc", "s", "Enter a number.")]
    [InlineData("A_MS = 1000", "-1", "s", "Enter a number.")]
    [InlineData("A_MS = 1000", "0.0001", "s", "Too fine: 1 ms is the smallest step.")]
    [InlineData("A_S = 5", "0.5", "s", "Too fine: 1 s is the smallest step.")]
    public void Duration_BadAmount_Error(string line, string amount, string unit, string error)
    {
        var row = Row(line);

        row.Unit = unit;
        row.Amount = amount;

        Assert.Equal(error, row.Error);
        Assert.True(row.HasError);
        Assert.Null(row.Override);
    }

    // --- pins

    private static SettingRow Pin(string line, SettingValue? saved = null) =>
        new(SettingsFile.Parse(line + "\n").Settings.Single(), saved, inPinsFile: true);

    [Fact]
    public void Pin_NoneDefault_EmptyMeansNotUsed()
    {
        var row = Pin("ONBOARD_NEOPIXEL = None  # GPIO38");

        Assert.Equal((DisplayKind.Pin, "Not used", "", true), (row.Kind, row.Default, row.Value, row.IsEditable));
        Assert.Equal((null, null, null, false), (row.Pin, row.Error, row.Override, row.IsChanged));

        row.Value = "38";

        Assert.Equal((38L, new SettingValue.Int(38), true), (row.Pin, row.Override, row.IsChanged));
    }

    [Fact]
    public void Pin_SavedForANoneDefault_Shown() =>
        Assert.Equal("38", Pin("ONBOARD_NEOPIXEL = None", new SettingValue.Int(38)).Value);

    [Theory]
    [InlineData("", "Enter a pin number.")]
    [InlineData("x", "Enter a pin number.")]
    [InlineData("-1", "Enter a pin number.")]
    [InlineData("26", "Not a DevKitC-1 pin; use 0–21 or 35–48.")]
    [InlineData("49", "Not a DevKitC-1 pin; use 0–21 or 35–48.")]
    public void Pin_BadNumber_Error(string value, string error)
    {
        var row = Pin("RELAY_AC_PIN = const(18)");

        row.Value = value;

        Assert.Equal((error, null, null), (row.Error, row.Pin, row.Override));
    }

    // A fork's own value is never the person's mistake: it passes, and is not a pin for the notes.
    [Theory]
    [InlineData("SPI_LED_BAUD = const(8000000)")]
    [InlineData("SPARE_PIN = const(-1)")]
    public void Pin_ReleaseDefaultThatFailsTheCheck_IsNoError(string line)
    {
        var row = Pin(line);

        Assert.Equal((null, null, false, null), (row.Error, row.Override, row.IsChanged, row.Pin));
    }

    [Fact]
    public void Pin_ReleaseDefaultThatFailsTheCheck_TypedBack_IsNoError()
    {
        var row = Pin("SPI_LED_BAUD = const(8000000)");

        row.Value = "5";
        row.Value = " 8000000 ";

        Assert.Equal((null, null), (row.Error, row.Override));
    }

    [Fact]
    public void Pin_ReleaseDefaultThatFailsTheCheck_OtherValueTyped_IsChecked()
    {
        var row = Pin("SPI_LED_BAUD = const(8000000)");

        row.Value = "4000000";

        Assert.Equal("Not a DevKitC-1 pin; use 0–21 or 35–48.", row.Error);
    }

    [Fact]
    public void Duration_ReleaseDefaultThatFailsTheCheck_IsNoError_ButTypedValuesAre()
    {
        var row = Row("RETRY_MS = const(-1)");

        Assert.Equal((null, null), (row.Error, row.Override));

        row.Amount = "-2";

        Assert.Equal("Enter a number.", row.Error);
    }

    [Fact]
    public void Pin_Note_SetByTheEditor_RaisesChange()
    {
        var row = Pin("RELAY_AC_PIN = const(18)");
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        row.Note = "Also used by Buzzer Pin.";

        Assert.Equal((true, "Also used by Buzzer Pin."), (row.HasNote, row.Note));
        Assert.Contains(nameof(SettingRow.HasNote), changed);
    }

    [Fact]
    public void Pin_Change_RaisesPin()
    {
        var row = Pin("RELAY_AC_PIN = const(18)");
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        row.Value = "17";

        Assert.Contains(nameof(SettingRow.Pin), changed);
    }

    // --- reset

    [Fact]
    public void Reset_PutsEveryKindBack()
    {
        var toggle = Row("ENABLE_BUZZER = const(1)", new SettingValue.Int(0));
        var choice = Row("LED_TYPE = \"dotstar\"  # 'dotstar' or 'neopixel'", new SettingValue.Str("neopixel"));
        var duration = Row("GRACE_TIMEOUT_MS = const(30000)", new SettingValue.Int(120_000));
        var number = Row("LED_COUNT = const(10)", new SettingValue.Int(12));

        foreach (var row in new[] { toggle, choice, duration, number })
            row.Reset();

        Assert.True(toggle.IsOn);
        Assert.Equal("dotstar", choice.Choice);
        Assert.Equal(("30", "s"), (duration.Amount, duration.Unit));
        Assert.Equal("10", number.Value);
        Assert.DoesNotContain(new[] { toggle, choice, duration, number }, r => r.IsChanged);
    }

    [Fact]
    public void Changes_RaiseIsChanged()
    {
        var row = Row("ENABLE_BUZZER = const(1)");
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        row.IsOn = false;

        Assert.Contains(nameof(SettingRow.IsChanged), changed);
        Assert.Contains(nameof(SettingRow.Error), changed);
    }
}
