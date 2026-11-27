using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Cards;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// The main screen, and the window's page switcher. <see cref="CurrentPage"/> is this view model
/// (the choices), a <see cref="RunViewModel"/>, a <see cref="FinishViewModel"/> or a
/// <see cref="FailureViewModel"/>. Going back to the choices keeps every one of them.
/// Call <see cref="LoadAsync"/> once after construction, on the UI thread.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public const string DevModeTitle = "Turn On Dev Mode?";

    public const string DevModeText =
        "Dev mode is for a box on your workbench, not one people use. With dev mode on, the box never installs updates, does not restart itself if it freezes or loses WiFi, and does not roll back a bad update.";

    private readonly SiteStore sites;
    private readonly HardwareStore hardware;
    private readonly Core.Runs.Services services;
    private readonly IDialogService dialogs;
    private readonly IClipboard clipboard;
    private readonly IShell shell;
    private readonly EditorServices editors;
    private readonly Func<RunOptions, IReadOnlyList<IRunStep>> plan;
    private int listing;
    private RunViewModel? run;
    private Task<RunOutcome>? runEnd;
    private CheckBoxViewModel? check;
    private RunLog? cardLog;

    // The card check end a close started: a second close does not wait for it again.
    private Task? cardCheckEnd;
    private bool gettingRelease;

    /// <param name="plan">The steps for a run's options; by default the new-box or update plan.</param>
    public MainViewModel(
        SiteStore sites, HardwareStore hardware, Core.Runs.Services services,
        IDialogService dialogs, IClipboard clipboard, IShell shell, EditorServices editors,
        Func<RunOptions, IReadOnlyList<IRunStep>>? plan = null)
    {
        this.sites = sites;
        this.hardware = hardware;
        this.services = services;
        this.dialogs = dialogs;
        this.clipboard = clipboard;
        this.shell = shell;
        this.editors = editors;
        this.plan = plan ?? (o => o.Mode == RunMode.NewBox ? NewBoxPlan.Steps(o) : UpdatePlan.Steps(o));
        CurrentPage = this;
        IsNewBox = true;
        Erase = true;
        LoadApp = true;
    }

    [ObservableProperty]
    public partial object CurrentPage { get; private set; }

    // --- mode

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNewBox), nameof(IsUpdate), nameof(IsCheck), nameof(MainButtonText), nameof(IsRunOptionsVisible), nameof(LocationToolTip))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial BoxMode Mode { get; set; }

    // One per radio button. A button that loses its tick sets false, which leaves the mode alone.
    public bool IsNewBox
    {
        get => Mode == BoxMode.SetUp;
        set
        {
            if (value)
                Mode = BoxMode.SetUp;
        }
    }

    public bool IsUpdate
    {
        get => Mode == BoxMode.Update;
        set
        {
            if (value)
                Mode = BoxMode.Update;
        }
    }

    public bool IsCheck
    {
        get => Mode == BoxMode.Check;
        set
        {
            if (value)
                Mode = BoxMode.Check;
        }
    }

    /// <summary>Hardware and the run's ticks: they don't apply to Check Box.</summary>
    public bool IsRunOptionsVisible => Mode != BoxMode.Check;

    /// <summary>In Check mode the location only chooses the update repository whose releases are listed.</summary>
    public string? LocationToolTip => Mode == BoxMode.Check ? "Lists the releases to compare with." : null;

    public string MainButtonText => Mode switch
    {
        BoxMode.SetUp => "Set Up Box",
        BoxMode.Update => "Update Box",
        _ => "Check Box",
    };

    // --- firmware

    public ObservableCollection<FirmwareChoice> Firmware { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(NewHardwareCommand), nameof(EditHardwareCommand))]
    [NotifyPropertyChangedFor(nameof(LoadAppLabel))]
    public partial FirmwareChoice? SelectedFirmware { get; set; }

    /// <summary>Why the Firmware list is short or empty, or null.</summary>
    [ObservableProperty]
    public partial string? FirmwareNotice { get; private set; }

    /// <summary>The Firmware list's latest refresh; it starts again whenever the site changes.</summary>
    public Task FirmwareRefresh { get; private set; } = Task.CompletedTask;

    // --- site and hardware

    public ObservableCollection<SiteProfile> Sites { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(EditSiteCommand))]
    [NotifyPropertyChangedFor(nameof(ReplaceSiteLabel))]
    public partial SiteProfile? SelectedSite { get; set; }

    public ObservableCollection<HardwareChoice> Hardware { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReplaceHardwareLabel))]
    [NotifyCanExecuteChangedFor(nameof(EditHardwareCommand))]
    public partial HardwareChoice? SelectedHardware { get; set; }

    /// <summary>While a release's settings are fetched for the hardware editor, or why they could not be; else null.</summary>
    [ObservableProperty]
    public partial string? HardwareNotice { get; private set; }

    // --- box

    public ObservableCollection<BoxPort> Boxes { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial BoxPort? SelectedBox { get; set; }

    /// <summary>Why the Box list is empty, or null.</summary>
    [ObservableProperty]
    public partial string? BoxNotice { get; private set; }

    // --- options

    [ObservableProperty]
    public partial bool Erase { get; set; }

    [ObservableProperty]
    public partial bool DevMode { get; set; }

    [ObservableProperty]
    public partial bool LoadApp { get; set; }

    [ObservableProperty]
    public partial bool ReplaceSite { get; set; }

    [ObservableProperty]
    public partial bool ReplaceHardware { get; set; }

    [ObservableProperty]
    public partial bool ReinstallFirmware { get; set; }

    public string LoadAppLabel => SelectedFirmware is { } f ? $"Load App {f.Tag}" : "Load App";

    public string ReplaceSiteLabel => SelectedSite is { } s ? $"Replace Location Settings ({s.Name})" : "Replace Location Settings";

    public string ReplaceHardwareLabel => $"Replace Hardware Settings ({(SelectedHardware ?? HardwareChoice.ReleaseDefaults).Name})";

    /// <summary>Fills the lists and picks the first site, Release defaults, the first box and the latest release.</summary>
    public async Task LoadAsync()
    {
        Sites.Clear();
        foreach (var site in sites.List())
            Sites.Add(site);
        ReloadHardware(null);
        RefreshBoxes();

        var first = Sites.FirstOrDefault();
        if (first is null || first == SelectedSite)
            FirmwareRefresh = RefreshFirmwareAsync();
        else
            SelectedSite = first;
        await FirmwareRefresh;
    }

    /// <summary>Lists the boxes again, keeping the chosen one when it is still there.</summary>
    [RelayCommand]
    private void RefreshBoxes()
    {
        var previous = SelectedBox;
        var ports = services.Ports.List();
        Boxes.Clear();
        foreach (var port in ports)
            Boxes.Add(port);
        SelectedBox = (previous is null ? null : PortFinder.Match(ports, previous)) ?? ports.FirstOrDefault();
        BoxNotice = ports.Count > 0 ? null
            : services.Ports.NativeUsbOnly
                ? "The board is plugged into its USB connector. Move the cable to the UART connector, then press Refresh."
                : "No box found. Plug one in, then press Refresh.";
    }

    partial void OnSelectedSiteChanged(SiteProfile? value) => FirmwareRefresh = RefreshFirmwareAsync();

    partial void OnDevModeChanged(bool value)
    {
        if (value && !dialogs.Confirm(DevModeTitle, DevModeText, "Turn On Dev Mode", "Cancel"))
            DevMode = false;
    }

    // Check Box needs only a box: Firmware is just what it compares with, and the location only lists the releases.
    private bool CanStart =>
        SelectedBox is not null && !gettingRelease
        && (Mode == BoxMode.Check || (SelectedFirmware is not null && SelectedSite is not null));

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        if (Mode == BoxMode.Check)
        {
            await StartCheckAsync();
            return;
        }

        var options = new RunOptions(
            IsNewBox ? RunMode.NewBox : RunMode.Update,
            RepoFor(SelectedSite),
            SelectedFirmware!.Tag,
            SelectedSite!,
            SelectedHardware?.Profile,
            SelectedBox!,
            Erase,
            LoadApp,
            ReplaceSite,
            ReplaceHardware,
            ReinstallFirmware,
            DevMode);
        run?.Dispose();
        run = null;
        try
        {
            run = new RunViewModel(plan(options), options, services, clipboard);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            dialogs.Inform(MainButtonText,
                $"Cannot create the run's log in {services.Paths.Logs}. Check you can write to that folder, then press {MainButtonText} again.");
            return;
        }

        await RunToEndAsync(run);
    }

    private async Task StartCheckAsync()
    {
        check?.Dispose();
        check = null;
        var request = new CheckBoxRequest(
            SelectedBox!, SelectedFirmware?.Tag, RepoFor(SelectedSite), TokenFor(SelectedSite),
            [.. Sites], [.. Hardware.Select(c => c.Profile).OfType<HardwareProfile>()]);
        try
        {
            check = new CheckBoxViewModel(request, services, dialogs, clipboard, () => CurrentPage = this);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            dialogs.Inform(MainButtonText,
                $"Cannot create the check's log in {services.Paths.Logs}. Check you can write to that folder, then press {MainButtonText} again.");
            return;
        }

        await CheckToEndAsync(check);
    }

    /// <summary>Shows the check page while it reads; a failure shows the failure page, whose Try Again reads again.</summary>
    private async Task CheckToEndAsync(CheckBoxViewModel page)
    {
        CurrentPage = page;
        if (await page.ReadAsync() is not { } error)
            return;
        CurrentPage = new FailureViewModel(
            "Check Box Failed", error.Message, error.NextAction,
            () => CheckToEndAsync(page),
            () =>
            {
                page.Close();
                CurrentPage = this;
            },
            () => shell.Open(page.LogPath));
    }

    /// <summary>Shows the run until it ends, then its finish or failure page.</summary>
    private async Task RunToEndAsync(RunViewModel r)
    {
        CurrentPage = r;
        var outcome = await (runEnd = r.RunAsync());
        if (outcome.Success)
        {
            r.CloseLog();
            var ctx = r.Context;
            // Card Check reopens the run's log (now named by the MAC) and appends to it.
            CloseCardLog();
            var cardCheck = new CardCheckViewModel(
                () => new CardChecker(services, cardLog ??= new RunLog(r.LogPath, services.Time), ctx.Session.Port), clipboard);
            CurrentPage = new FinishViewModel(
                ctx.Mac, ctx.Startup, ctx.FinalVersion, cardCheck, clipboard,
                () =>
                {
                    CloseCardLog();
                    CurrentPage = this;
                },
                () => shell.Open(r.LogPath));
            return;
        }

        var step = outcome.FailedStep is { } i ? r.Steps[i].Title : r.CurrentStep;
        CurrentPage = outcome.Error is { } error
            ? Failure($"{step} Failed", error.Message, error.NextAction)
            : Failure($"{step} Stopped", "The run was cancelled.", $"Press Try Again to go on from {step}, or Start Over.");

        FailureViewModel Failure(string heading, string message, string next) => new(
            heading, message, next,
            () => RunToEndAsync(r),
            () =>
            {
                r.CloseLog();
                CurrentPage = this;
            },
            () => shell.Open(r.LogPath));
    }

    /// <summary>
    /// Lists the chosen site's releases. A refresh that a newer one has replaced (the site changed
    /// meanwhile) is not cancelled, since its answer can already be on the way back; it just
    /// changes nothing when it ends.
    /// </summary>
    private async Task RefreshFirmwareAsync()
    {
        var mine = ++listing;
        var site = SelectedSite;
        Firmware.Clear();
        SelectedFirmware = null;
        FirmwareNotice = "Looking for releases…";
        try
        {
            var result = await services.Catalog.ListAsync(RepoFor(site), TokenFor(site), site?.Ota.Enabled ?? false, CancellationToken.None);
            if (mine != listing)
                return;
            for (var i = 0; i < result.Tags.Count; i++)
                Firmware.Add(new FirmwareChoice(result.Tags[i], Latest: i == 0 && !result.FromCache));
            SelectedFirmware = Firmware.FirstOrDefault();
            FirmwareNotice = result.Notice;
        }
        catch (GitHubException e) when (mine == listing)
        {
            FirmwareNotice = $"{e.Message} {e.NextAction}";
        }
        catch (GitHubException)
        {
            // A newer refresh took over; its answer is the one shown.
        }
    }

    // --- about

    [RelayCommand]
    private void About() => dialogs.About(new AboutViewModel(shell));

    // --- site and hardware editors

    [RelayCommand]
    private void NewSite() => OpenSiteEditor(null);

    private bool HasSite => SelectedSite is not null;

    [RelayCommand(CanExecute = nameof(HasSite))]
    private void EditSite() => OpenSiteEditor(SelectedSite);

    private void OpenSiteEditor(SiteProfile? site)
    {
        var editor = new SiteEditorViewModel(site, sites, dialogs, editors);
        dialogs.Edit(editor);
        if (editor.SavedId is not null || editor.Deleted)
            ReloadSites(editor.SavedId);
    }

    /// <summary>Opens a <c>.pbloc</c>, asking for its passphrase again after a wrong one until it opens or the person stops.</summary>
    [RelayCommand]
    private void ImportSite()
    {
        const string title = "Import Location";
        var path = dialogs.OpenFile(title, SiteEditorViewModel.FileFilter);
        if (path is null || ReadFile(title, path) is not { } file)
            return;
        while (dialogs.Passphrase(title, $"Enter the passphrase for {Path.GetFileName(path)}.", twice: false) is { } passphrase)
        {
            try
            {
                var site = SiteExport.Read(file, passphrase);
                sites.Save(site);
                ReloadSites(site.Id);
                return;
            }
            catch (WrongPassphraseException e)
            {
                if (!dialogs.Confirm(title, $"{e.Message} {e.NextAction}", "Try Again", "Cancel"))
                    return;
            }
            catch (ImagerException e)
            {
                dialogs.Inform(title, $"{e.Message} {e.NextAction}");
                return;
            }
        }
    }

    private bool HasRelease => SelectedFirmware is not null && !gettingRelease;

    [RelayCommand(CanExecute = nameof(HasRelease))]
    private Task NewHardwareAsync() => OpenHardwareEditorAsync(null);

    private bool CanEditHardware => SelectedFirmware is not null && SelectedHardware?.Profile is not null && !gettingRelease;

    [RelayCommand(CanExecute = nameof(CanEditHardware))]
    private Task EditHardwareAsync() => OpenHardwareEditorAsync(SelectedHardware!.Profile);

    /// <summary>Gets the chosen release's pins.py and settings.py (from the cache, or downloaded with the release), then edits.</summary>
    private async Task OpenHardwareEditorAsync(HardwareProfile? build)
    {
        var tag = SelectedFirmware!.Tag;
        var site = SelectedSite;
        HardwareNotice = $"Getting {tag}'s settings…";
        ReleaseFiles files;
        SetGettingRelease(true);
        try
        {
            files = await services.Catalog.GetAsync(RepoFor(site), tag, TokenFor(site), null, CancellationToken.None);
        }
        catch (ImagerException e)
        {
            HardwareNotice = $"Could not get {tag}'s settings: {e.Message} {e.NextAction}";
            return;
        }
        finally
        {
            SetGettingRelease(false);
        }

        HardwareNotice = null;
        var editor = new HardwareEditorViewModel(build, tag, files.PinsPy, files.SettingsPy, hardware, dialogs);
        dialogs.Edit(editor);
        if (editor.SavedId is not null || editor.Deleted)
            ReloadHardware(editor.SavedId);
    }

    /// <summary>While a release is fetched for an editor, nothing else starts: no run, no second editor.</summary>
    private void SetGettingRelease(bool value)
    {
        gettingRelease = value;
        StartCommand.NotifyCanExecuteChanged();
        NewHardwareCommand.NotifyCanExecuteChanged();
        EditHardwareCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ImportHardware()
    {
        const string title = "Import Hardware Build";
        var path = dialogs.OpenFile(title, HardwareEditorViewModel.FileFilter);
        if (path is null || ReadFile(title, path) is not { } file)
            return;
        try
        {
            var build = HardwareExport.Read(file);
            hardware.Save(build);
            ReloadHardware(build.Id);
        }
        catch (ImagerException e)
        {
            dialogs.Inform(title, $"{e.Message} {e.NextAction}");
        }
    }

    /// <summary>The file's bytes, or null after telling the person why it could not be read.</summary>
    private byte[]? ReadFile(string title, string path)
    {
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            dialogs.Inform(title, $"The file could not be read: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// Lists the sites again and picks <paramref name="select"/>, or the first when it is gone or null.
    /// A saved file that cannot be read is shown, and the list stays as it was.
    /// </summary>
    private void ReloadSites(string? select)
    {
        if (Listed("Locations", sites.List) is not { } list)
            return;
        Sites.Clear();
        foreach (var site in list)
            Sites.Add(site);
        SelectedSite = list.FirstOrDefault(s => s.Id == select) ?? list.FirstOrDefault();
    }

    /// <summary>
    /// Lists the builds again and picks <paramref name="select"/>, or Release defaults when it is gone or null.
    /// A saved file that cannot be read is shown, and only Release defaults is listed.
    /// </summary>
    private void ReloadHardware(string? select)
    {
        Hardware.Clear();
        Hardware.Add(HardwareChoice.ReleaseDefaults);
        foreach (var build in Listed("Hardware Builds", hardware.List) ?? [])
            Hardware.Add(new HardwareChoice(build.Name, build));
        SelectedHardware = Hardware.FirstOrDefault(c => select is not null && c.Profile?.Id == select) ?? HardwareChoice.ReleaseDefaults;
    }

    /// <summary>The store's list, or null after showing why a saved file could not be read.</summary>
    private IReadOnlyList<T>? Listed<T>(string title, Func<IReadOnlyList<T>> list)
    {
        try
        {
            return list();
        }
        catch (ImagerException e)
        {
            dialogs.Inform(title, $"{e.Message} {e.NextAction}");
            return null;
        }
    }

    private static string? TokenFor(SiteProfile? site) => site is null || site.Ota.Token.Length == 0 ? null : site.Ota.Token;

    /// <summary>The location's update repository, or the firmware's home one.</summary>
    private static RepoRef RepoFor(SiteProfile? site) =>
        site is not null && RepoRef.TryParse(site.Ota.Repository, out var repo) ? repo : RepoRef.Default;

    /// <summary>
    /// Whether the window may close. During a run it asks first; on yes it cancels the run and
    /// waits (up to 10 s) for the running step to stop, so esptool is not left writing to the box.
    /// </summary>
    public async Task<bool> CloseAsync()
    {
        // A check changes nothing on the box: stop it without asking, so the box is restarted before the window goes.
        if (check is { IsReading: true } reading)
        {
            await reading.CancelAsync();
            return true;
        }

        // A card check paused the box: restart it (a running check is cancelled first).
        if (CurrentPage is FinishViewModel { CardCheck: var finishCard })
            return await EndCardCheckAsync(finishCard);
        if (CurrentPage is CheckBoxViewModel { CardCheck: var checkCard })
            return await EndCardCheckAsync(checkCard);

        if (run is not { IsRunning: true } r || runEnd is not { } end)
            return true;
        if (!dialogs.Confirm(
                "Stop The Run?",
                "Closing now stops the run partway. Run it again on this box afterward.",
                "Stop And Close",
                "Keep Running"))
            return false;
        r.CancelCommand.Execute(null);
        try
        {
            await end.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (TimeoutException)
        {
            // A step that ignores the cancel must not keep the window open for ever.
        }

        return true;
    }

    // Waits up to 10 s: a port that hangs must not keep the window open for ever. When an earlier
    // close is still waiting on (or gave up on) the end, the window closes at once: waiting again
    // would start over each time the window closes after that wait.
    private async Task<bool> EndCardCheckAsync(CardCheckViewModel cardCheck)
    {
        if (cardCheckEnd is { IsCompleted: false })
            return true;
        cardCheckEnd = cardCheck.EndAsync();
        try
        {
            await cardCheckEnd.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (TimeoutException)
        {
            // The box stays paused until it is power-cycled (the README says so).
        }

        return true;
    }

    private void CloseCardLog()
    {
        cardLog?.Dispose();
        cardLog = null;
    }

    public void Dispose()
    {
        run?.Dispose();
        check?.Dispose();
        CloseCardLog();
    }
}
