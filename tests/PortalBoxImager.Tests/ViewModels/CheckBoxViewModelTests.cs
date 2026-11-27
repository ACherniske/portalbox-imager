using System.Text;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Tests.Runs;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

/// <summary>Check Box from the main window: the mode, the read, the page's lines and leaving it.</summary>
public sealed class CheckBoxViewModelTests : IDisposable
{
    private readonly AppHarness h = new();

    public CheckBoxViewModelTests() => h.Run.Time.Zone = TimeZoneInfo.Utc;

    public void Dispose() => h.Dispose();

    /// <summary>A box set up by AppHarness.Site with v0.2.0 and release-default hardware.</summary>
    private void PutMatchingBox()
    {
        var box = h.Run.Box;
        foreach (var (path, _) in RunHarness.Release.Hashes)
            box.Files[path] = RunHarness.Release.Content(path).ToArray();
        box.Files["config/pins.py"] = Encoding.UTF8.GetBytes(h.Run.GitHub.PinsPy);
        box.Files["config/settings.py"] = Encoding.UTF8.GetBytes(h.Run.GitHub.SettingsPy);
        box.Files["config/api_config.json"] = """{"url": "https://portal.example.edu"}"""u8.ToArray();
        box.Files["config/wifi_config.json"] = """{"ssid": "ExampleNet", "network_type": 0, "psk_encrypted": "x"}"""u8.ToArray();
        box.Files["config/ota_config.json"] = """{"user": "o", "repository": "r", "token": "", "enabled": true}"""u8.ToArray();
        box.Files["log/events.log"] = "848970837 server startup: ok\nTraceback (most recent call last):\n"u8.ToArray();
        box.Files["log/events.log.1"] = "848970000 boot start\n"u8.ToArray();
        box.Mac = "80b54eea38b0";
        box.Version = "v0.2.0";
    }

    private async Task<MainViewModel> CheckModeAsync()
    {
        var vm = await h.LoadedAsync();
        vm.IsCheck = true;
        return vm;
    }

    private static async Task<CheckBoxViewModel> CheckAsync(MainViewModel vm)
    {
        await vm.StartCommand.ExecuteAsync(null);
        return Assert.IsType<CheckBoxViewModel>(vm.CurrentPage);
    }

    // ---- the mode

    [Fact]
    public async Task CheckMode_ButtonSaysCheckBox_HidesRunOptions()
    {
        var vm = await h.LoadedAsync();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.IsCheck = true;

        Assert.Equal((false, false, true), (vm.IsNewBox, vm.IsUpdate, vm.IsCheck));
        Assert.Equal(("Check Box", false), (vm.MainButtonText, vm.IsRunOptionsVisible));
        Assert.Contains(nameof(MainViewModel.MainButtonText), changed);
        Assert.Contains(nameof(MainViewModel.IsRunOptionsVisible), changed);
        Assert.Contains(nameof(MainViewModel.IsUpdate), changed);
    }

    [Fact]
    public async Task CheckMode_LocationTipSaysItListsReleases()
    {
        var vm = await h.LoadedAsync();
        Assert.Null(vm.LocationToolTip);   // Set Up: the location is what gets written; no tip, as before
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.IsCheck = true;

        Assert.Equal("Lists the releases to compare with.", vm.LocationToolTip);
        Assert.Contains(nameof(MainViewModel.LocationToolTip), changed);
        vm.IsUpdate = true;
        Assert.Null(vm.LocationToolTip);
    }

    // A radio button that loses its tick sets its property false: that must not change the mode.
    [Fact]
    public async Task RadioUnticked_LeavesTheMode()
    {
        var vm = await CheckModeAsync();

        vm.IsNewBox = false;
        vm.IsUpdate = false;

        Assert.True(vm.IsCheck);
        vm.IsUpdate = true;
        Assert.Equal((false, true, false, true), (vm.IsNewBox, vm.IsUpdate, vm.IsCheck, vm.IsRunOptionsVisible));
    }

    [Fact]
    public async Task CheckMode_NeedsOnlyABox()
    {
        var vm = await h.LoadedAsync(saveSite: false);
        vm.SelectedFirmware = null;

        Assert.False(vm.StartCommand.CanExecute(null));
        vm.IsCheck = true;
        Assert.True(vm.StartCommand.CanExecute(null));
        vm.SelectedBox = null;
        Assert.False(vm.StartCommand.CanExecute(null));
    }

    // ---- the page

