using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Settings;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

public sealed class HardwareEditorViewModelTests : IDisposable
{
    private static readonly string PinsPy = Fixture.Text("v0.2.0", "pins.py");

    private static readonly string SettingsPy = Fixture.Text("v0.2.0", "settings.py");

    private readonly AppHarness h = new();

    private bool closed;

    public void Dispose() => h.Dispose();

    private HardwareEditorViewModel Editor(HardwareProfile? build = null, string? pins = null, string? settings = null)
    {
        var vm = new HardwareEditorViewModel(build, "v0.2.0", pins ?? PinsPy, settings ?? SettingsPy, h.Hardware, h.Dialogs);
        vm.CloseRequested += (_, _) => closed = true;
        return vm;
    }

    private static HardwareProfile Build(
        Dictionary<string, SettingValue>? pins = null, Dictionary<string, SettingValue>? settings = null) =>
        new("hw-1", "Rev C board", pins ?? [], settings ?? []);

    private static SettingRow Row(IEnumerable<SettingRow> rows, string name) => rows.Single(r => r.Name == name);

    // --- rows

    [Fact]
    public void Rows_ComeFromTheReleaseFiles_InFileOrder()
    {
        var vm = Editor();

        Assert.Equal("New Hardware Build", vm.Title);
        Assert.Equal("Defaults from v0.2.0", vm.Release);
        Assert.Equal(SettingsFile.Parse(PinsPy).Settings.Select(s => s.Name), vm.Pins.Select(r => r.Name));
        Assert.Equal(SettingsFile.Parse(SettingsPy).Settings.Select(s => s.Name), vm.Settings.Select(r => r.Name));

        var count = Row(vm.Settings, "LED_COUNT");
        Assert.Equal(("10", "10", "Number of LEDs in the strip", true, false), (count.Default, count.Value, count.Comment, count.IsEditable, count.IsChanged));
        var type = Row(vm.Settings, "LED_TYPE");
        Assert.Equal(("dotstar", "dotstar", true), (type.Default, type.Choice, type.IsEditable));
    }

    [Fact]
    public void ForkDefaultsThatFailTheChecks_DoNotBlockSave_OrShareAPin()
    {
        var vm = Editor(
            pins: "SPI_LED_BAUD = const(8000000)\nSPARE_PIN = const(-1)\nOTHER_PIN = const(-1)\n",
            settings: "RETRY_MS = const(-1)\n");

        vm.Name = "Fork board";

        Assert.Empty(vm.Errors);
        Assert.True(vm.SaveCommand.CanExecute(null));
        Assert.All(vm.Pins, r => Assert.Null(r.Note));
    }

    [Fact]
    public void ReadOnlyRows_NotEditable()
    {
        var vm = Editor(pins: "PINS = [1, 2]\n", settings: "SOMETHING = None\n");

        var list = Row(vm.Pins, "PINS");
        Assert.Equal(("(set in the file)", false), (list.Default, list.IsEditable));
        var none = Row(vm.Settings, "SOMETHING");
        Assert.Equal(("None", false), (none.Default, none.IsEditable));
    }

    // --- pins

    [Fact]
    public void Pins_NoneRowIsAnOptionalPin_SavedPinLoads()
    {
        var vm = Editor(Build(pins: new() { ["ONBOARD_NEOPIXEL"] = new SettingValue.Int(48) }));

        var neo = Row(vm.Pins, "ONBOARD_NEOPIXEL");
        Assert.Equal((DisplayKind.Pin, "48", "Not used"), (neo.Kind, neo.Value, neo.Default));
        Assert.Empty(vm.Warnings);
    }

