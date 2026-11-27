using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Cards;
using PortalBoxImager.Core.Checks;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// The Check Box page: what one read of the box found, compared with the chosen release and the
/// saved locations and builds. The check has its own log, <c>logs\&lt;stamp&gt;-&lt;port&gt;.log</c>,
/// named by the MAC when the page closes. Call <see cref="ReadAsync"/> on the UI thread.
/// </summary>
public sealed partial class CheckBoxViewModel : ObservableObject, IDisposable
{
    private const string ChooseRelease = "Choose a Firmware release to compare.";
    private const string LogFilter = "Log files (*.log)|*.log";

    private readonly CheckBoxRequest request;
    private readonly Core.Runs.Services services;
    private readonly IDialogService dialogs;
    private readonly IClipboard clipboard;
    private readonly Action done;
    private readonly RunLog log;
    private readonly string stamp;
    private CancellationTokenSource? cancel;
    private Task? reading;
    private byte[]? eventsLog, eventsLogOld;
    private bool closed;

    /// <param name="done">Shows the main screen again (after the page has closed its log).</param>
    /// <exception cref="IOException">The log cannot be created.</exception>
    /// <exception cref="UnauthorizedAccessException">The log cannot be created.</exception>
    public CheckBoxViewModel(
        CheckBoxRequest request, Core.Runs.Services services, IDialogService dialogs, IClipboard clipboard, Action done)
    {
        this.request = request;
        this.services = services;
        this.dialogs = dialogs;
        this.clipboard = clipboard;
        this.done = done;
        stamp = services.Time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        LogPath = Path.Combine(services.Paths.Logs, $"{stamp}-{request.Port.PortName}.log");
        log = new RunLog(LogPath, services.Time);
        CardCheck = new CardCheckViewModel(() => new CardChecker(services, log, request.Port), clipboard);
    }

    public string LogPath { get; private set; }

    [ObservableProperty]
    public partial bool IsReading { get; private set; }

    [ObservableProperty]
    public partial bool HasResult { get; private set; }

    [ObservableProperty]
    public partial string Mac { get; private set; } = "";

    /// <summary>"Dev Mode: On" or "Dev Mode: Off".</summary>
    [ObservableProperty]
    public partial string DevModeText { get; private set; } = "";

    /// <summary>The version the box recorded: "Box says: v0.2.0", or "Box says: none" after a cable load.</summary>
    [ObservableProperty]
    public partial string BoxVersionLine { get; private set; } = "";

    /// <summary>Empty unless the box's MicroPython cannot run the release's app.</summary>
    [ObservableProperty]
    public partial string MpyLine { get; private set; } = "";

    [ObservableProperty]
    public partial string AppLine { get; private set; } = "";

    /// <summary>The app files that differ from the release, when one was compared.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAppFiles))]
    public partial IReadOnlyList<string> AppFiles { get; private set; } = [];

    public bool HasAppFiles => AppFiles.Count > 0;

    /// <summary>"Same as &lt;location&gt;" or "No saved location matches".</summary>
    [ObservableProperty]
    public partial string LocationMatch { get; private set; } = "";

    [ObservableProperty]
    public partial string LocationLine { get; private set; } = "";

    [ObservableProperty]
    public partial string HardwareLine { get; private set; } = "";

    /// <summary>The last 50 lines of the box's event log, times in local time.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> LogLines { get; private set; } = [];

    /// <summary>Reads the box (again). Null when the page is filled or the read was cancelled; else why it failed.</summary>
    public async Task<ImagerException?> ReadAsync()
    {
        await CardCheck.EndAsync();   // a paused box holds the port
        cancel?.Dispose();
        cancel = new CancellationTokenSource();
        IsReading = true;
        HasResult = false;
        var task = ReadCoreAsync(cancel.Token);
        reading = task;
        try
        {
            return await task;
        }
        finally
        {
            IsReading = false;
        }
    }

    /// <summary>
    /// Stops a read in progress and waits (up to 10 s) for the box to be restarted. Once a read
    /// was cancelled, asking again returns at once: closing the window a second time must not
    /// wait another 10 s for a port that hangs.
    /// </summary>
    public async Task CancelAsync()
    {
        if (reading is not { IsCompleted: false } r || cancel!.IsCancellationRequested)
            return;
        await cancel.CancelAsync();
        try
        {
            await r.WaitAsync(TimeSpan.FromSeconds(10), services.Time);
        }
        catch (TimeoutException)
        {
            // A box that ignores the cancel must not keep the window open for ever.
        }
    }