    [Fact]
    public async Task Page_FillsEveryLine()
    {
        PutMatchingBox();
        var page = await CheckAsync(await CheckModeAsync());

        Assert.Equal((false, true), (page.IsReading, page.HasResult));
        Assert.Equal(("80b54eea38b0", "Dev Mode: Off", "Box says: v0.2.0", ""), (page.Mac, page.DevModeText, page.BoxVersionLine, page.MpyLine));
        Assert.Equal("Matches v0.2.0", page.AppLine);
        Assert.Empty(page.AppFiles);
        Assert.Equal((false, true), (page.HasAppFiles, page.HasBoxLog));
        Assert.Equal("Same as Example Makerspace", page.LocationMatch);
        Assert.Equal("portal.example.edu · ExampleNet (WPA2) · updates on from o/r", page.LocationLine);
        Assert.Equal("Release defaults", page.HardwareLine);
        Assert.Equal(["2026-11-26 01:13:57 server startup: ok", "Traceback (most recent call last):"], page.LogLines);
    }

    // The view is shown before the read ends, so it must hear about every line that fills.
    [Fact]
    public async Task Page_TellsTheViewWhenFilled()
    {
        PutMatchingBox();
        var vm = await CheckModeAsync();
        var hold = new TaskCompletionSource();
        h.Run.Box.HoldNextRead = hold;
        var start = vm.StartCommand.ExecuteAsync(null);
        var page = Assert.IsType<CheckBoxViewModel>(vm.CurrentPage);
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        hold.SetResult();
        await start.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Superset(
            new HashSet<string?> { "IsReading", "HasResult", "Mac", "AppLine", "HasAppFiles", "LocationLine", "HardwareLine", "LogLines", "HasBoxLog" },
            changed.ToHashSet());
    }

    [Fact]
    public async Task Page_DifferingBox_SaysHow()
    {
        PutMatchingBox();
        var box = h.Run.Box;
        box.Files["config/dev_mode"] = [];
        box.Files.Remove("main.py");
        box.Files["config/wifi_config.json"] = """{"ssid": "OtherNet", "network_type": 1}"""u8.ToArray();
        box.Files["config/settings.py"] = Encoding.UTF8.GetBytes(h.Run.GitHub.SettingsPy.Replace("LED_COUNT = const(10)", "LED_COUNT = const(7)", StringComparison.Ordinal));
        box.Version = null;
        box.MpyRaw = 0x2A06;

        var page = await CheckAsync(await CheckModeAsync());

        Assert.Equal(("Dev Mode: On", "Box says: none"), (page.DevModeText, page.BoxVersionLine));
        Assert.Equal("MicroPython .mpy 6.2; v0.2.0 needs 6.3", page.MpyLine);
        Assert.Equal("1 file differs", page.AppLine);
        Assert.Equal(["main.py"], page.AppFiles);
        Assert.True(page.HasAppFiles);
        Assert.Equal("No saved location matches", page.LocationMatch);
        Assert.Equal("Custom: 1 change from v0.2.0 (LED Count)", page.HardwareLine);
    }

    [Fact]
    public async Task Page_NoFirmwareChosen_SaysChooseOne()
    {
        PutMatchingBox();
        var vm = await CheckModeAsync();
        vm.SelectedFirmware = null;

        var page = await CheckAsync(vm);

        Assert.Equal(("Choose a Firmware release to compare.", "Choose a Firmware release to compare.", ""), (page.AppLine, page.HardwareLine, page.MpyLine));
        Assert.Equal("Same as Example Makerspace", page.LocationMatch);
    }

    [Fact]
    public async Task Page_ReleaseUnreachable_SaysSo_RestStillShown()
    {
        PutMatchingBox();
        var vm = await CheckModeAsync();
        h.Run.GitHub.Offline = true;

        var page = await CheckAsync(vm);

        Assert.StartsWith("Could not get v0.2.0 to compare: ", page.AppLine);
        Assert.Equal(page.AppLine, page.HardwareLine);
        Assert.Equal("Same as Example Makerspace", page.LocationMatch);
    }

    [Fact]
    public async Task Page_BoxWithoutLog_NoLines_SaveDisabled()
    {
        PutMatchingBox();
        h.Run.Box.Files.Remove("log/events.log");
        h.Run.Box.Files.Remove("log/events.log.1");

        var page = await CheckAsync(await CheckModeAsync());

        Assert.Empty(page.LogLines);
        Assert.False(page.HasBoxLog);
        Assert.False(page.SaveBoxLogCommand.CanExecute(null));
    }

    [Fact]
    public async Task CopyMac_PutsItOnTheClipboard()
    {
        PutMatchingBox();
        var page = await CheckAsync(await CheckModeAsync());

        page.CopyMacCommand.Execute(null);

        Assert.Equal("80b54eea38b0", h.Clipboard.Text);
    }

    // ---- Save Box Log