    [Fact]
    public void Pins_SamePinTwice_BothRowsNoteTheOther_SaveStillAllowed()
    {
        var vm = Editor();
        vm.Name = "Rev C board";

        Row(vm.Pins, "ONBOARD_NEOPIXEL").Value = "38";

        Assert.Equal("Also used by SPI SCK.", Row(vm.Pins, "ONBOARD_NEOPIXEL").Note);
        Assert.Equal("Also used by Onboard Neopixel.", Row(vm.Pins, "SPI_SCK").Note);
        Assert.Null(Row(vm.Pins, "SPI_MOSI").Note);
        Assert.True(vm.SaveCommand.CanExecute(null));

        Row(vm.Pins, "ONBOARD_NEOPIXEL").Value = "";

        Assert.Null(Row(vm.Pins, "SPI_SCK").Note);
        Assert.Null(Row(vm.Pins, "ONBOARD_NEOPIXEL").Note);
    }

    [Fact]
    public void Pins_SavedBuildSharingAPin_NotedOnOpen()
    {
        var vm = Editor(Build(pins: new() { ["ONBOARD_NEOPIXEL"] = new SettingValue.Int(38) }));

        Assert.Equal("Also used by Onboard Neopixel.", Row(vm.Pins, "SPI_SCK").Note);
    }

    [Fact]
    public void Pins_ThreeOnOnePin_NoteNamesBothOthers()
    {
        var vm = Editor();

        Row(vm.Pins, "BUZZER_PIN").Value = "18";
        Row(vm.Pins, "BUTTON_PIN").Value = "18";

        Assert.Equal("Also used by Buzzer Pin and Button Pin.", Row(vm.Pins, "RELAY_AC_PIN").Note);
    }

    [Fact]
    public void Pins_ConnectorPin_Noted()
    {
        var vm = Editor();

        Row(vm.Pins, "BUZZER_PIN").Value = "43";

        Assert.Equal("The imager's UART connector uses it.", Row(vm.Pins, "BUZZER_PIN").Note);
    }

    [Fact]
    public void Pins_ConnectorAndShared_BothNoted()
    {
        var vm = Editor();

        Row(vm.Pins, "BUZZER_PIN").Value = "19";
        Row(vm.Pins, "BUTTON_PIN").Value = "19";

        Assert.Equal("Also used by Button Pin. The USB connector uses it.", Row(vm.Pins, "BUZZER_PIN").Note);
    }

