using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.Tests.Settings;

public class SettingsFileTests
{
    private static string Read(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v0.2.0", name));

    private static Dictionary<string, SettingValue> Overrides(params (string Name, SettingValue Value)[] items) =>
        items.ToDictionary(x => x.Name, x => x.Value);

    private static Setting Get(string text, string name) =>
        SettingsFile.Parse(text).Settings.Single(x => x.Name == name);

    [Fact]
    public void Parse_ReleaseSettings_ReadsEveryKind()
    {
        var s = SettingsFile.Parse(Read("settings.py")).Settings.ToDictionary(x => x.Name);
        Assert.Equal(new SettingValue.Int(10), s["LED_COUNT"].Default);
        Assert.Equal(SettingKind.Int, s["LED_COUNT"].Kind);
        Assert.True(s["LED_COUNT"].IsConst);
        Assert.Equal("Number of LEDs in the strip", s["LED_COUNT"].Comment);
        Assert.Equal(new SettingValue.Str("dotstar"), s["LED_TYPE"].Default);
        Assert.Equal(SettingKind.Str, s["LED_TYPE"].Kind);
        Assert.False(s["LED_TYPE"].IsConst);
        Assert.Equal("'dotstar' or 'neopixel'", s["LED_TYPE"].Comment);
        Assert.Equal(new SettingValue.Int(250), s["RFID_DEBOUNCE_MS"].Default);
        Assert.Equal("Minimum time between reads of the same tag in milliseconds", s["RFID_DEBOUNCE_MS"].Comment);
        Assert.Equal(new SettingValue.Int(3600000), s["DEVICE_TIMEOUT_MS"].Default);
        Assert.Null(s["LED_BRIGHTNESS"].Comment);
    }

    [Fact]
    public void Parse_ReleaseSettings_ListsSettingsInFileOrder()
    {
        var names = SettingsFile.Parse(Read("settings.py")).Settings.Select(x => x.Name);
        Assert.Equal(
            ["ENABLE_BUZZER", "ENABLE_RFID", "ENABLE_BUTTONS", "ENABLE_LEDS", "LED_TYPE", "LED_COUNT", "LED_BRIGHTNESS",
             "RFID_DEBOUNCE_MS", "GRACE_TIMEOUT_MS", "DEVICE_TIMEOUT_MS", "API_TIMEOUT_S"],
            names);
    }

    [Fact]
    public void Parse_Pins_NoneIsReadOnlyKind()
    {
        var pins = SettingsFile.Parse(Read("pins.py")).Settings.ToDictionary(x => x.Name);
        var neo = pins["ONBOARD_NEOPIXEL"];
        Assert.Equal(SettingKind.None, neo.Kind);
        Assert.Null(neo.Default);
        Assert.False(neo.IsConst);
        Assert.Equal("GPIO38, but currently used for SCK of SPI1", neo.Comment);
        Assert.Equal(new SettingValue.Int(1000000), pins["SPI_BAUDRATE"].Default);
        Assert.Equal(17, pins.Count);
    }

    [Theory]
    [InlineData("settings.py")]
    [InlineData("pins.py")]
    public void Apply_NoOverrides_IsByteIdentical(string name)
    {
        var text = Read(name);
        var r = SettingsFile.Parse(text).Apply(Overrides());
        Assert.Equal(text, r.Text);
        Assert.Empty(r.Skipped);
    }

    [Fact]
    public void Apply_MultiLineConst_BecomesOneLine_KeepsComment()
    {
        var r = SettingsFile.Parse(Read("settings.py")).Apply(Overrides(("RFID_DEBOUNCE_MS", new SettingValue.Int(400))));
        Assert.Contains("RFID_DEBOUNCE_MS = const(400)  # Minimum time between reads", r.Text);
        Assert.Equal(new SettingValue.Int(400), Get(r.Text, "RFID_DEBOUNCE_MS").Default);
        Assert.Empty(r.Skipped);
    }

    [Fact]
    public void Apply_ChangesOnlyTheValueSpans()
    {
        var text = Read("settings.py");
        var r = SettingsFile.Parse(text).Apply(Overrides(
            ("LED_COUNT", new SettingValue.Int(24)),
            ("LED_TYPE", new SettingValue.Str("neopixel"))));
        var expected = text
            .Replace("LED_TYPE = \"dotstar\"  #", "LED_TYPE = \"neopixel\"  #")
            .Replace("LED_COUNT = const(10)  #", "LED_COUNT = const(24)  #");
        Assert.NotEqual(text, expected);
        Assert.Equal(expected, r.Text);
    }

    [Fact]
    public void Apply_PlainInt_StaysPlain()
    {
        var r = SettingsFile.Parse("A = 5  # five\n").Apply(Overrides(("A", new SettingValue.Int(-7))));
        Assert.Equal("A = -7  # five\n", r.Text);
        var a = Get(r.Text, "A");
        Assert.Equal(new SettingValue.Int(-7), a.Default);
        Assert.False(a.IsConst);
    }

    [Fact]
    public void Apply_String_EscapesQuotes()
    {
        var value = new SettingValue.Str("a\"b\\c\n'd");
        var r = SettingsFile.Parse(Read("settings.py")).Apply(Overrides(("LED_TYPE", value)));
        Assert.Equal(value, Get(r.Text, "LED_TYPE").Default);
        Assert.Contains("  # 'dotstar' or 'neopixel'", r.Text);
    }

    [Fact]
    public void Apply_String_ControlCharsRoundTrip()
    {
        var value = new SettingValue.Str("t\tr\re\x01\x7fé");
        var r = SettingsFile.Parse(Read("settings.py")).Apply(Overrides(("LED_TYPE", value)));
        Assert.Contains("LED_TYPE = \"t\\tr\\re\\x01\\x7fé\"", r.Text);
        Assert.Equal(value, Get(r.Text, "LED_TYPE").Default);
    }

    [Fact]
    public void Apply_String_LoneSurrogate_Throws() =>
        Assert.Throws<ArgumentException>(() =>
            SettingsFile.Parse(Read("settings.py")).Apply(Overrides(("LED_TYPE", new SettingValue.Str("a\ud800")))));

    [Fact]
    public void Parse_SingleQuotedStringWithEscapes()
    {
        Assert.Equal(new SettingValue.Str("it's\tx\\d"), Get("S = 'it\\'s\\tx\\d'\n", "S").Default);
    }

    [Fact]
    public void Apply_UnknownName_Skipped()
    {
        var text = Read("settings.py");
        var r = SettingsFile.Parse(text).Apply(Overrides(("GONE", new SettingValue.Int(1))));
        Assert.Equal(["GONE"], r.Skipped);
        Assert.Equal(text, r.Text);
    }

    [Fact]
    public void Apply_KindMismatch_Skipped()
    {
        var text = Read("settings.py");
        var r = SettingsFile.Parse(text).Apply(Overrides(
            ("LED_TYPE", new SettingValue.Int(1)),
            ("LED_COUNT", new SettingValue.Str("ten"))));
        Assert.Equal(["LED_COUNT", "LED_TYPE"], r.Skipped);
        Assert.Equal(text, r.Text);
    }

    [Fact]
    public void Apply_NoneKind_TakesAnIntAsAPlainNumber()
    {
        var text = Read("pins.py");
        var r = SettingsFile.Parse(text).Apply(Overrides(("ONBOARD_NEOPIXEL", new SettingValue.Int(38))));
        Assert.Empty(r.Skipped);
        Assert.Equal(
            text.Replace("ONBOARD_NEOPIXEL = None  #", "ONBOARD_NEOPIXEL = 38  #", StringComparison.Ordinal),
            r.Text);
    }

    [Fact]
    public void Apply_NoneKind_StrSkipped()
    {
        var text = Read("pins.py");
        var r = SettingsFile.Parse(text).Apply(Overrides(("ONBOARD_NEOPIXEL", new SettingValue.Str("38"))));
        Assert.Equal(["ONBOARD_NEOPIXEL"], r.Skipped);
        Assert.Equal(text, r.Text);
    }

    [Fact]
    public void Parse_UnknownConstruct_IsReadOnly_AndRoundTrips()
    {
        const string text = "PINS = (1, 2)\nX = foo(3)\n";
        var file = SettingsFile.Parse(text);
        Assert.All(file.Settings, s => Assert.Equal(SettingKind.ReadOnly, s.Kind));
        Assert.All(file.Settings, s => Assert.Null(s.Default));
        Assert.Equal(["PINS", "X"], file.Settings.Select(s => s.Name));
        Assert.Equal(text, file.Apply(Overrides()).Text);
        var r = file.Apply(Overrides(("PINS", new SettingValue.Int(1))));
        Assert.Equal(["PINS"], r.Skipped);
        Assert.Equal(text, r.Text);
    }

    [Theory]
    [InlineData("A = 1 if B else 2\n")]
    [InlineData("A = const(1 - 2)\n")]
    [InlineData("A = const(B)\n")]
    [InlineData("A = 'x' 'y'\n")]
    [InlineData("A = r'x'\n")]
    [InlineData("A = 0x10\n")]
    [InlineData("A = 99999999999999999999\n")]
    [InlineData("A = const(9223372036854775807 * 2)\n")]
    [InlineData("A = const(9223372036854775807 + 1)\n")]
    [InlineData("A = const(1) + 2\n")]
    [InlineData("A = 'unterminated\n")]
    public void Parse_OtherValues_AreReadOnly(string text)
    {
        Assert.Equal(SettingKind.ReadOnly, Get(text, "A").Kind);
    }

    [Theory]
    [InlineData("def f():\n    A = 1\n")]
    [InlineData("a = 1\n")]
    [InlineData("A == 1\n")]
    [InlineData("X = (\nA = 1)\n")]
    [InlineData("\"\"\"\nA = 1\n\"\"\"\n")]
    [InlineData("# A = 1\n")]
    [InlineData("X = 1 + \\\nA = 1\n")]
    public void Parse_OnlyTopLevelAssignmentsAreSettings(string text)
    {
        Assert.DoesNotContain(SettingsFile.Parse(text).Settings, s => s.Name == "A");
    }

    [Theory]
    [InlineData("# (\nA = 1\n")]
    [InlineData("X = \"(\"\nA = 1\n")]
    [InlineData("X = '''(\n'''\nA = 1\n")]
    public void Parse_BracketsInStringsAndComments_DoNotHideSettings(string text)
    {
        Assert.Equal(new SettingValue.Int(1), Get(text, "A").Default);
    }

    [Fact]
    public void Parse_IntExpr_MultipliesBeforeAdding()
    {
        Assert.Equal(new SettingValue.Int(1_000_007), Get("A = const(1_000 * 1000 + 7)\n", "A").Default);
    }

    [Fact]
    public void Parse_CrLf_ReadsCommentsAndRoundTrips()
    {
        var text = Read("settings.py").ReplaceLineEndings("\r\n");
        var file = SettingsFile.Parse(text);
        var debounce = file.Settings.Single(x => x.Name == "RFID_DEBOUNCE_MS");
        Assert.Equal("Minimum time between reads of the same tag in milliseconds", debounce.Comment);
        Assert.Equal(new SettingValue.Int(250), debounce.Default);
        Assert.Equal(text, file.Apply(Overrides()).Text);
        var r = file.Apply(Overrides(("RFID_DEBOUNCE_MS", new SettingValue.Int(400))));
        Assert.Contains("RFID_DEBOUNCE_MS = const(400)  # Minimum time between reads of the same tag in milliseconds\r\n", r.Text);
    }

    [Fact]
    public void Parse_RepeatedName_LastAssignmentWins()
    {
        const string text = "A = 1\nB = 2\nA = 3\n";
        var file = SettingsFile.Parse(text);
        Assert.Equal(["A", "B"], file.Settings.Select(s => s.Name));
        Assert.Equal(new SettingValue.Int(3), file.Settings[0].Default);
        Assert.Equal("A = 1\nB = 2\nA = 9\n", file.Apply(Overrides(("A", new SettingValue.Int(9)))).Text);
    }

    [Fact]
    public void Text_IsTheParsedText()
    {
        var text = Read("pins.py");
        Assert.Same(text, SettingsFile.Parse(text).Text);
    }
}