    [Fact]
    public async Task SaveBoxLog_WritesOldThenCurrent_Unchanged()
    {
        PutMatchingBox();
        h.Run.Box.Files["log/events.log"] = [.. "2 b\n"u8, 0xFF];
        var page = await CheckAsync(await CheckModeAsync());
        var path = Path.Combine(h.Files, "box.log");
        h.Dialogs.SaveFileAnswers.Enqueue(path);

        page.SaveBoxLogCommand.Execute(null);

        Assert.Equal(("Save Box Log", "Log files (*.log)|*.log", "80b54eea38b0-box.log"), Assert.Single(h.Dialogs.SaveFiles));
        Assert.Equal([.. "848970000 boot start\n"u8, .. "2 b\n"u8, 0xFF], File.ReadAllBytes(path));
    }

    [Fact]
    public async Task SaveBoxLog_Cancelled_WritesNothing()
    {
        PutMatchingBox();
        var page = await CheckAsync(await CheckModeAsync());
        h.Dialogs.SaveFileAnswers.Enqueue(null);

        page.SaveBoxLogCommand.Execute(null);

        Assert.Empty(Directory.EnumerateFiles(h.Files));
        Assert.Empty(h.Dialogs.Informs);
    }

    [Fact]
    public async Task SaveBoxLog_CannotWrite_SaysWhy()
    {
        PutMatchingBox();
        var page = await CheckAsync(await CheckModeAsync());
        h.Dialogs.SaveFileAnswers.Enqueue(h.Files);   // a folder: cannot be written as a file

        page.SaveBoxLogCommand.Execute(null);

        var (title, text) = Assert.Single(h.Dialogs.Informs);
        Assert.Equal("Save Box Log", title);
        Assert.StartsWith("The box log could not be saved: ", text);
    }

    // ---- failures and leaving

    [Fact]
    public async Task Unplugged_ShowsFailure_TryAgainReads()
    {
        PutMatchingBox();
        var vm = await CheckModeAsync();
        h.Run.Ports.Present = false;

        await vm.StartCommand.ExecuteAsync(null);

        var failure = Assert.IsType<FailureViewModel>(vm.CurrentPage);
        Assert.Equal(("Check Box Failed", "The box was disconnected.", "Plug it back in, then press Try Again."), (failure.Heading, failure.Message, failure.NextAction));

        h.Run.Ports.Present = true;
        await failure.TryAgainCommand.ExecuteAsync(null);

        Assert.Equal("Matches v0.2.0", Assert.IsType<CheckBoxViewModel>(vm.CurrentPage).AppLine);
    }

    [Fact]
    public async Task Failure_StartOver_BackToMain_LogClosed()
    {
        var vm = await CheckModeAsync();
        h.Run.Ports.Present = false;
        await vm.StartCommand.ExecuteAsync(null);

        Assert.IsType<FailureViewModel>(vm.CurrentPage).StartOverCommand.Execute(null);

        Assert.Same(vm, vm.CurrentPage);
        var log = Assert.Single(Directory.EnumerateFiles(h.Run.Paths.Logs));
        File.Delete(log);   // closed: nothing holds it open
    }

    [Fact]
    public async Task Done_ReturnsToMain_ChoicesKept_LogNamedByMac()
    {
        PutMatchingBox();
        var vm = await CheckModeAsync();
        var box = vm.SelectedBox;

        var page = await CheckAsync(vm);
        page.DoneCommand.Execute(null);

        Assert.Same(vm, vm.CurrentPage);
        Assert.True(vm.IsCheck);
        Assert.Same(box, vm.SelectedBox);
        var log = Assert.Single(Directory.EnumerateFiles(h.Run.Paths.Logs));
        Assert.EndsWith("-80b54eea38b0.log", log);
        Assert.Equal(page.LogPath, log);
        Assert.Contains("Check Box: reading the box", File.ReadAllText(log));
    }

    // ---- card check on the page

