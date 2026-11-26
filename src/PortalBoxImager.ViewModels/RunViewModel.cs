using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// One run on screen: the checklist, the running step's status and progress, the log lines for
/// the Activity Log, and Cancel. It owns the run's <see cref="StepRunner"/>, so running it again after a
/// failure is Try again. Steps report from the thread pool; their updates move to the thread that
/// made this view model (the UI thread) before they touch anything bound.
/// The log is <c>logs\&lt;yyyyMMdd-HHmmss&gt;-&lt;port&gt;.log</c> until it is closed, then named
/// after the box's MAC when the run found it.
/// </summary>
public sealed partial class RunViewModel : ObservableObject, IProgress<StepProgress>, IDisposable
{
    private readonly SynchronizationContext? ui = SynchronizationContext.Current;
    private readonly StepRunner runner;
    private readonly RunLog log;
    private readonly IClipboard clipboard;
    private readonly string stamp;
    private CancellationTokenSource? cancel;
    private bool closed;

    public RunViewModel(IReadOnlyList<IRunStep> steps, RunOptions options, Core.Runs.Services services, IClipboard clipboard)
    {
        this.clipboard = clipboard;
        stamp = services.Time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        LogPath = Path.Combine(services.Paths.Logs, $"{stamp}-{options.Port.PortName}.log");
        log = new RunLog(LogPath, services.Time);
        log.LineWritten += line => OnUi(() => Details.Add(line));
        runner = new StepRunner(steps);
        runner.StepChanged += OnStepChanged;
        Steps = [.. steps.Select(s => new StepRow(s.Title))];
        Context = new RunContext(options, services, log, this);
    }

    public IReadOnlyList<StepRow> Steps { get; }

    /// <summary>What the steps found out: the MAC, the startup report, the version the box ended on.</summary>
    public RunContext Context { get; }

    /// <summary>Where the log is now.</summary>
    public string LogPath { get; private set; }

    /// <summary>The log lines so far, for the Activity Log.</summary>
    public ObservableCollection<string> Details { get; } = [];

    /// <summary>Puts the log lines so far on the clipboard, one per line.</summary>
    [RelayCommand]
    private void CopyLog() =>
        clipboard.SetText(string.Concat(Details.Select(line => line + Environment.NewLine)));

    /// <summary>The title of the step that ran last.</summary>
    [ObservableProperty]
    public partial string? CurrentStep { get; private set; }

    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    /// <summary>0-100, or null when the step cannot tell.</summary>
    [ObservableProperty]
    public partial double? Percent { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    public partial bool IsRunning { get; private set; }

    /// <summary>Runs from the first step not done yet.</summary>
    public async Task<RunOutcome> RunAsync()
    {
        using var cts = new CancellationTokenSource();
        cancel = cts;
        IsRunning = true;
        try
        {
            return await runner.RunAsync(Context, cts.Token);
        }
        finally
        {
            cancel = null;
            IsRunning = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel() => cancel?.Cancel();

    void IProgress<StepProgress>.Report(StepProgress value) => OnUi(() =>
    {
        Status = value.Status;
        Percent = value.Percent;
    });

    /// <summary>
    /// Closes the log; once the run knows the box's MAC, the file takes the MAC's name in place of
    /// the port's (left as it is if that name is taken or the file cannot move). Safe to call again.
    /// </summary>
    public void CloseLog()
    {
        if (closed)
            return;
        closed = true;
        log.Dispose();
        if (Context.Mac is not { } mac)
            return;
        var named = Path.Combine(Path.GetDirectoryName(LogPath)!, $"{stamp}-{mac}.log");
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
        CloseLog();
    }

    private void OnStepChanged(int index, StepStatus status)
    {
        Steps[index].Status = status;
        if (status != StepStatus.Running)
            return;
        CurrentStep = Steps[index].Title;
        Status = $"{CurrentStep}…";
        Percent = null;
    }

    private void OnUi(Action update)
    {
        if (ui is null || SynchronizationContext.Current == ui)
            update();
        else
            ui.Post(_ => update(), null);
    }
}