    [Fact]
    public void Pins_NotOnTheBoard_BlocksSave()
    {
        var vm = Editor();
        vm.Name = "Rev C board";

        Row(vm.Pins, "RELAY_AC_PIN").Value = "30";

        Assert.Equal(["Relay AC Pin: Not a DevKitC-1 pin; use 0–21 or 35–48."], vm.Errors);
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public void Pins_IdsAndRates_NotCheckedAsPins()
    {
        var vm = Editor();

        Assert.Equal(DisplayKind.Number, Row(vm.Pins, "SPI_ID").Kind);
        Assert.Null(Row(vm.Pins, "SPI_ID").Note);
        Assert.Null(Row(vm.Pins, "BUTTON_PIN").Note);
    }

    [Fact]
    public void ChangedValue_Marked()
    {
        var vm = Editor();
        var row = Row(vm.Settings, "LED_COUNT");

        row.Value = "12";

        Assert.True(row.IsChanged);
        Assert.Null(row.Error);
        Assert.Equal(new SettingValue.Int(12), row.Override);

        row.Value = " 10 ";
        Assert.False(row.IsChanged);
        Assert.Null(row.Override);
    }

    [Theory]
    [InlineData("0x0C", 12)]
    [InlineData("-1", -1)]
    public void IntRow_TakesHexAndNegative(string text, long value)
    {
        var row = Row(Editor().Settings, "LED_COUNT");

        row.Value = text;

        Assert.Equal(new SettingValue.Int(value), row.Override);
    }

    [Theory]
    [InlineData("")]
    [InlineData("twelve")]
    [InlineData("1.5")]
    public void IntRow_NotAWholeNumber_ErrorAndNoSave(string text)
    {
        var vm = Editor();
        vm.Name = "Rev C board";
        var row = Row(vm.Settings, "LED_COUNT");

        row.Value = text;

        Assert.Equal("Enter a whole number.", row.Error);
        Assert.True(row.HasError);
        Assert.False(row.IsChanged);
        Assert.True(vm.HasErrors);
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public void RowError_RaisesCanExecuteChangedForSave()
    {
        var vm = Editor(Build());
        var raised = 0;
        vm.SaveCommand.CanExecuteChanged += (_, _) => raised++;

        Row(vm.Settings, "LED_COUNT").Value = "x";

        Assert.True(raised > 0);
        Assert.Equal(["LED Count: Enter a whole number."], vm.Errors);
    }

    [Fact]
    public void StrRow_AnyTextIsAValue()
    {
        var row = Row(Editor(settings: "DISPLAY = \"st7789\"" + Environment.NewLine).Settings, "DISPLAY");

        row.Value = "neopixel";

        Assert.Equal(new SettingValue.Str("neopixel"), row.Override);
    }

    [Fact]
    public void Edit_ShowsTheBuildsValues()
    {
        var vm = Editor(Build(settings: new() { ["LED_COUNT"] = new SettingValue.Int(12) }));

        Assert.Equal("Edit Rev C board", vm.Title);
        Assert.Equal("Rev C board", vm.Name);
        var row = Row(vm.Settings, "LED_COUNT");
        Assert.Equal(("12", true), (row.Value, row.IsChanged));
        Assert.Empty(vm.Warnings);
    }

    [Fact]
    public void Edit_OverridesTheReleaseLacks_ListedAsWarnings()
    {
        var vm = Editor(Build(
            pins: new() { ["OLD_PIN"] = new SettingValue.Int(5) },
            settings: new()
            {
                ["LED_TYPE"] = new SettingValue.Int(3),
                ["GONE"] = new SettingValue.Str("x"),
            }));

        Assert.Equal(
            [
                "Pins: v0.2.0 has no Old Pin; its saved value is skipped.",
                "Settings: v0.2.0 has no Gone; its saved value is skipped.",
                "Settings: LED Type takes a different kind of value now; its saved value is skipped.",
            ],
            vm.Warnings);
        Assert.Equal("dotstar", Row(vm.Settings, "LED_TYPE").Choice);
    }

    // --- reset and save

    [Fact]
    public void ResetAll_ClearsEveryOverride()
    {
        var vm = Editor(Build(
            pins: new() { ["OLD_PIN"] = new SettingValue.Int(5), ["BUZZER_PIN"] = new SettingValue.Int(7) },
            settings: new() { ["LED_COUNT"] = new SettingValue.Int(12) }));
        Row(vm.Settings, "LED_TYPE").Choice = "neopixel";

        vm.ResetAllCommand.Execute(null);

        Assert.DoesNotContain(vm.Pins.Concat(vm.Settings), r => r.IsChanged);
        Assert.Equal("10", Row(vm.Settings, "LED_COUNT").Value);
        Assert.Empty(vm.Warnings);

        vm.SaveCommand.Execute(null);
        var saved = Assert.Single(h.Hardware.List());
        Assert.Empty(saved.Pins);
        Assert.Empty(saved.Settings);
    }

    [Fact]
    public void Save_StoresOnlyChangedValues_AndKeepsOnesTheReleaseLacks()
    {
        var vm = Editor(Build(pins: new() { ["OLD_PIN"] = new SettingValue.Int(5) }));
        Row(vm.Settings, "LED_COUNT").Value = "12";
        Row(vm.Pins, "BUZZER_PIN").Value = "4"; // its default

        vm.SaveCommand.Execute(null);

        var saved = Assert.Single(h.Hardware.List());
        Assert.Equal(("hw-1", "Rev C board"), (saved.Id, saved.Name));
        Assert.Equal(vm.SavedId, saved.Id);
        Assert.Equal(new Dictionary<string, SettingValue> { ["OLD_PIN"] = new SettingValue.Int(5) }, saved.Pins);
        Assert.Equal(new Dictionary<string, SettingValue> { ["LED_COUNT"] = new SettingValue.Int(12) }, saved.Settings);
        Assert.True(closed);
    }

    [Fact]
    public void New_NeedsAName()
    {
        var vm = Editor();

        Assert.Equal("", vm.Name);
        Assert.Equal(["Give the build a name."], vm.Errors);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.DeleteCommand.CanExecute(null));

        vm.Name = "Rev D";
        Assert.Empty(vm.Errors);
        Assert.True(vm.SaveCommand.CanExecute(null));

        vm.SaveCommand.Execute(null);
        Assert.Equal("Rev D", Assert.Single(h.Hardware.List()).Name);
    }

    // --- export, delete

    [Fact]
    public void Export_WritesAPbhwFile()
    {
        var vm = Editor(Build());
        Row(vm.Settings, "LED_COUNT").Value = "12";
        var path = Path.Combine(h.Files, "rev-c.pbhw");
        h.Dialogs.SaveFileAnswers.Enqueue(path);

        vm.ExportCommand.Execute(null);

        Assert.Equal(("Export Hardware Build", "Portal Box hardware (*.pbhw)|*.pbhw", "Rev C board.pbhw"), Assert.Single(h.Dialogs.SaveFiles));
        var read = HardwareExport.Read(File.ReadAllBytes(path));
        Assert.Equal("Rev C board", read.Name);
        Assert.Equal(new SettingValue.Int(12), read.Settings["LED_COUNT"]);
        Assert.Equal($"Exported to {path}", vm.Notice);
        Assert.Empty(h.Hardware.List());
    }

    [Fact]
    public void Export_Cancelled_NoFileWritten()
    {
        var vm = Editor(Build());
        h.Dialogs.SaveFileAnswers.Enqueue(null);

        vm.ExportCommand.Execute(null);

        Assert.Empty(Directory.EnumerateFiles(h.Files));
    }

    [Fact]
    public void Delete_Confirmed_RemovesTheBuild()
    {
        h.Hardware.Save(Build());
        var vm = Editor(Build());

        vm.DeleteCommand.Execute(null);

        Assert.Empty(h.Hardware.List());
        Assert.True(vm.Deleted);
        Assert.True(closed);
        Assert.Equal(
            ("Delete Rev C board?", "This removes the hardware build from this PC. Boxes already set up keep their settings.", "Delete", "Cancel"),
            Assert.Single(h.Dialogs.Confirms));
    }

    [Fact]
    public void Save_FileInUse_ShowsWhy_AndStaysOpen()
    {
        h.Hardware.Save(Build());
        var vm = Editor(Build());
        using var held = Lock(BuildFile);

        vm.SaveCommand.Execute(null);

        Assert.Equal(
            ("Save Failed", $"Cannot save the hardware file hw-1.json. Close any program that has {BuildFile} open and check there is free disk space, then try again."),
            Assert.Single(h.Dialogs.Informs));
        Assert.Equal((null, false), (vm.SavedId, closed));
    }

    [Fact]
    public void Delete_FileInUse_ShowsWhy_AndStaysOpen()
    {
        h.Hardware.Save(Build());
        var vm = Editor(Build());
        using var held = Lock(BuildFile);

        vm.DeleteCommand.Execute(null);

        Assert.Equal(
            ("Delete Failed", $"Cannot delete the hardware file hw-1.json. Close any program that has {BuildFile} open, then try again."),
            Assert.Single(h.Dialogs.Informs));
        Assert.Equal((false, false), (vm.Deleted, closed));
    }

    private string BuildFile => Path.Combine(h.Run.Paths.Hardware, "hw-1.json");

    private static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    [Fact]
    public void Delete_Cancelled_KeepsIt()
    {
        h.Hardware.Save(Build());
        var vm = Editor(Build());
        h.Dialogs.ConfirmAnswer = false;

        vm.DeleteCommand.Execute(null);

        Assert.Single(h.Hardware.List());
        Assert.False(closed);
    }
}
