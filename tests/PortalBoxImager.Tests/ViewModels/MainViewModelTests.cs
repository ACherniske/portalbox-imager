using PortalBoxImager.Core;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Fakes;
using PortalBoxImager.Tests.Profiles;
using PortalBoxImager.Tests.Releases;
using PortalBoxImager.Tests.Runs;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

public sealed class MainViewModelTests : IDisposable
{
    private readonly AppHarness h = new();

    public void Dispose() => h.Dispose();

    private static ScriptedStep Finishes(string mac = "aabbccddeeff") => new("Check Startup", (ctx, _) =>
    {
        ctx.Mac = mac;
        ctx.Startup = new StartupReport(StartupResult.NotRegistered, "not registered", 1);
        ctx.FinalVersion = "v0.2.0";
        return Task.CompletedTask;
    });

    private static ScriptedStep Fails(string message = "The box was disconnected.", string next = "Plug it back in, then press Try Again.") =>
        new("Install Firmware", (_, _) => throw new ImagerException(message, next));

    // --- dev mode

    [Fact]
    public async Task DevMode_Ticked_ConfirmCancelled_Unticks()
    {
        var vm = await h.LoadedAsync();
        h.Dialogs.ConfirmAnswer = false;

        vm.DevMode = true;

        Assert.False(vm.DevMode);
        var shown = Assert.Single(h.Dialogs.Confirms);
        Assert.Equal("Turn On Dev Mode?", shown.Title);
        Assert.Equal(
            "Dev mode is for a box on your workbench, not one people use. With dev mode on, the box never installs updates, does not restart itself if it freezes or loses WiFi, and does not roll back a bad update.",
            shown.Text);
        Assert.Equal(("Turn On Dev Mode", "Cancel"), (shown.Confirm, shown.Cancel));
    }

    [Fact]
    public async Task DevMode_Ticked_Confirmed_StaysTicked()
    {
        var vm = await h.LoadedAsync();

        vm.DevMode = true;

        Assert.True(vm.DevMode);
        Assert.Single(h.Dialogs.Confirms);
    }

    [Fact]
    public async Task DevMode_Unticked_AsksNothing()
    {
        var vm = await h.LoadedAsync();
        vm.DevMode = true;

        vm.DevMode = false;

        Assert.False(vm.DevMode);
        Assert.Single(h.Dialogs.Confirms);
    }

    // --- main button

