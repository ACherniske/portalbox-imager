using PortalBoxImager.Core.Cards;
using PortalBoxImager.Core.Checks;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Runs;

namespace PortalBoxImager.Tests.Cards;

public sealed class CardCheckerTests : IAsyncDisposable
{
    private const string Uid = "23BE9603", CardNumber = "599692803";
    private const string Wifi = "system._connect_wifi(", Card = "detect_card(";

    // "HH:mm:ss.fff " before each log line; a command's code is logged one line per line.
    private const int Stamp = 13;

    private readonly RunHarness h = new();
    private readonly List<string> lines = [];
    private readonly List<(string Line, TimeSpan At)> timed = [];
    private readonly List<(string Status, TimeSpan At)> statuses = [];
    private readonly CardChecker checker;

    public CardCheckerTests()
    {
        h.PutBoxInService();
        h.Box.CardUid = Uid;
        h.Log.LineWritten += line =>
        {
            lines.Add(line[Stamp..]);
            timed.Add((line[Stamp..], h.Time.Elapsed));
        };
        checker = new CardChecker(h.Services, h.Log, RunHarness.Port);
    }

    public async ValueTask DisposeAsync()
    {
        await checker.DisposeAsync();
        h.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<CardCheckResult> Check(CancellationToken? ct = null) =>
        checker.CheckAsync(new Reports(this), ct ?? Ct);

    private int Ran(string text) => h.Box.Commands.Count(c => c.Contains(text, StringComparison.Ordinal));

    private TimeSpan StatusAt(string status) => statuses.Last(s => s.Status == status).At;

    private TimeSpan LineAt(string start) => timed.Last(t => t.Line.StartsWith(start, StringComparison.Ordinal)).At;

    private const string PausedAgain = "Card check: the box is paused again (its output while stopping is not logged).";

    [Fact]
    public async Task FirstCheck_StopsJoinsWifiAndReads()
    {
        var r = await Check();

        Assert.Equal((CardOutcome.Accepted, CardNumber, Uid), (r.Outcome, r.CardNumber, r.UidHex));
        Assert.Single(h.Box.ResetTimes);
        Assert.Equal((1, 1), (Ran(Wifi), Ran(Card)));
        Assert.Equal(["Joining WiFi…", "Tap a card on the box…"], statuses.Select(s => s.Status));
        Assert.True(h.Box.AtRepl);
        Assert.Equal(1, h.Box.OpenLinks);
    }

    [Fact]
    public async Task SecondCheck_ReusesTheStop_NoSecondWifiJoin()
    {
        await Check();
        statuses.Clear();

        var r = await Check();

        Assert.Equal(CardOutcome.Accepted, r.Outcome);   // the WiFi from the first check is still up
        Assert.Single(h.Box.ResetTimes);
        Assert.Equal((1, 2, 1), (Ran(Wifi), Ran(Card), h.Box.Opens));
        Assert.Equal(["Tap a card on the box…"], statuses.Select(s => s.Status));
    }

    [Fact]
    public async Task WifiFails_StillReadsTheCard_Unreachable()
    {
        h.Box.WifiJoins = false;

        var r = await Check();

        Assert.Equal((CardOutcome.Unreachable, CardNumber), (r.Outcome, r.CardNumber));
        Assert.Equal(1, Ran(Card));
        Assert.Contains("Card check: WiFi did not come up.", lines);
    }

    [Fact]
    public async Task WifiNotSet_StillReadsTheCard_Unreachable()
    {
        h.Box.Files.Remove("config/wifi_config.json");

        var r = await Check();

        Assert.Equal((CardOutcome.Unreachable, CardNumber), (r.Outcome, r.CardNumber));
        Assert.Contains("Card check: the box has no WiFi settings.", lines);
    }

    [Fact]
    public async Task WifiSaidFail_ServerAnswerIsNotBelieved()
    {
        h.Box.WifiJoinsLate = true;

        var r = await Check();

        Assert.Equal(1, h.Box.Activations);   // the box did reach the server after all
        Assert.Equal((CardOutcome.Unreachable, false, CardNumber), (r.Outcome, r.Accepted, r.CardNumber));
    }

    [Fact]
    public async Task WifiFailed_StaysFailedForTheNextCheck()
    {
        h.Box.WifiJoinsLate = true;
        await Check();

        var r = await Check();

        Assert.Equal((CardOutcome.Unreachable, 1), (r.Outcome, Ran(Wifi)));
    }

    [Fact]
    public async Task LogNeverHasCardNumberOrUid()
    {
        await Check();
        h.Box.ServerStatus = 403;
        await Check();

        AssertNoCardInLog();
        Assert.Contains("Card check: card read; Accepted; 60 min time limit", lines);
        Assert.Contains("Card check: card read; Refused", lines);
    }

    [Fact]
    public async Task NoCard_LogsNoCard()
    {
        h.Box.CardUid = null;

        var r = await Check();

        Assert.Equal(CardOutcome.NoCard, r.Outcome);
        Assert.Contains("Card check: no card; No card tapped", lines);
    }

    [Fact]
    public async Task WaitsTwentySecondsForACard()
    {
        await Check();

        var wait = Assert.Single(h.Box.Commands, c => c.Contains(Card, StringComparison.Ordinal));
        Assert.Contains("_check(20000)", wait, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WifiJoin_TimesOutAfter150Seconds_AndCloses()
    {
        h.Box.QuietOn = Wifi;

        await Assert.ThrowsAsync<BoxNoAnswerException>(() => Check());

        var took = LineAt("Box went quiet") - StatusAt("Joining WiFi…");
        Assert.InRange(took, TimeSpan.FromSeconds(150), TimeSpan.FromSeconds(151));
        Assert.Equal(0, h.Box.OpenLinks);
    }

    [Fact]
    public async Task CardRead_TimesOutAfter40Seconds_AndClosesAtOnce()
    {
        h.Box.QuietOn = Card;

        await Assert.ThrowsAsync<BoxNoAnswerException>(() => Check());

        var took = LineAt("Box went quiet") - StatusAt("Tap a card on the box…");
        Assert.InRange(took, TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(41));
        Assert.Equal(0, h.Box.OpenLinks);
        Assert.Equal(2, h.Box.ResetTimes.Count);   // reset at once, so the script stops
        Assert.True(h.Box.AtRepl);                 // and stopped again: its app would act on a card on the reader
        Assert.Contains(PausedAgain, lines);
        Assert.Single(lines, l => l.StartsWith("Box output while stopping:", StringComparison.Ordinal));   // the first stop only

        await checker.EndAsync();

        Assert.Equal((3, 2), (h.Box.ResetTimes.Count, h.Box.Opens));   // End restarts it once
        Assert.False(h.Box.AtRepl);
    }

    [Fact]
    public async Task PythonError_LeavesTheBoxPaused_EndRestartsIt()
    {
        h.Box.FailOn = Card;

        await Assert.ThrowsAsync<BoxScriptException>(() => Check());

        Assert.True(h.Box.AtRepl);
        Assert.Equal((2, 0), (h.Box.ResetTimes.Count, h.Box.OpenLinks));

        await checker.EndAsync();

        Assert.Equal(3, h.Box.ResetTimes.Count);
        Assert.False(h.Box.AtRepl);
    }

    [Fact]
    public async Task PauseAgainFails_IsLogged_EndStillRestarts()
    {
        h.Box.QuietOn = Card;
        h.Box.CommandReceived += code =>
        {
            if (code.Contains(Card, StringComparison.Ordinal))
                h.Box.RefuseRepl = 1;   // the next stop's probe goes unanswered
        };

        await Assert.ThrowsAsync<BoxNoAnswerException>(() => Check());   // the check's own failure, not the stop's

        Assert.Contains(lines, l => l.StartsWith("Card check: could not stop the box at its prompt again: ", StringComparison.Ordinal));
        Assert.Equal(0, h.Box.OpenLinks);

        await checker.EndAsync();

        Assert.Equal(3, h.Box.ResetTimes.Count);
        Assert.False(h.Box.AtRepl);
    }

    [Fact]
    public async Task LateHiddenReply_AfterATimeout_IsNeverLogged()
    {
        h.Box.QuietOn = Card;
        h.Box.LateReply = true;
        await Assert.ThrowsAsync<BoxNoAnswerException>(() => Check());

        var r = await Check();
        await checker.EndAsync();

        Assert.Equal(CardOutcome.Accepted, r.Outcome);
        AssertNoCardInLog();
    }

    [Fact]
    public async Task LateHiddenReply_AfterACancel_EndThenCheckBox_IsNeverLogged()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Box.QuietOn = Card;
        h.Box.LateReply = true;
        h.Box.CommandReceived += code =>
        {
            if (code.Contains(Card, StringComparison.Ordinal))
            {
                h.Box.HoldNextRead = new TaskCompletionSource();   // waits for the reply until the cancel
                held.TrySetResult();
            }
        };

        var check = Task.Run(() => Check(cts.Token), Ct);
        await Task.WhenAny(held.Task, check).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check);
        await checker.EndAsync();
        await new BoxChecker(h.Services, h.Log).ReadAsync(RunHarness.Port, Ct);

        AssertNoCardInLog();
        Assert.Equal(0, h.Box.OpenLinks);
    }

    [Fact]
    public async Task Check_AfterDispose_Throws_DoesNotTouchTheBox()
    {
        await checker.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => Check());

        Assert.Equal(0, h.Box.Opens);
    }

