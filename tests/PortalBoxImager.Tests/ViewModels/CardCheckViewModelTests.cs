using PortalBoxImager.Core.Cards;
using PortalBoxImager.Tests.Fakes;
using PortalBoxImager.Tests.Runs;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

/// <summary>The Card Check panel over a FakeBox in service with card 23BE9603 on its reader.</summary>
public sealed class CardCheckViewModelTests : IAsyncDisposable
{
    private const string Uid = "23BE9603", CardNumber = "599692803", Card = "detect_card(";

    private readonly RunHarness h = new();
    private readonly FakeClipboard clipboard = new();
    private readonly CardCheckViewModel vm;
    private int started;

    public CardCheckViewModelTests()
    {
        h.PutBoxInService();
        h.Box.CardUid = Uid;
        vm = new CardCheckViewModel(() =>
        {
            started++;
            return new CardChecker(h.Services, h.Log, RunHarness.Port);
        }, clipboard);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await vm.EndAsync().WaitAsync(TimeSpan.FromSeconds(10));   // a broken End must fail the test, not hang it
        }
        finally
        {
            h.Dispose();
        }
    }

    private Task Check() => vm.CheckCommand.ExecuteAsync(null);

    /// <summary>Starts a check whose card read waits until cancelled; returns once the box has the command.</summary>
    private Task StartHeldCheck()
    {
        h.Box.CommandReceived += code =>
        {
            if (code.Contains(Card, StringComparison.Ordinal))
                h.Box.HoldNextRead = new TaskCompletionSource();
        };
        var check = Check();
        Assert.False(check.IsCompleted);
        Assert.True(vm.IsChecking);
        return check;
    }

    [Fact]
    public void Before_AnyCheck_ShowsTheIntro()
    {
        Assert.Equal(("Card Check", true, false, false), (vm.CheckButtonText, vm.ShowsIntro, vm.HasResult, vm.IsChecking));
        Assert.False(vm.CopyCardNumberCommand.CanExecute(null));
        Assert.Equal(0, started);
    }

    [Fact]
    public async Task Check_ShowsNumberAndHeadline()
    {
        await Check();

        Assert.Equal((true, true, false, false), (vm.HasResult, vm.HasCard, vm.IsChecking, vm.ShowsIntro));
        Assert.Equal((CardNumber, "UID 23BE9603"), (vm.CardNumber, vm.UidLine));
        Assert.Equal(("Accepted", "60 min time limit", true), (vm.Headline, vm.Detail, vm.IsGood));
        Assert.Equal("", vm.Status);
    }

    [Fact]
    public async Task Check_ReportsEachStage_ThenClearsIt()
    {
        var seen = new List<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CardCheckViewModel.Status))
                seen.Add(vm.Status);
        };

        await Check();

        Assert.Equal(["Joining WiFi…", "Tap a card on the box…", ""], seen);
    }

    [Fact]
    public async Task SecondPress_SaysCheckAnotherCard_AndReusesThePause()
    {
        await Check();
        Assert.Equal("Check Another Card", vm.CheckButtonText);

        await Check();

        Assert.Equal("Check Another Card", vm.CheckButtonText);
        Assert.Equal((1, 1), (started, h.Box.ResetTimes.Count));
    }

    [Theory]
    [InlineData(403, Uid, "Refused", "", true)]
    [InlineData(200, null, "No card tapped", "", false)]
    public async Task Outcomes_AreShown(int status, string? uid, string headline, string detail, bool hasCard)
    {
        h.Box.ServerStatus = status;
        h.Box.CardUid = uid;

        await Check();

        Assert.Equal((headline, detail, false, hasCard), (vm.Headline, vm.Detail, vm.IsGood, vm.HasCard));
        Assert.Equal(hasCard ? CardNumber : "", vm.CardNumber);
        Assert.Equal(hasCard ? "UID 23BE9603" : "", vm.UidLine);
    }

    [Fact]
    public async Task NoCard_ButtonStillSaysCardCheck_UntilACardIsRead()
    {
        h.Box.CardUid = null;
        await Check();
        Assert.Equal("Card Check", vm.CheckButtonText);

        h.Box.CardUid = Uid;
        await Check();
        h.Box.CardUid = null;
        await Check();

        Assert.Equal(("No card tapped", "Check Another Card"), (vm.Headline, vm.CheckButtonText));
    }

    [Fact]
    public async Task ReaderFailed_IsShown()
    {
        h.Box.ReaderFails = true;

        await Check();

        Assert.Equal(("Card reader didn't start", false, false), (vm.Headline, vm.HasCard, vm.IsGood));
    }

    [Fact]
    public async Task TestCards_Accepted_IsGood()
    {
        h.Box.Files["config/api_config.json"] = "{\"url\":\"\"}"u8.ToArray();   // 23BE9603 is one of the box's test cards

        await Check();

        Assert.Equal(("Test cards (no server)", "Accepted", true), (vm.Headline, vm.Detail, vm.IsGood));
    }

    [Fact]
    public async Task Failure_ShowsMessageAndNextAction_ButtonSaysTryAgain()
    {
        await Check();
        h.Box.DisconnectOn = Card;

        await Check();

        Assert.Equal(("Card Check Failed", "The box was disconnected. Plug it back in, then press Try Again."), (vm.Headline, vm.Detail));
        Assert.Equal((true, false, false, ""), (vm.HasResult, vm.HasCard, vm.IsGood, vm.CardNumber));
        Assert.Equal("Try Again", vm.CheckButtonText);
        Assert.True(vm.CheckCommand.CanExecute(null));
        Assert.False(vm.CopyCardNumberCommand.CanExecute(null));

        await Check();   // the cable is back

        Assert.Equal(("Accepted", "Check Another Card"), (vm.Headline, vm.CheckButtonText));
    }

    [Fact]
    public async Task LogCannotBeOpened_ShowsWhy()
    {
        var failing = new CardCheckViewModel(() => throw new IOException("The disk is full."), clipboard);

        await failing.CheckCommand.ExecuteAsync(null);

        Assert.Equal(("Card Check Failed", "The log could not be opened: The disk is full."), (failing.Headline, failing.Detail));
        Assert.Equal("Try Again", failing.CheckButtonText);
        await failing.EndAsync();
    }

    [Fact]
    public async Task Copy_PutsTheDecimalNumberOnTheClipboard()
    {
        await Check();

        Assert.True(vm.CopyCardNumberCommand.CanExecute(null));
        vm.CopyCardNumberCommand.Execute(null);

        Assert.Equal(CardNumber, clipboard.Text);
    }

    [Fact]
    public async Task NextCheck_ClearsTheLastAnswer_WhileItRuns()
    {
        await Check();

        var check = StartHeldCheck();

        Assert.Equal((false, false, "", ""), (vm.HasResult, vm.HasCard, vm.Headline, vm.UidLine));
        Assert.False(vm.CopyCardNumberCommand.CanExecute(null));
        vm.CheckCancelCommand.Execute(null);
        await check;
        Assert.Equal("Check Another Card", vm.CheckButtonText);   // a card was read before
    }

    [Fact]
    public async Task Check_RaisesChanges_ForWhatTheViewShows()
    {
        var changed = new List<string?>();
        var copyChanged = 0;
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.CopyCardNumberCommand.CanExecuteChanged += (_, _) => copyChanged++;

        await Check();

        Assert.Contains(nameof(CardCheckViewModel.HasCard), changed);
        Assert.Contains(nameof(CardCheckViewModel.ShowsIntro), changed);
        Assert.Contains(nameof(CardCheckViewModel.CheckButtonText), changed);
        Assert.True(copyChanged > 0);
    }

    [Fact]
    public async Task Cancel_GoesBackToBefore()
    {
        var check = StartHeldCheck();

        vm.CheckCancelCommand.Execute(null);
        await check;

        Assert.Equal((false, false, true, "Card Check", ""), (vm.IsChecking, vm.HasResult, vm.ShowsIntro, vm.CheckButtonText, vm.Status));
        Assert.Equal((0, true), (h.Box.OpenLinks, h.Box.AtRepl));   // paused again until the page is left
    }

    [Fact]
    public async Task Cancel_AfterAFailure_ButtonNoLongerSaysTryAgain()
    {
        h.Box.FailOn = Card;
        await Check();
        Assert.Equal("Try Again", vm.CheckButtonText);
        h.Box.FailOn = null;

        var check = StartHeldCheck();
        vm.CheckCancelCommand.Execute(null);
        await check;

        Assert.Equal(("Card Check", false), (vm.CheckButtonText, vm.HasResult));
    }

    [Fact]
    public async Task End_CancelsARunningCheck_AndRestartsTheBox()
    {
        var check = StartHeldCheck();

        await vm.EndAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(check.IsCompleted);
        Assert.False(vm.IsChecking);
        Assert.Equal((0, false), (h.Box.OpenLinks, h.Box.AtRepl));
        Assert.Equal(3, h.Box.ResetTimes.Count);   // the stop, the stop again after the cancel, one restart
    }

    [Fact]
    public async Task PressWhileEnding_StartsNoChecker()
    {
        await Check();
        var buttonStates = new List<bool>();
        vm.CheckCommand.CanExecuteChanged += (_, _) => buttonStates.Add(vm.CheckCommand.CanExecute(null));
        bool? couldPress = null;
        List<bool>? beforePress = null;
        h.Log.LineWritten += line =>
        {
            if (couldPress is null && line.EndsWith("Restarting the box.", StringComparison.Ordinal))   // End is restarting the box
            {
                couldPress = vm.CheckCommand.CanExecute(null);
                beforePress = [.. buttonStates];
                vm.CheckCommand.Execute(null);
            }
        };

        await vm.EndAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(couldPress);
        Assert.Equal((1, 0, false), (started, h.Box.OpenLinks, h.Box.AtRepl));
        Assert.Equal([false], beforePress);   // the button greyed out as End began
        Assert.True(buttonStates[^1]);        // and usable again once it is done (Read Again)
    }

    [Fact]
    public async Task End_AfterACheck_RestartsOnce_AndIsSafeTwice()
    {
        await Check();

        await vm.EndAsync();
        await vm.EndAsync();

        Assert.Equal((2, 0, false), (h.Box.ResetTimes.Count, h.Box.OpenLinks, h.Box.AtRepl));
    }

    [Fact]
    public async Task End_WithoutCheck_DoesNotTouchTheBox()
    {
        await vm.EndAsync();

        Assert.Equal((0, 0), (started, h.Box.Opens));
    }

    [Fact]
    public async Task CheckAfterEnd_StartsAFreshChecker()
    {
        await Check();
        await vm.EndAsync();

        await Check();

        Assert.Equal(("Accepted", 2, 3), (vm.Headline, started, h.Box.ResetTimes.Count));
    }
}