    [Fact]
    public async Task MainButton_DisabledUntilFirmwareSiteAndBoxChosen()
    {
        var vm = await h.LoadedAsync();
        var (firmware, site, box) = (vm.SelectedFirmware, vm.SelectedSite, vm.SelectedBox);
        Assert.NotNull(firmware);
        Assert.NotNull(site);
        Assert.NotNull(box);
        Assert.True(vm.StartCommand.CanExecute(null));

        vm.SelectedBox = null;
        Assert.False(vm.StartCommand.CanExecute(null));
        vm.SelectedBox = box;
        Assert.True(vm.StartCommand.CanExecute(null));

        vm.SelectedFirmware = null;
        Assert.False(vm.StartCommand.CanExecute(null));
        vm.SelectedFirmware = firmware;
        Assert.True(vm.StartCommand.CanExecute(null));

        vm.SelectedSite = null;
        await vm.FirmwareRefresh;
        Assert.False(vm.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task MainButton_RaisesCanExecuteChanged_WhenAChoiceChanges()
    {
        var vm = await h.LoadedAsync();
        var raised = 0;
        vm.StartCommand.CanExecuteChanged += (_, _) => raised++;

        vm.SelectedBox = null;

        Assert.True(raised > 0);
    }

    [Fact]
    public async Task MainButton_Text_FollowsMode()
    {
        var vm = await h.LoadedAsync();
        Assert.True(vm.IsNewBox);
        Assert.Equal("Set Up Box", vm.MainButtonText);

        vm.IsUpdate = true;

        Assert.False(vm.IsNewBox);
        Assert.Equal("Update Box", vm.MainButtonText);

        vm.IsNewBox = true;

        Assert.False(vm.IsUpdate);
        Assert.Equal("Set Up Box", vm.MainButtonText);
    }

    // --- dropdowns

    [Fact]
    public async Task SiteChanged_RefreshesFirmware()
    {
        var vm = await h.LoadedAsync(saveSite: false);
        Assert.Null(vm.SelectedSite);
        Assert.Empty(vm.Firmware);
        Assert.Equal(
            "GitHub has no repository ACherniske/portalbox-firmware, or it is private. Check the repository name and token in the location's Updates tab.",
            vm.FirmwareNotice);

        vm.SelectedSite = AppHarness.Site;
        await vm.FirmwareRefresh;

        Assert.Equal(["v0.2.0"], vm.Firmware.Select(f => f.Tag));
        Assert.Equal("v0.2.0", vm.SelectedFirmware?.Tag);
        Assert.Null(vm.FirmwareNotice);
        var asked = h.Run.GitHub.Handler.Requests.Last();
        Assert.Equal("/repos/o/r/releases", asked.RequestUri!.AbsolutePath);
        Assert.Equal("ghp_example", asked.Headers.Authorization?.Parameter);
    }

    [Theory]
    [InlineData(true, new[] { "v0.3.0" })]
    [InlineData(false, new[] { "v0.3.0", "v0.2.0" })]
    public async Task Firmware_WithUpdatesOn_OffersOnlyTheLatest(bool updatesOn, string[] expected)
    {
        h.Run.GitHub.ReleasesJson = FakeGitHub.List(
            FakeGitHub.Release("v0.3.0", "2026-11-24T00:00:00Z", firmwareId: 1, bundleId: 2),
            FakeGitHub.Release("v0.2.0", "2026-11-23T00:00:00Z"));
        var vm = await h.LoadedAsync(saveSite: false);

        vm.SelectedSite = AppHarness.Site with { Ota = AppHarness.Site.Ota with { Enabled = updatesOn } };
        await vm.FirmwareRefresh;

        Assert.Equal(expected, vm.Firmware.Select(f => f.Tag));
        Assert.Equal("v0.3.0 (latest)", vm.Firmware[0].ToString());
        Assert.Equal("v0.3.0", vm.SelectedFirmware?.Tag);
    }

    [Fact]
    public async Task Firmware_Offline_ShowsCachedTagsAndTheNotice()
    {
        var vm = await h.LoadedAsync();
        await h.Run.Services.Catalog.GetAsync(FakeGitHub.Repo, "v0.2.0", null, null, TestContext.Current.CancellationToken);
        h.Run.GitHub.Offline = true;

        vm.SelectedSite = null;
        vm.SelectedSite = vm.Sites[0];
        await vm.FirmwareRefresh;

        Assert.Equal(["v0.2.0"], vm.Firmware.Select(f => f.Tag));
        Assert.Equal("v0.2.0", vm.Firmware[0].ToString());
        Assert.Equal("Offline: showing releases already downloaded.", vm.FirmwareNotice);
    }

    [Fact]
    public async Task Load_ListsSitesHardwareAndBoxes_PicksTheFirstOfEach()
    {
        h.Hardware.Save(Samples.Hardware);

        var vm = await h.LoadedAsync();

        Assert.Equal([AppHarness.Site.Id], vm.Sites.Select(s => s.Id));
        Assert.Same(vm.Sites[0], vm.SelectedSite);
        Assert.Equal(["Release Defaults", "Rev C board"], vm.Hardware.Select(c => c.Name));
        Assert.Null(vm.SelectedHardware?.Profile);
        Assert.Equal([RunHarness.Port], vm.Boxes);
        Assert.Equal(RunHarness.Port, vm.SelectedBox);
        Assert.Null(vm.BoxNotice);
    }

    [Fact]
    public async Task Boxes_Refresh_KeepsTheChosenBox_AndExplainsAnEmptyList()
    {
        var vm = await h.LoadedAsync();
        h.Run.Ports.Present = false;

        vm.RefreshBoxesCommand.Execute(null);

        Assert.Empty(vm.Boxes);
        Assert.Null(vm.SelectedBox);
        Assert.Equal("No box found. Plug one in, then press Refresh.", vm.BoxNotice);

        h.Run.Ports.NativeUsbOnly = true;
        vm.RefreshBoxesCommand.Execute(null);
        Assert.Equal("The board is plugged into its USB connector. Move the cable to the UART connector, then press Refresh.", vm.BoxNotice);

        h.Run.Ports.NativeUsbOnly = false;
        h.Run.Ports.Present = true;
        vm.RefreshBoxesCommand.Execute(null);
        Assert.Equal(RunHarness.Port, vm.SelectedBox);
        Assert.Null(vm.BoxNotice);
    }

    [Fact]
    public async Task Boxes_Refresh_KeepsTheChosenBox_WhenOthersAreListed()
    {
        var other = new BoxPort("COM3", "1A86", "7523", null, "USB-SERIAL CH340");
        h.Run.Ports.Others.Add(other);
        var vm = await h.LoadedAsync();
        Assert.Equal(RunHarness.Port, vm.SelectedBox);
        vm.SelectedBox = other;

        vm.RefreshBoxesCommand.Execute(null);

        Assert.Equal([RunHarness.Port, other], vm.Boxes);
        Assert.Equal(other, vm.SelectedBox);
    }

    // A held-back answer that is never released must fail the test, not hang the suite.
    private static readonly TimeSpan Held = TimeSpan.FromSeconds(10);

    private MainViewModel WithGatedGitHub(GatedHttpHandler gated)
    {
        var services = h.Run.Services with
        {
            Catalog = new ReleaseCatalog(new GitHubClient(new HttpClient(gated)), new ReleaseCache(h.Run.Paths)),
        };
        var vm = new MainViewModel(h.Sites, h.Hardware, services, h.Dialogs, h.Clipboard, h.Shell, h.Editors);
        return vm;
    }

    // A slow download for the hardware editor must not let a run start under the editor it then opens.
    [Fact]
    public async Task HardwareEditor_WhileGettingTheRelease_StartAndTheOtherEditorWait()
    {
        h.Sites.Save(AppHarness.Site);
        h.Hardware.Save(Samples.Hardware);
        var gated = new GatedHttpHandler(h.Run.GitHub.Handler);
        using var vm = WithGatedGitHub(gated);
        await vm.LoadAsync().WaitAsync(Held, TestContext.Current.CancellationToken);
        vm.SelectedHardware = vm.Hardware[1];
        gated.HoldPrefix = "/";
        h.Dialogs.OnEdit = e => e.CancelCommand.Execute(null);

        var editing = vm.EditHardwareCommand.ExecuteAsync(null);

        Assert.False(vm.StartCommand.CanExecute(null));
        Assert.False(vm.NewHardwareCommand.CanExecute(null));
        gated.Release();
        await editing.WaitAsync(Held, TestContext.Current.CancellationToken);
        Assert.True(vm.StartCommand.CanExecute(null));
        Assert.True(vm.NewHardwareCommand.CanExecute(null));
    }

    [Fact]
    public async Task Firmware_ALateFailureForAnEarlierSite_IsIgnored()
    {
        var gated = new GatedHttpHandler(h.Run.GitHub.Handler) { HoldPrefix = "/repos/ACherniske/" };
        using var vm = WithGatedGitHub(gated);
        var stale = vm.LoadAsync(); // no site: the default repository, held back

        vm.SelectedSite = AppHarness.Site;
        await vm.FirmwareRefresh.WaitAsync(Held, TestContext.Current.CancellationToken);
        gated.Release();
        await stale.WaitAsync(Held, TestContext.Current.CancellationToken);

        Assert.Equal(["v0.2.0"], vm.Firmware.Select(f => f.Tag));
        Assert.Null(vm.FirmwareNotice);
    }

    [Fact]
    public async Task Firmware_ALateListForAnEarlierSite_IsIgnored()
    {
        await h.Run.Services.Catalog.GetAsync(FakeGitHub.Repo, "v0.2.0", null, null, TestContext.Current.CancellationToken);
        h.Run.GitHub.Offline = true; // lists come from the cache, which cancelling does not stop
        var gated = new GatedHttpHandler(h.Run.GitHub.Handler) { HoldPrefix = "/repos/o/" };
        using var vm = WithGatedGitHub(gated);
        await vm.LoadAsync().WaitAsync(Held, TestContext.Current.CancellationToken);

        vm.SelectedSite = AppHarness.Site; // held back
        var stale = vm.FirmwareRefresh;
        vm.SelectedSite = null;
        await vm.FirmwareRefresh.WaitAsync(Held, TestContext.Current.CancellationToken);
        gated.Release();
        await stale.WaitAsync(Held, TestContext.Current.CancellationToken);

        Assert.Empty(vm.Firmware);
        Assert.Equal(
            "Cannot reach GitHub, and no releases of ACherniske/portalbox-firmware are downloaded yet. Check the internet connection.",
            vm.FirmwareNotice);
    }

    [Fact]
    public async Task UpdateLabels_NameTheChosenReleaseSiteAndHardware()
    {
        h.Hardware.Save(Samples.Hardware);
        var vm = await h.LoadedAsync();

        Assert.Equal("Load App v0.2.0", vm.LoadAppLabel);
        Assert.Equal("Replace Location Settings (Example Makerspace)", vm.ReplaceSiteLabel);
        Assert.Equal("Replace Hardware Settings (Release Defaults)", vm.ReplaceHardwareLabel);

        vm.SelectedHardware = vm.Hardware[1];

        Assert.Equal("Replace Hardware Settings (Rev C board)", vm.ReplaceHardwareLabel);
    }

    [Fact]
    public void UpdateLabels_NothingChosenYet_LeaveOutTheName()
    {
        using var vm = h.Create();

        Assert.Equal("Load App", vm.LoadAppLabel);
        Assert.Equal("Replace Location Settings", vm.ReplaceSiteLabel);
        Assert.Equal("Replace Hardware Settings (Release Defaults)", vm.ReplaceHardwareLabel);
    }

    [Fact]
    public async Task Options_Defaults()
    {
        var vm = await h.LoadedAsync();

        Assert.True(vm.Erase);
        Assert.False(vm.DevMode);
        Assert.True(vm.LoadApp);
        Assert.False(vm.ReplaceSite);
        Assert.False(vm.ReplaceHardware);
        Assert.False(vm.ReinstallFirmware);
    }

    // --- runs

    [Fact]
    public async Task Run_LogCannotBeCreated_ShowsWhy_AndStaysOnTheChoices()
    {
        h.Steps = _ => [Finishes()];
        var vm = await h.LoadedAsync();
        Directory.CreateDirectory(Path.GetDirectoryName(h.Run.Paths.Logs)!);
        File.WriteAllText(h.Run.Paths.Logs, "");

        await vm.StartCommand.ExecuteAsync(null);

        var (title, text) = Assert.Single(h.Dialogs.Informs);
        Assert.Equal("Set Up Box", title);
        Assert.StartsWith($"Cannot create the run's log in {h.Run.Paths.Logs}. Check you can write to that folder, then press Set Up Box again.", text);
        Assert.Same(vm, vm.CurrentPage);
    }

    [Fact]
    public async Task Run_PassesTheChoicesToThePlan()
    {
        h.Hardware.Save(Samples.Hardware);
        h.Steps = _ => [Finishes()];
        var vm = await h.LoadedAsync();
        vm.IsUpdate = true;
        vm.SelectedHardware = vm.Hardware[1];
        vm.ReplaceSite = true;
        vm.ReinstallFirmware = true;
        vm.DevMode = true;

        await vm.StartCommand.ExecuteAsync(null);

        var o = Assert.Single(h.Planned);
        Assert.Equal(AppHarness.Site.Id, o.Site.Id);
        Assert.Equal(Samples.Hardware.Id, o.Hardware?.Id);
        Assert.Equal(
            new RunOptions(RunMode.Update, FakeGitHub.Repo, "v0.2.0", AppHarness.Site, Samples.Hardware, RunHarness.Port,
                Erase: true, LoadApp: true, ReplaceSite: true, ReplaceHardware: false, ReinstallFirmware: true, DevMode: true),
            o with { Site = AppHarness.Site, Hardware = Samples.Hardware });
    }

    [Fact]
    public async Task Run_WithReleaseDefaults_PlansNoHardware_AndNewBoxMode()
    {
        h.Steps = _ => [Finishes()];
        var vm = await h.LoadedAsync();
        vm.Erase = false;

        await vm.StartCommand.ExecuteAsync(null);

        var o = Assert.Single(h.Planned);
        Assert.Equal(RunMode.NewBox, o.Mode);
        Assert.Null(o.Hardware);
        Assert.False(o.Erase);
    }

    [Fact]
    public async Task Run_WithoutAStepPlan_UsesTheRealPlanForTheMode()
    {
        var vm = await h.LoadedAsync();
        RunViewModel? seen = null;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentPage) && vm.CurrentPage is RunViewModel r)
                seen ??= r;
        };
        vm.IsUpdate = true;
        h.Run.Box.Files.Clear(); // no recovery.py: Reach the box refuses straight away