    private void AssertNoCardInLog()
    {
        foreach (var text in new[] { string.Join("\n", lines), h.LogFile() })
        {
            Assert.DoesNotContain(Uid, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(CardNumber, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AfterAFailure_NextCheckStopsAgain()
    {
        h.Box.FailOn = Card;
        await Assert.ThrowsAsync<BoxScriptException>(() => Check());
        Assert.Equal(0, h.Box.OpenLinks);
        h.Box.FailOn = null;

        var r = await Check();

        Assert.Equal(CardOutcome.Accepted, r.Outcome);
        Assert.Equal((3, 2, 2), (h.Box.ResetTimes.Count, Ran(Wifi), h.Box.Opens));   // stop, stop again after the failure, stop
    }

    [Fact]
    public async Task End_RestartsOnce_AndCloses()
    {
        await Check();

        await checker.EndAsync();

        Assert.Equal(2, h.Box.ResetTimes.Count);
        Assert.False(h.Box.AtRepl);
        Assert.Equal(0, h.Box.OpenLinks);
        Assert.Contains("Card check: the box is starting its app again.", lines);
    }

    [Fact]
    public async Task End_Twice_IsSafe()
    {
        await Check();

        await checker.EndAsync();
        await checker.EndAsync();

        Assert.Equal((2, 1), (h.Box.ResetTimes.Count, h.Box.Opens));
        Assert.Equal(0, h.Box.OpenLinks);
    }

    [Fact]
    public async Task End_WithoutCheck_DoesNotTouchTheBox()
    {
        await checker.EndAsync();

        Assert.Equal((0, 0), (h.Box.Opens, h.Box.ResetTimes.Count));
    }

    [Fact]
    public async Task PortTaken_Throws_EndDoesNotTouchTheBox()
    {
        h.Box.Busy = true;

        await Assert.ThrowsAsync<PortBusyException>(() => Check());
        await checker.EndAsync();

        Assert.Equal((0, 0), (h.Box.Opens, h.Box.ResetTimes.Count));
        Assert.DoesNotContain(lines, l => l.StartsWith("Card check: could not restart", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CheckAfterEnd_StopsAgain()
    {
        await Check();
        await checker.EndAsync();

        var r = await Check();

        Assert.Equal(CardOutcome.Accepted, r.Outcome);
        Assert.Equal((3, 2), (h.Box.ResetTimes.Count, Ran(Wifi)));
    }

    [Fact]
    public async Task Unplugged_MidCheck_Throws_ThenEndCloses()
    {
        await Check();
        h.Box.DisconnectOn = Card;

        var e = await Assert.ThrowsAsync<BoxDisconnectedException>(() => Check());
        Assert.Equal("Plug it back in, then press Try Again.", e.NextAction);
        Assert.Equal(0, h.Box.OpenLinks);
        h.Ports.Present = false;

        await checker.EndAsync();   // does not throw

        Assert.Equal((1, 0), (h.Box.Opens, h.Box.OpenLinks));
        Assert.Contains(lines, l => l.StartsWith("Card check: could not restart the box: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unplugged_ThenBack_EndRestartsTheBox()
    {
        await Check();
        h.Box.DisconnectOn = Card;
        await Assert.ThrowsAsync<BoxDisconnectedException>(() => Check());

        await checker.EndAsync();

        Assert.Equal((2, 2, 0), (h.Box.ResetTimes.Count, h.Box.Opens, h.Box.OpenLinks));
        Assert.False(h.Box.AtRepl);
        Assert.DoesNotContain(lines, l => l.StartsWith("Card check: could not", StringComparison.Ordinal));   // no try on the dead link
    }

    [Fact]
    public async Task Cancelled_MidWifi_EndStillRestarts()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        h.Log.LineWritten += line =>
        {
            if (line.Contains(Wifi, StringComparison.Ordinal))   // the command is being logged, not yet sent
                cts.Cancel();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Check(cts.Token));
        Assert.Equal(0, h.Box.OpenLinks);
        Assert.True(h.Box.AtRepl);

        await checker.EndAsync();

        Assert.Equal(3, h.Box.ResetTimes.Count);
        Assert.False(h.Box.AtRepl);
        Assert.Equal(0, h.Box.OpenLinks);
    }

    [Fact]
    public async Task End_DuringACheck_WaitsForIt()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Box.HoldIgnoresCancel = true;
        h.Log.LineWritten += line =>
        {
            if (line.Contains(Card, StringComparison.Ordinal))   // the next read waits for its reply
            {
                h.Box.HoldNextRead = hold;
                held.TrySetResult();
            }
        };

        var check = Task.Run(() => Check(), Ct);
        await Task.WhenAny(held.Task, check).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.True(held.Task.IsCompleted, "the card command never ran");
        var end = checker.EndAsync();
        await Task.Delay(100, Ct);
        Assert.False(end.IsCompleted);
        hold.SetResult();

        var r = await check;
        await end;

        Assert.Equal(CardOutcome.Accepted, r.Outcome);
        Assert.Equal((2, 0), (h.Box.ResetTimes.Count, h.Box.OpenLinks));
        Assert.False(h.Box.AtRepl);
    }

    [Fact]
    public async Task Dispose_Ends()
    {
        await Check();

        await checker.DisposeAsync();

        Assert.Equal((2, 0), (h.Box.ResetTimes.Count, h.Box.OpenLinks));
    }

    private sealed class Reports(CardCheckerTests t) : IProgress<string>
    {
        public void Report(string value) => t.statuses.Add((value, t.h.Time.Elapsed));
    }
}