    [Fact]
    public async Task CardCheck_UsesThePagesLog()
    {
        PutMatchingBox();
        h.Run.Box.CardUid = "23BE9603";
        var vm = await CheckModeAsync();
        var page = await CheckAsync(vm);

        await page.CardCheck.CheckCommand.ExecuteAsync(null);
        await page.DoneCommand.ExecuteAsync(null);

        Assert.Equal(("Accepted", "599692803"), (page.CardCheck.Headline, page.CardCheck.CardNumber));
        var log = Assert.Single(Directory.EnumerateFiles(h.Run.Paths.Logs));
        var text = File.ReadAllText(log);
        Assert.Contains("Card check: card read; Accepted; 60 min time limit", text);
        Assert.DoesNotContain("23BE9603", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("599692803", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leaving_CheckPage_RestartsBox()
    {
        PutMatchingBox();
        h.Run.Box.CardUid = "23BE9603";
        var vm = await CheckModeAsync();
        var page = await CheckAsync(vm);
        await page.CardCheck.CheckCommand.ExecuteAsync(null);
        Assert.True(h.Run.Box.AtRepl);
        var resets = h.Run.Box.ResetTimes.Count;

        await page.DoneCommand.ExecuteAsync(null);

        Assert.Same(vm, vm.CurrentPage);
        Assert.Equal((resets + 1, 0, false), (h.Run.Box.ResetTimes.Count, h.Run.Box.OpenLinks, h.Run.Box.AtRepl));
    }

    [Fact]
    public async Task ReadingAgain_EndsTheCardCheckFirst()
    {
        PutMatchingBox();
        h.Run.Box.CardUid = "23BE9603";
        var vm = await CheckModeAsync();
        var page = await CheckAsync(vm);
        await page.CardCheck.CheckCommand.ExecuteAsync(null);

        Assert.Null(await page.ReadAsync());   // the card check's port is closed first, so the read can open it

        Assert.Equal((0, false), (h.Run.Box.OpenLinks, h.Run.Box.AtRepl));
    }

    [Fact]
    public async Task Closing_DuringACardCheck_CancelsAndRestarts()
    {
        PutMatchingBox();
        h.Run.Box.CardUid = "23BE9603";
        var vm = await CheckModeAsync();
        var page = await CheckAsync(vm);
        h.Run.Box.CommandReceived += code =>
        {
            if (code.Contains("detect_card(", StringComparison.Ordinal))
                h.Run.Box.HoldNextRead = new TaskCompletionSource();
        };
        var check = page.CardCheck.CheckCommand.ExecuteAsync(null);
        Assert.True(page.CardCheck.IsChecking);

        Assert.True(await vm.CloseAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        Assert.True(check.IsCompleted);
        Assert.Empty(h.Dialogs.Confirms);
        Assert.Equal((0, false), (h.Run.Box.OpenLinks, h.Run.Box.AtRepl));
    }

    [Fact]
    public async Task LogCannotBeCreated_SaysWhy_StaysOnMain()
    {
        var vm = await CheckModeAsync();
        Directory.CreateDirectory(Path.GetDirectoryName(h.Run.Paths.Logs)!);
        File.WriteAllText(h.Run.Paths.Logs, "");

        await vm.StartCommand.ExecuteAsync(null);

        var (title, text) = Assert.Single(h.Dialogs.Informs);
        Assert.Equal("Check Box", title);
        Assert.StartsWith($"Cannot create the check's log in {h.Run.Paths.Logs}.", text);
        Assert.Same(vm, vm.CurrentPage);
    }

    [Fact]
    public async Task Closing_WhileReading_CancelsAndRestartsTheBox()
    {
        PutMatchingBox();
        var vm = await CheckModeAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Run.Box.CommandReceived += _ =>
        {
            if (held.TrySetResult())
                h.Run.Box.HoldNextRead = new TaskCompletionSource();   // the box is stopped; its answer never comes
        };
        var start = vm.StartCommand.ExecuteAsync(null);
        var page = Assert.IsType<CheckBoxViewModel>(vm.CurrentPage);
        await Task.WhenAny(held.Task, start).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(held.Task.IsCompleted, "the check never sent a command");
        Assert.True(page.IsReading);

        var close = await vm.CloseAsync();
        await start.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(close);
        Assert.Empty(h.Dialogs.Confirms);   // nothing to lose: a check changes nothing
        Assert.False(page.IsReading);
        Assert.Equal(2, h.Run.Box.ResetTimes.Count);   // the stop, then the restart into its app
        Assert.Equal(0, h.Run.Box.OpenLinks);
    }

    [Fact]
    public async Task Closing_AgainAfterTheWaitRanOut_ClosesAtOnce()
    {
        PutMatchingBox();
        var vm = await CheckModeAsync();
        var hung = new TaskCompletionSource();
        h.Run.Box.HoldNextRead = hung;
        h.Run.Box.HoldIgnoresCancel = true;   // a port that hangs after an unplug
        var start = vm.StartCommand.ExecuteAsync(null);

        var first = vm.CloseAsync();
        for (var i = 0; i < 200 && !first.IsCompleted; i++)
        {
            h.Run.Box.Time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(first.IsCompleted, "the first close waits at most 10 s");
        Assert.True(await first);
        var second = vm.CloseAsync();   // the window closes again once the first close said yes
        Assert.True(second.IsCompleted, "the second close must not wait again");
        Assert.True(await second);

        hung.SetResult();
        await start.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Closing_OnTheResultPage_AsksNothing()
    {
        PutMatchingBox();
        var vm = await CheckModeAsync();
        await CheckAsync(vm);

        Assert.True(await vm.CloseAsync());
        Assert.Empty(h.Dialogs.Confirms);
        Assert.Equal(2, h.Run.Box.ResetTimes.Count);
    }
}