        await vm.StartCommand.ExecuteAsync(null);

        Assert.NotNull(seen);
        Assert.Equal(UpdatePlan.Steps(RunHarness.UpdateOptions(loadApp: true)).Select(s => s.Title), seen.Steps.Select(s => s.Title));
    }

    [Fact]
    public async Task Run_ShowsTheRunPageWhileItGoes()
    {
        var gate = new TaskCompletionSource();
        h.Steps = _ => [new ScriptedStep("Download", (_, _) => gate.Task), Finishes()];
        var vm = await h.LoadedAsync();

        var running = vm.StartCommand.ExecuteAsync(null);

        var page = Assert.IsType<RunViewModel>(vm.CurrentPage);
        Assert.Equal(["Download", "Check Startup"], page.Steps.Select(s => s.Title));
        gate.SetResult();
        await running;
        Assert.IsType<FinishViewModel>(vm.CurrentPage);
    }

    [Fact]
    public async Task Run_Succeeds_ShowsFinishPage()
    {
        h.Steps = _ => [Finishes()];
        var vm = await h.LoadedAsync();

        await vm.StartCommand.ExecuteAsync(null);

        var finish = Assert.IsType<FinishViewModel>(vm.CurrentPage);
        Assert.Equal("aabbccddeeff", finish.Mac);
        Assert.Equal("Not registered: expected for a new box.", finish.StartupMeaning);
        Assert.Equal("Running v0.2.0", finish.VersionLine);
    }

    [Fact]
    public async Task Run_Fails_ShowsFailurePage_WithMessageAndNextAction()
    {
        h.Steps = _ => [new ScriptedStep("Download"), Fails()];
        var vm = await h.LoadedAsync();

        await vm.StartCommand.ExecuteAsync(null);

        var failure = Assert.IsType<FailureViewModel>(vm.CurrentPage);
        Assert.Equal("Install Firmware Failed", failure.Heading);
        Assert.Equal("The box was disconnected.", failure.Message);
        Assert.Equal("Plug it back in, then press Try Again.", failure.NextAction);
    }

    [Fact]
    public async Task Run_Cancelled_ShowsFailurePage_SayingSo()
    {
        h.Steps = _ => [new ScriptedStep("Download", async (_, ct) => await Task.Delay(Timeout.Infinite, ct))];
        var vm = await h.LoadedAsync();

        var running = vm.StartCommand.ExecuteAsync(null);
        var page = Assert.IsType<RunViewModel>(vm.CurrentPage);
        page.CancelCommand.Execute(null);
        await running.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        var failure = Assert.IsType<FailureViewModel>(vm.CurrentPage);
        Assert.Equal("Download Stopped", failure.Heading);
        Assert.Equal("The run was cancelled.", failure.Message);
        Assert.Equal("Press Try Again to go on from Download, or Start Over.", failure.NextAction);
    }

    // --- closing the window

    private static ScriptedStep Endless(Action? stopped = null, TaskCompletionSource? started = null) => new("Download", async (_, ct) =>
    {
        started?.TrySetResult();
        try
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
        finally
        {
            await Task.Yield();
            stopped?.Invoke();
        }
    });

    [Fact]
    public async Task Close_NoRun_ClosesWithoutAsking()
    {
        var vm = await h.LoadedAsync();

        Assert.True(await vm.CloseAsync());
        Assert.Empty(h.Dialogs.Confirms);
    }

    [Fact]
    public async Task Close_WhileRunning_Declined_KeepsRunning()
    {
        h.Steps = _ => [Endless()];
        var vm = await h.LoadedAsync();
        var running = vm.StartCommand.ExecuteAsync(null);
        h.Dialogs.ConfirmAnswer = false;

        Assert.False(await vm.CloseAsync());

        var (title, _, confirm, cancel) = Assert.Single(h.Dialogs.Confirms);
        Assert.Equal(("Stop The Run?", "Stop And Close", "Keep Running"), (title, confirm, cancel));
        var page = Assert.IsType<RunViewModel>(vm.CurrentPage);
        Assert.True(page.IsRunning);
        page.CancelCommand.Execute(null);
        await running.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    // esptool is killed when its step sees the cancel; the window waits for that before it goes.
    [Fact]
    public async Task Close_WhileRunning_Confirmed_WaitsForTheStepToStop()
    {
        var stopped = false;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Steps = _ => [Endless(() => stopped = true, started)];
        var vm = await h.LoadedAsync();
        var running = vm.StartCommand.ExecuteAsync(null);
        // A cancel before the step is on a thread skips it (nothing to stop), so wait until it runs.
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        var close = await vm.CloseAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.True(close);
        Assert.True(stopped);
        await running.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Failure_TryAgain_ReusesSameRunner()
    {
        var download = new ScriptedStep("Download");
        var tries = 0;
        var flaky = new ScriptedStep("Install Firmware", (_, _) =>
            ++tries == 1 ? throw new ImagerException("Nope.", "Press Try Again.") : Task.CompletedTask);
        h.Steps = _ => [download, flaky, Finishes()];
        var vm = await h.LoadedAsync();
        await vm.StartCommand.ExecuteAsync(null);
        var failure = Assert.IsType<FailureViewModel>(vm.CurrentPage);

        await failure.TryAgainCommand.ExecuteAsync(null);

        Assert.IsType<FinishViewModel>(vm.CurrentPage);
        Assert.Single(h.Planned);
        Assert.Equal(1, download.Runs);
        Assert.Equal(2, flaky.Runs);
    }

    [Fact]
    public async Task Failure_TryAgain_IsDisabledWhileTheRunGoes()
    {
        var gate = new TaskCompletionSource();
        var tries = 0;
        h.Steps = _ => [new ScriptedStep("Install Firmware", (_, _) =>
            ++tries == 1 ? throw new ImagerException("Nope.", "Press Try Again.") : gate.Task)];
        var vm = await h.LoadedAsync();
        await vm.StartCommand.ExecuteAsync(null);
        var failure = Assert.IsType<FailureViewModel>(vm.CurrentPage);

        var again = failure.TryAgainCommand.ExecuteAsync(null);

        Assert.False(failure.TryAgainCommand.CanExecute(null));
        Assert.IsType<RunViewModel>(vm.CurrentPage);
        gate.SetResult();
        await again;
        Assert.IsType<FinishViewModel>(vm.CurrentPage);
    }

    [Fact]
    public async Task Failure_StartOver_ReturnsToMain_ChoicesKept()
    {
        h.Steps = _ => [Fails()];
        var vm = await h.LoadedAsync();
        vm.IsUpdate = true;
        vm.ReinstallFirmware = true;
        await vm.StartCommand.ExecuteAsync(null);
        var failure = Assert.IsType<FailureViewModel>(vm.CurrentPage);

        failure.StartOverCommand.Execute(null);

        Assert.Same(vm, vm.CurrentPage);
        Assert.True(vm.IsUpdate);
        Assert.True(vm.ReinstallFirmware);
        Assert.Equal(AppHarness.Site.Id, vm.SelectedSite?.Id);
    }

    [Fact]
    public async Task Finish_SetUpAnother_ReturnsToMain_ChoicesKept()
    {
        h.Steps = _ => [Finishes()];
        var vm = await h.LoadedAsync();
        vm.Erase = false;
        vm.DevMode = true;
        var firmware = vm.SelectedFirmware;
        await vm.StartCommand.ExecuteAsync(null);
        var finish = Assert.IsType<FinishViewModel>(vm.CurrentPage);

        finish.SetUpAnotherCommand.Execute(null);

        Assert.Same(vm, vm.CurrentPage);
        Assert.False(vm.Erase);
        Assert.True(vm.DevMode);
        Assert.Equal(firmware, vm.SelectedFirmware);
        Assert.Equal(AppHarness.Site.Id, vm.SelectedSite?.Id);
        Assert.Equal(RunHarness.Port, vm.SelectedBox);
        Assert.True(vm.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Finish_CopyMac_UsesClipboard()
    {
        h.Steps = _ => [Finishes()];
        var vm = await h.LoadedAsync();
        await vm.StartCommand.ExecuteAsync(null);
        var finish = Assert.IsType<FinishViewModel>(vm.CurrentPage);

        finish.CopyMacCommand.Execute(null);

        Assert.Equal("aabbccddeeff", h.Clipboard.Text);
    }

    // --- card check on the finish page

    private async Task<(MainViewModel Vm, FinishViewModel Finish)> FinishedWithACardAsync()
    {
        h.Steps = _ => [Finishes()];
        h.Run.PutBoxInService();
        h.Run.Box.CardUid = "23BE9603";
        var vm = await h.LoadedAsync();
        await vm.StartCommand.ExecuteAsync(null);
        return (vm, Assert.IsType<FinishViewModel>(vm.CurrentPage));
    }

    [Fact]
    public async Task Finish_CardCheck_AppendsToTheRenamedRunLog()
    {
        var (_, finish) = await FinishedWithACardAsync();

        await finish.CardCheck.CheckCommand.ExecuteAsync(null);
        await finish.SetUpAnotherCommand.ExecuteAsync(null);

        Assert.Equal("Accepted", finish.CardCheck.Headline);
        finish.OpenLogCommand.Execute(null);
        var log = Assert.Single(h.Shell.Opened);
        Assert.EndsWith("-aabbccddeeff.log", log);
        Assert.Equal([log], Directory.EnumerateFiles(h.Run.Paths.Logs));
        var text = File.ReadAllText(log);   // closed again: nothing holds it open
        Assert.Contains("--- Check Startup", text);
        Assert.Contains("Card check: card read; Accepted; 60 min time limit", text);
        Assert.DoesNotContain("23BE9603", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("599692803", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leaving_Finish_RestartsBox()
    {
        var (vm, finish) = await FinishedWithACardAsync();
        await finish.CardCheck.CheckCommand.ExecuteAsync(null);
        var resets = h.Run.Box.ResetTimes.Count;

        await finish.SetUpAnotherCommand.ExecuteAsync(null);

        Assert.Same(vm, vm.CurrentPage);
        Assert.Equal((resets + 1, 0, false), (h.Run.Box.ResetTimes.Count, h.Run.Box.OpenLinks, h.Run.Box.AtRepl));
    }

    [Fact]
    public async Task Leaving_Finish_WithoutACardCheck_LeavesTheBoxAlone()
    {
        var (vm, finish) = await FinishedWithACardAsync();

        await finish.SetUpAnotherCommand.ExecuteAsync(null);

        Assert.Same(vm, vm.CurrentPage);
        Assert.Equal(0, h.Run.Box.Opens);
    }

    [Fact]
    public async Task Closing_App_MidCheck_CancelsAndRestarts()
    {
        var (vm, finish) = await FinishedWithACardAsync();
        h.Run.Box.CommandReceived += code =>
        {
            if (code.Contains("detect_card(", StringComparison.Ordinal))
                h.Run.Box.HoldNextRead = new TaskCompletionSource();
        };
        var check = finish.CardCheck.CheckCommand.ExecuteAsync(null);
        Assert.True(finish.CardCheck.IsChecking);

        Assert.True(await vm.CloseAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        Assert.True(check.IsCompleted);
        Assert.Equal((0, false), (h.Run.Box.OpenLinks, h.Run.Box.AtRepl));
        Assert.Equal(3, h.Run.Box.ResetTimes.Count);   // the stop, the stop again after the cancel, one restart
    }

    [Fact]
    public async Task Closing_Again_WhileACardCheckEndHangs_ClosesAtOnce()
    {
        var (vm, finish) = await FinishedWithACardAsync();
        var hung = new TaskCompletionSource();
        h.Run.Box.HoldIgnoresCancel = true;   // a port that hangs after an unplug
        h.Run.Box.CommandReceived += code =>
        {
            if (code.Contains("detect_card(", StringComparison.Ordinal))
                h.Run.Box.HoldNextRead = hung;
        };
        var check = finish.CardCheck.CheckCommand.ExecuteAsync(null);
        Assert.True(finish.CardCheck.IsChecking);

        var first = vm.CloseAsync();   // waits up to 10 s for the check to stop
        Assert.False(first.IsCompleted);
        var second = vm.CloseAsync();  // the window closing again (after that wait, or a second click)

        Assert.True(second.IsCompleted, "the second close must not wait again");
        Assert.True(await second);

        hung.SetResult();
        await Task.WhenAll(first, check).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Closing_App_AfterACheck_RestartsTheBox()
    {
        var (vm, finish) = await FinishedWithACardAsync();
        await finish.CardCheck.CheckCommand.ExecuteAsync(null);

        Assert.True(await vm.CloseAsync());

        Assert.Equal((2, 0, false), (h.Run.Box.ResetTimes.Count, h.Run.Box.OpenLinks, h.Run.Box.AtRepl));
    }

    // --- about

    [Fact]
    public async Task About_ShowsThisBuildsAbout()
    {
        var vm = await h.LoadedAsync();

        vm.AboutCommand.Execute(null);

        var about = Assert.Single(h.Dialogs.Abouts);
        Assert.StartsWith("1.0.0", about.Version);
        about.OpenCommand.Execute(about.SourceUrl);
        Assert.Equal([about.SourceUrl], h.Shell.Opened);
    }

    // --- logs

    private string Stamp => h.Run.Time.GetLocalNow().ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Log_NamedByTimeAndPort_RenamedToTheMacAtTheFinish()
    {
        h.Steps = _ => [Finishes()];
        var vm = await h.LoadedAsync();

        await vm.StartCommand.ExecuteAsync(null);
        var finish = Assert.IsType<FinishViewModel>(vm.CurrentPage);
        finish.OpenLogCommand.Execute(null);

        var expected = Path.Combine(h.Run.Paths.Logs, $"{Stamp}-aabbccddeeff.log");
        Assert.Equal([expected], h.Shell.Opened);
        Assert.False(File.Exists(Path.Combine(h.Run.Paths.Logs, $"{Stamp}-COM7.log")));
        Assert.Contains("--- Check Startup", File.ReadAllText(expected));
    }

    [Fact]
    public async Task Log_OnFailure_KeepsThePortName_AndOpens()
    {
        h.Steps = _ => [Fails()];
        var vm = await h.LoadedAsync();

        await vm.StartCommand.ExecuteAsync(null);
        var failure = Assert.IsType<FailureViewModel>(vm.CurrentPage);
        failure.OpenLogCommand.Execute(null);

        Assert.Equal([Path.Combine(h.Run.Paths.Logs, $"{Stamp}-COM7.log")], h.Shell.Opened);
    }

    [Fact]
    public async Task Log_StartOverAfterTheMacIsKnown_RenamesIt()
    {
        h.Steps = _ => [new ScriptedStep("Write Settings", (ctx, _) => { ctx.Mac = "001122334455"; return Task.CompletedTask; }), Fails()];
        var vm = await h.LoadedAsync();
        await vm.StartCommand.ExecuteAsync(null);
        var failure = Assert.IsType<FailureViewModel>(vm.CurrentPage);

        failure.StartOverCommand.Execute(null);

        Assert.True(File.Exists(Path.Combine(h.Run.Paths.Logs, $"{Stamp}-001122334455.log")));
        Assert.False(File.Exists(Path.Combine(h.Run.Paths.Logs, $"{Stamp}-COM7.log")));
    }
}