    private async Task<ImagerException?> ReadCoreAsync(CancellationToken ct)
    {
        try
        {
            var result = await new BoxChecker(services, log).ReadAsync(request.Port, ct);
            var (release, releaseError) = await ReleaseAsync(ct);
            Show(result, release, releaseError);
            return null;
        }
        catch (ImagerException e)
        {
            log.Write($"Check Box failed: {e.Message}");
            return e;
        }
        catch (OperationCanceledException)
        {
            log.Write("Check Box cancelled.");
            return null;
        }
    }

    private async Task<(ReleaseFiles? Release, string? Error)> ReleaseAsync(CancellationToken ct)
    {
        if (request.Tag is not { } tag)
            return (null, null);
        try
        {
            return (await services.Catalog.GetAsync(request.Repo, tag, request.Token, null, ct), null);
        }
        catch (ImagerException e)
        {
            log.Write($"Check Box: could not get {tag}: {e.Message}");
            return (null, $"Could not get {tag} to compare: {e.Message} {e.NextAction}");
        }
    }

    private void Show(BoxCheckResult r, ReleaseFiles? release, string? releaseError)
    {
        Mac = r.Mac;
        DevModeText = r.Box.DevMode ? "Dev Mode: On" : "Dev Mode: Off";
        BoxVersionLine = $"Box says: {r.Box.Version ?? "none"}";
        if (release is not null)
        {
            var app = AppCheck.Compare(r.Box, release.Bundle);
            AppLine = app.Summary(release.Tag);
            AppFiles = app.Differ;
            MpyLine = r.Box.MpyVersion == release.Bundle.Mpy ? "" : $"MicroPython .mpy {r.Box.MpyVersion}; {release.Tag} needs {release.Bundle.Mpy}";
        }
        else
        {
            AppLine = releaseError ?? ChooseRelease;
            AppFiles = [];
            MpyLine = "";
        }

        HardwareLine = releaseError ?? HardwareCheck.Describe(r.PinsPy, r.SettingsPy, release, request.Builds);
        LocationMatch = LocationCheck.Match(r.Location, request.Sites) is { } site ? $"Same as {site.Name}" : "No saved location matches";
        LocationLine = LocationCheck.Describe(r.Location);
        eventsLog = r.EventsLog;
        eventsLogOld = r.EventsLogOld;
        LogLines = BoxLogLines.Tail(Encoding.UTF8.GetString(r.EventsLog ?? []), 50, services.Time.LocalTimeZone);
        log.Write($"Check Box: app {AppLine}; location {LocationMatch}; hardware {HardwareLine}.");
        HasResult = true;
        OnPropertyChanged(nameof(HasBoxLog));
        SaveBoxLogCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void CopyMac() => clipboard.SetText(Mac);

    /// <summary>Whether the box has an event log to show and save.</summary>
    public bool HasBoxLog => eventsLog is not null || eventsLogOld is not null;

    /// <summary>Saves <c>events.log.1</c> then <c>events.log</c> (the box rotates at 16 KB) as one file, byte for byte.</summary>
    [RelayCommand(CanExecute = nameof(HasBoxLog))]
    private void SaveBoxLog()
    {
        const string title = "Save Box Log";
        if (dialogs.SaveFile(title, LogFilter, $"{Mac}-box.log") is not { } path)
            return;
        try
        {
            File.WriteAllBytes(path, [.. eventsLogOld ?? [], .. eventsLog ?? []]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            dialogs.Inform(title, $"The box log could not be saved: {e.Message}");
        }
    }

    /// <summary>Card Check on this page's box, writing to this page's log.</summary>
    public CardCheckViewModel CardCheck { get; }

    [RelayCommand]
    private async Task DoneAsync()
    {
        await CardCheck.EndAsync();
        Close();
        done();
    }

    /// <summary>Closes the check's log and names it by the MAC, once the box answered. Safe to call twice.</summary>
    public void Close()
    {
        if (closed)
            return;
        closed = true;
        log.Dispose();
        if (Mac.Length == 0)
            return;
        var named = Path.Combine(Path.GetDirectoryName(LogPath)!, $"{stamp}-{Mac}.log");
        try
        {
            File.Move(LogPath, named);
            LogPath = named;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The port-named log is still complete; only its name is less helpful.
        }
    }

    public void Dispose()
    {
        cancel?.Cancel();
        Close();
        cancel?.Dispose();
    }
}
