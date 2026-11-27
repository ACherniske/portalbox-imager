using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Cards;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// The Card Check panel on the finish and Check Box pages: a person taps a card and sees what the
/// portal says about it. The first press makes a <see cref="CardChecker"/> with
/// <paramref name="start"/>, which pauses the box; <see cref="EndAsync"/> (when the page is left)
/// restarts it. Make it on the UI thread: status from the box moves there before it is shown.
/// </summary>
/// <param name="start">Makes the checker: the page's box, and the log it writes to.</param>
public sealed partial class CardCheckViewModel(Func<CardChecker> start, IClipboard clipboard) : ObservableObject
{
    private const string Failed = "Card Check Failed";

    private readonly SynchronizationContext? ui = SynchronizationContext.Current;
    private CardChecker? checker;

    // Whether a check has read a card, and whether the last one failed: the button's words.
    private bool answered;
    private bool failed;

    // EndAsync is closing the checker: a press now would make one nobody ends.
    private bool ending;

    /// <summary>What the box is doing while a check runs ("Joining WiFi…"), else empty.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsIntro))]
    public partial bool IsChecking { get; private set; }

    /// <summary>A check ended with an answer or a failure: <see cref="Headline"/> and <see cref="Detail"/> show it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsIntro))]
    public partial bool HasResult { get; private set; }

    /// <summary>The decimal number the portal stores for the card, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCard))]
    [NotifyCanExecuteChangedFor(nameof(CopyCardNumberCommand))]
    public partial string CardNumber { get; private set; } = "";

    /// <summary>"UID 23BE9603", or empty.</summary>
    [ObservableProperty]
    public partial string UidLine { get; private set; } = "";

    [ObservableProperty]
    public partial string Headline { get; private set; } = "";

    [ObservableProperty]
    public partial string Detail { get; private set; } = "";

    /// <summary>The card would be let in (by the server or the box's test cards).</summary>
    [ObservableProperty]
    public partial bool IsGood { get; private set; }

    public bool HasCard => CardNumber.Length > 0;

    /// <summary>Nothing to show yet: the panel says what Card Check does.</summary>
    public bool ShowsIntro => !HasResult && !IsChecking;

    /// <summary>"Card Check", then "Check Another Card" once a card was read; "Try Again" after a failure (its next action says so).</summary>
    public string CheckButtonText => failed ? "Try Again" : answered ? "Check Another Card" : "Card Check";

    private bool CanCheck() => !ending;

    [RelayCommand(CanExecute = nameof(CanCheck), IncludeCancelCommand = true)]
    private async Task CheckAsync(CancellationToken ct)
    {
        if (ending)
            return;
        IsChecking = true;
        Clear();
        try
        {
            checker ??= start();
            Show(await checker.CheckAsync(new StatusReport(this), ct));
        }
        catch (ImagerException e)
        {
            ShowFailure($"{e.Message} {e.NextAction}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowFailure($"The log could not be opened: {e.Message}");
        }
        catch (OperationCanceledException)
        {
            failed = false;
        }
        finally
        {
            Status = "";
            IsChecking = false;
            OnPropertyChanged(nameof(CheckButtonText));
        }
    }

    private void Show(CardCheckResult r)
    {
        answered |= r.CardNumber is not null;
        failed = false;
        CardNumber = r.CardNumber ?? "";
        UidLine = r.UidHex is { } uid ? $"UID {uid}" : "";
        Headline = r.Headline;
        Detail = r.Detail ?? "";
        IsGood = r.Accepted;
        HasResult = true;
    }

    private void ShowFailure(string detail)
    {
        failed = true;
        Clear();
        Headline = Failed;
        Detail = detail;
        HasResult = true;
    }

    private void Clear()
    {
        CardNumber = "";
        UidLine = "";
        Headline = "";
        Detail = "";
        IsGood = false;
        HasResult = false;
    }

    [RelayCommand(CanExecute = nameof(HasCard))]
    private void CopyCardNumber() => clipboard.SetText(CardNumber);

    /// <summary>
    /// When the page is left: cancels a check still running, then restarts the box if a check
    /// paused it, and closes its port. Safe to call twice; a later press starts a new checker.
    /// </summary>
    public async Task EndAsync()
    {
        SetEnding(true);
        try
        {
            if (CheckCommand.IsRunning)
            {
                CheckCommand.Cancel();
                await CheckCommand.ExecutionTask!;
            }

            if (checker is { } c)
            {
                checker = null;
                await c.DisposeAsync();
            }
        }
        finally
        {
            SetEnding(false);
        }
    }

    private void SetEnding(bool value)
    {
        ending = value;
        CheckCommand.NotifyCanExecuteChanged();
    }

    private void OnUi(Action update)
    {
        if (ui is null || SynchronizationContext.Current == ui)
            update();
        else
            ui.Post(_ => update(), null);
    }

    // The checker reports from whichever thread its reads end on.
    private sealed class StatusReport(CardCheckViewModel owner) : IProgress<string>
    {
        public void Report(string value) => owner.OnUi(() => owner.Status = value);
    }
}
