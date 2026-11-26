using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.Tests.Settings;

public sealed class SettingDisplayTests
{
    private static SettingDisplay For(string line) => SettingDisplay.For(SettingsFile.Parse(line + "\n").Settings.Single());

    [Theory]
    [InlineData("ENABLE_BUZZER = const(1)", "Buzzer")]
    [InlineData("ENABLE_RFID = const(0)", "RFID")]
    [InlineData("ENABLE_LEDS = 1", "LEDs")]
    public void EnableWithZeroOrOne_IsAToggle(string line, string label)
    {
        var display = For(line);

        Assert.Equal((DisplayKind.Toggle, label), (display.Kind, display.Label));
    }

    [Theory]
    [InlineData("ENABLE_BUZZER = const(2)")]
    [InlineData("BUTTON_PIN = const(1)")]
    public void OtherInts_AreNumbers(string line) => Assert.Equal(DisplayKind.Number, For(line).Kind);

    [Fact]
    public void QuotedOptionsInTheComment_IsAChoice()
    {
        var display = For("LED_TYPE = \"dotstar\"  # 'dotstar' or 'neopixel'");

        Assert.Equal((DisplayKind.Choice, "LED Type"), (display.Kind, display.Label));
        Assert.Equal(["dotstar", "neopixel"], display.Options);
    }

    [Fact]
    public void DoubleQuotedOptions_AlsoAChoice() =>
        Assert.Equal(["a", "b", "c"], For("MODE = \"b\"  # one of \"a\", \"b\" or \"c\"").Options);

    [Fact]
    public void Choice_OptionListedTwice_OfferedOnce() =>
        Assert.Equal(["a", "b"], For("MODE = \"a\"  # 'a' or 'b'; default 'a'").Options);

    [Theory]
    [InlineData("LED_TYPE = \"dotstar\"  # the LED chip")]
    [InlineData("LED_TYPE = \"dotstar\"  # 'dotstar' only")]
    [InlineData("LED_TYPE = \"apa102\"  # 'dotstar' or 'neopixel'")]
    [InlineData("LED_TYPE = \"dotstar\"")]
    public void StringsWithoutTwoOptionsIncludingTheDefault_AreText(string line)
    {
        var display = For(line);

        Assert.Equal(DisplayKind.Text, display.Kind);
        Assert.Empty(display.Options);
    }

    [Theory]
    [InlineData("GRACE_TIMEOUT_MS = const(30000)", "Grace Timeout", 1)]
    [InlineData("API_TIMEOUT_S = const(5)", "API Timeout", 1000)]
    [InlineData("RFID_DEBOUNCE_MS = 250", "RFID Debounce", 1)]
    public void TimeSuffix_IsADuration(string line, string label, long unitMs)
    {
        var display = For(line);

        Assert.Equal((DisplayKind.Duration, label, unitMs), (display.Kind, display.Label, display.UnitMs));
    }

    [Fact]
    public void StringWithTimeSuffix_IsText() => Assert.Equal(DisplayKind.Text, For("NAME_MS = \"x\"").Kind);

    [Theory]
    [InlineData("ONBOARD_NEOPIXEL = None")]
    [InlineData("PINS = [1, 2]")]
    public void NoneAndReadOnly_AreFixed(string line) => Assert.Equal(DisplayKind.Fixed, For(line).Kind);

    private static SettingDisplay InPins(string line) =>
        SettingDisplay.For(SettingsFile.Parse(line + "\n").Settings.Single(), inPinsFile: true);

    [Theory]
    [InlineData("RELAY_AC_PIN = const(18)")]
    [InlineData("SPI_SCK = const(38)")]
    [InlineData("RFID_CS = 2")]
    [InlineData("ONBOARD_NEOPIXEL = None")]
    [InlineData("ENABLE_X = const(1)")]
    public void PinsFile_NumbersAndNone_ArePins(string line) => Assert.Equal(DisplayKind.Pin, InPins(line).Kind);

    [Theory]
    [InlineData("SPI_ID = const(1)", DisplayKind.Number)]
    [InlineData("SPI_LED_BAUDRATE = const(1000000)", DisplayKind.Number)]
    [InlineData("I2C_FREQ = 400000", DisplayKind.Number)]
    [InlineData("BOARD = \"s3\"", DisplayKind.Text)]
    [InlineData("PINS = [1, 2]", DisplayKind.Fixed)]
    public void PinsFile_IdsRatesAndOthers_AreNotPins(string line, DisplayKind kind) => Assert.Equal(kind, InPins(line).Kind);

    [Fact]
    public void SettingsFile_None_StaysFixed() => Assert.Equal(DisplayKind.Fixed, For("SOMETHING = None").Kind);

    [Theory]
    [InlineData("LED_COUNT", "LED Count")]
    [InlineData("RELAY_AC_PIN", "Relay AC Pin")]
    [InlineData("SPI_LED_MISO", "SPI LED MISO")]
    [InlineData("SPI_BAUDRATE", "SPI Baudrate")]
    [InlineData("RFID_CS", "RFID CS")]
    [InlineData("ONBOARD_NEOPIXEL", "Onboard Neopixel")]
    [InlineData("X", "X")]
    public void Label_WordsInTitleCase_KnownAbbreviationsInCapitals(string name, string label) =>
        Assert.Equal(label, SettingDisplay.LabelFor(name));

    [Fact]
    public void Release_v020_EverySettingHasALook()
    {
        var settings = SettingsFile.Parse(Fixture.Text("v0.2.0", "settings.py")).Settings.ToDictionary(s => s.Name);

        Assert.Equal(DisplayKind.Toggle, SettingDisplay.For(settings["ENABLE_BUZZER"]).Kind);
        Assert.Equal(DisplayKind.Choice, SettingDisplay.For(settings["LED_TYPE"]).Kind);
        Assert.Equal(DisplayKind.Number, SettingDisplay.For(settings["LED_COUNT"]).Kind);
        Assert.Equal(DisplayKind.Duration, SettingDisplay.For(settings["DEVICE_TIMEOUT_MS"]).Kind);
    }
}
