using System.Text;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Fakes;
using PortalBoxImager.Tests.Profiles;

namespace PortalBoxImager.Tests.Serial;

public sealed class RawReplTests : IDisposable
{
    private const string Banner = "\r\nraw REPL; CTRL-B to exit\r\n>";
    private const string Probe = "print(\"REPL\" + \" OK\")\r";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly string dir = Directory.CreateTempSubdirectory("pbi-repl-").FullName;
    private readonly ManualTime time = new();
    private readonly ScriptedSerialLink link;
    private readonly RunLog log;
    private readonly RawRepl repl;

    public RawReplTests()
    {
        link = new ScriptedSerialLink(time);
        log = new RunLog(Path.Combine(dir, "run.log"));
        repl = new RawRepl(link, log, time);
    }

    public void Dispose()
    {
        log.Dispose();
        Directory.Delete(dir, recursive: true);
    }

    private static string Utf8AsLatin1(string s) => Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(s));

    private string LogText => string.Join("\n", log.Lines);

    private Task<string> Exec(string code) => repl.ExecAsync(new BoxCommand(code), Timeout, CancellationToken.None);

    private void AnswerRaw() => link.On("\x01", Banner);

    private void AnswerRun(string stdout, string stderr = "") =>
        link.On("\x04", "OK" + stdout + "\x04" + stderr + "\x04>", once: true);

    // ---- StopAtRepl

    [Fact]
    public async Task StopAtRepl_SendsCtrlCThenChecks()
    {
        link.On(Probe, Probe + "\nREPL OK\r\n>>> ");

        await repl.StopAtReplAsync(CancellationToken.None);

        Assert.Equal(1, link.Resets);
        var ctrlC = link.Writes.TakeWhile(w => w == "\x03").Count();
        Assert.Equal(40, ctrlC);
        Assert.Equal(["\x02", Probe], link.Writes.Skip(ctrlC));
    }

    [Fact]
    public async Task StopAtRepl_KeepsSendingCtrlCForFourSecondsWhileTheBoxTalks()
    {
        link.MaxChunk = 16;
        link.OnReset = Fixture.Text("boot", "boot-ok.txt");
        link.On(Probe, "REPL OK\r\n");

        await repl.StopAtReplAsync(CancellationToken.None);

        Assert.Equal(40, link.Writes.Count(w => w == "\x03"));
    }

    [Fact]
    public async Task StopAtRepl_AnswerSplitAcrossReads_Found()
    {
        link.MaxChunk = 2;
        link.On(Probe, "REPL OK\r\n>>> ");

        await repl.StopAtReplAsync(CancellationToken.None);
    }

    [Fact]
    public async Task StopAtRepl_NoAnswer_RaisesNoRepl()
    {
        var e = await Assert.ThrowsAsync<NoReplException>(() => repl.StopAtReplAsync(CancellationToken.None));

        Assert.Equal("The box did not stop for the installer.", e.Message);
        Assert.Equal("Unplug the box, hold its button, plug it back in, keep holding for 5 seconds, release, then press Try Again.", e.NextAction);
        Assert.InRange(time.Elapsed, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(7));
    }

    [Fact]
    public async Task StopAtRepl_EchoAloneIsNotAnAnswer()
    {
        link.On(Probe, Probe + "\n");

        await Assert.ThrowsAsync<NoReplException>(() => repl.StopAtReplAsync(CancellationToken.None));
    }

    [Fact]
    public async Task StopAtRepl_LogsWhatTheBoxPrinted()
    {
        link.OnReset = "[BOOT] PortalBox bootloader starting...\r\n";
        link.On(Probe, "REPL OK\r\n");

        await repl.StopAtReplAsync(CancellationToken.None);

        Assert.Contains("[BOOT] PortalBox bootloader starting...", LogText);
    }

    [Fact]
    public async Task StopAtRepl_WhatTheAppSentBeforeTheReset_IsNotLogged()
    {
        link.Emit("[RFID] Card detected: 23BE9603\r\n");   // printed by the running app, waiting in the bridge
        link.OnReset = "[BOOT] PortalBox bootloader starting...\r\n";
        link.On(Probe, "REPL OK\r\n");

        await repl.StopAtReplAsync(CancellationToken.None);

        Assert.DoesNotContain("23BE9603", LogText, StringComparison.Ordinal);
        Assert.Contains("Box output before the restart not logged (32 bytes)", LogText, StringComparison.Ordinal);
        Assert.Contains("[BOOT] PortalBox bootloader starting...", LogText);
    }

    [Fact]
    public async Task StopAtRepl_NothingBeforeTheReset_NoLine()
    {
        link.On(Probe, "REPL OK\r\n");

        await repl.StopAtReplAsync(CancellationToken.None);

        Assert.DoesNotContain(log.Lines, l => l.Contains("before the restart", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StopAtRepl_OutputNotLogged_LogsOnlyItsSize()
    {
        link.OnReset = "OK@@CARD 23BE9603 599692803\r\n";   // a late reply released by the reset
        link.On(Probe, "REPL OK\r\n");

        await repl.StopAtReplAsync(logOutput: false, CancellationToken.None);

        Assert.DoesNotContain("23BE9603", LogText, StringComparison.Ordinal);
        Assert.DoesNotContain("Box output while stopping:", LogText, StringComparison.Ordinal);
        Assert.Contains("Box output while stopping not logged (", LogText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StopAtRepl_OutputNotLogged_NoAnswer_StillRaisesNoRepl()
    {
        link.OnReset = "OK@@CARD 23BE9603 599692803\r\n";

        await Assert.ThrowsAsync<NoReplException>(() => repl.StopAtReplAsync(logOutput: false, CancellationToken.None));

        Assert.DoesNotContain("23BE9603", LogText, StringComparison.Ordinal);
    }

    // ---- Exec

    [Fact]
    public async Task Exec_ReturnsStdout()
    {
        AnswerRaw();
        AnswerRun("hi\r\n");

        Assert.Equal("hi\r\n", await Exec("print('hi')"));
        Assert.Equal(["\x01", "print('hi')", "\x04"], link.Writes);
    }

    [Fact]
    public async Task Exec_NoiseBeforeBanner_Ignored()
    {
        link.On("\x01", "\r\n>>> " + Banner);
        AnswerRun("1\r\n");

        Assert.Equal("1\r\n", await Exec("print(1)"));
    }

    [Fact]
    public async Task Exec_EntersRawOnlyOnce()
    {
        AnswerRaw();
        AnswerRun("a");
        AnswerRun("b");

        Assert.Equal("a", await Exec("x"));
        Assert.Equal("b", await Exec("y"));

        Assert.Single(link.Writes, w => w == "\x01");
    }

    [Fact]
    public async Task Exec_AfterLeaveRaw_EntersAgain()
    {
        AnswerRaw();
        AnswerRun("a");
        AnswerRun("b");

        await Exec("x");
        await repl.LeaveRawAsync(CancellationToken.None);
        await Exec("y");

        Assert.Equal(["\x01", "x", "\x04", "\x02", "\x01", "y", "\x04"], link.Writes);
    }

    [Fact]
    public async Task Exec_AfterStopAtRepl_EntersAgain()
    {
        AnswerRaw();
        AnswerRun("a");
        AnswerRun("b");
        link.On(Probe, "REPL OK\r\n");

        await Exec("x");
        await repl.StopAtReplAsync(CancellationToken.None);
        await Exec("y");

        Assert.Equal(2, link.Writes.Count(w => w == "\x01"));
    }

    [Fact]
    public async Task Exec_SendsCodeIn256ByteChunksWithAPauseBetween()
    {
        AnswerRaw();
        AnswerRun("");
        var code = new string('a', 600);
        var readsAfterWrites = new List<int>();
        link.OnRead = _ => readsAfterWrites.Add(link.Writes.Count);

        await Exec(code);

        Assert.Equal([256, 256, 88], link.Writes.Skip(1).SkipLast(1).Select(w => w.Length));
        Assert.Equal("\x04", link.Writes[^1]);
        Assert.Contains(2, readsAfterWrites);   // after the first chunk, before the second
        Assert.Contains(3, readsAfterWrites);   // after the second chunk, before the third
    }

    [Fact]
    public async Task Exec_SendsCodeAsUtf8()
    {
        AnswerRaw();
        AnswerRun("");

        await Exec("print('é')");

        Assert.Equal(Utf8AsLatin1("print('é')"), link.Writes[1]);
    }

    [Fact]
    public async Task Exec_StdoutIsUtf8()
    {
        AnswerRaw();
        AnswerRun(Utf8AsLatin1("é\r\n"));

        Assert.Equal("é\r\n", await Exec("print('é')"));
    }

    [Fact]
    public async Task Exec_ReplySplitAcrossReads_Reassembled()
    {
        AnswerRaw();
        AnswerRun(Utf8AsLatin1("hé\r\n"));
        link.MaxChunk = 1;

        Assert.Equal("hé\r\n", await Exec("print('hé')"));
    }

    [Fact]
    public async Task Exec_Stderr_RaisesBoxScriptException()
    {
        const string traceback = "Traceback (most recent call last):\r\n  File \"<stdin>\", line 1, in <module>\r\nOSError: [Errno 28] ENOSPC\r\n";
        AnswerRaw();
        AnswerRun("", traceback);

        var e = await Assert.ThrowsAsync<BoxScriptException>(() => Exec("f.write(b)"));

        Assert.Equal("The box reported an error.", e.Message);
        Assert.Equal("Press Try Again; Open Log has the box's message.", e.NextAction);
        Assert.Equal(traceback, e.BoxError);
        Assert.Contains("OSError: [Errno 28] ENOSPC", LogText);
    }

    [Fact]
    public async Task Exec_AfterBoxError_StaysInRaw()
    {
        AnswerRaw();
        AnswerRun("", "Traceback\r\n");
        AnswerRun("ok");

        await Assert.ThrowsAsync<BoxScriptException>(() => Exec("x"));
        Assert.Equal("ok", await Exec("y"));

        Assert.Single(link.Writes, w => w == "\x01");
    }

    [Fact]
    public async Task Exec_LogsCodeWithSecretRedacted()
    {
        AnswerRaw();
        AnswerRun("done\r\n");
        var cmd = BoxScripts.WriteWifi(Samples.Personal.Wifi);

        await repl.ExecAsync(cmd, Timeout, CancellationToken.None);

        Assert.Contains("ExampleNet", LogText);
        Assert.Contains("***", LogText);
        Assert.Contains("done", LogText);
        Assert.DoesNotContain("S3cret-pw", LogText);
        Assert.DoesNotContain("S3cret-pw", LogFile());
    }

    [Fact]
    public async Task Exec_WithLogText_LogsItInsteadOfTheCode()
    {
        AnswerRaw();
        AnswerRun("");
        var cmd = new BoxCommand("x = 'QUJDREVGR0g='") { LogText = "write /lib/x.mpy bytes 0-6 of 6" };

        await repl.ExecAsync(cmd, Timeout, CancellationToken.None);

        Assert.Contains("REPL <<< write /lib/x.mpy bytes 0-6 of 6", LogText);
        Assert.DoesNotContain("QUJDREVGR0g", LogText);
        Assert.Contains("x = 'QUJDREVGR0g='", link.Written);
    }

    // ---- Commands whose reply stays out of the log

    private const string CardReply = "@@CARD 23BE9603 599692803\r\n";

    private Task<string> ExecQuiet(string code) =>
        repl.ExecAsync(new BoxCommand(code) { LogReply = false }, Timeout, CancellationToken.None);

    private void AssertNotLogged(params string[] values)
    {
        var file = LogFile();
        foreach (var value in values)
        {
            Assert.DoesNotContain(value, LogText);
            Assert.DoesNotContain(value, file);
        }
    }

    [Fact]
    public async Task NoLogReply_Success_LogsOnlyTheLength()
    {
        AnswerRaw();
        AnswerRun(CardReply);

        Assert.Equal(CardReply, await ExecQuiet("check_card()"));

        Assert.Contains($"REPL >>> (reply not logged, {CardReply.Length} characters)", LogText);
        Assert.Contains("REPL <<< check_card()", LogText);
        AssertNotLogged("23BE9603", "599692803", "@@CARD");
    }

    [Fact]
    public async Task NoLogReply_Timeout_LogsNoBytes()
    {
        AnswerRaw();
        link.On("\x04", "OK@@CARD 23BE9603 5996", once: true);

        await Assert.ThrowsAsync<BoxNoAnswerException>(() => ExecQuiet("check_card()"));

        Assert.Contains("Box went quiet (reply not logged)", LogText);
        AssertNotLogged("23BE9603", "5996", "@@CARD");
    }

    [Fact]
    public async Task NoLogReply_PythonError_MessageKeepsOnlyTheType()
    {
        const string traceback = "Traceback (most recent call last):\r\n  File \"<stdin>\", line 1, in <module>\r\nValueError: 599692803 0x23BE9603 12345\r\n";
        AnswerRaw();
        AnswerRun("@@CARD 23BE9603\r\n", traceback);

        var e = await Assert.ThrowsAsync<BoxScriptException>(() => ExecQuiet("check_card()"));

        Assert.Equal("ValueError", e.BoxError);
        Assert.Equal("Press Try Again.", e.NextAction);
        Assert.Contains("REPL error (not logged)", LogText);
        AssertNotLogged("599692803", "23BE9603", "ValueError", "@@CARD", "12345");
    }

    [Theory]
    [InlineData("ValueError: uid 23:BE:96:03", "ValueError")]
    [InlineData("ValueError: uid 23 BE 96 03", "ValueError")]
    [InlineData("KeyError: b'#\\xbe\\x96\\x03'", "KeyError")]
    [InlineData("ValueError: [35, 190, 150, 3]", "ValueError")]
    [InlineData("ValueError: card 4660", "ValueError")]
    [InlineData("ValueError", "ValueError")]
    [InlineData("OSError: [Errno 110] ETIMEDOUT", "OSError: [Errno 110] ETIMEDOUT")]
    [InlineData("OSError: [Errno 110] ETIMEDOUT 23BE9603", "OSError")]
    [InlineData("OSError: 23:BE:96:03", "OSError")]
    [InlineData("OSError: -202", "OSError")]
    [InlineData("23 BE 96 03", "Python error")]
    public async Task NoLogReply_PythonError_AnyFormOfUidIsDropped(string lastLine, string expected)
    {
        AnswerRaw();
        AnswerRun("", "Traceback (most recent call last):\r\n  File \"<stdin>\", line 3\r\n" + lastLine + "\r\n");

        var e = await Assert.ThrowsAsync<BoxScriptException>(() => ExecQuiet("check_card()"));

        Assert.Equal(expected, e.BoxError);
    }

    [Fact]
    public async Task NoLogReply_ErrorWithNoOutput_LogsNoReplyLine()
    {
        AnswerRaw();
        AnswerRun("", "ValueError: 599692803\r\n");

        await Assert.ThrowsAsync<BoxScriptException>(() => ExecQuiet("check_card()"));

        Assert.Contains("REPL error (not logged)", LogText);
        Assert.DoesNotContain("REPL >>>", LogText);
        AssertNotLogged("599692803");
    }

    [Fact]
    public async Task NoLogReply_PythonError_LaterFailuresStillLog()
    {
        // The reply was complete, so nothing of it can arrive late.
        link.On("\x01", Banner, once: true);
        link.On("\x04", "OK\x04ValueError: 599692803\r\n\x04>", once: true);
        link.On("\x04", "OK", once: true);
        link.On("\x01", "MPY: soft reboot\r\n");

        await Assert.ThrowsAsync<BoxScriptException>(() => ExecQuiet("check_card()"));
        await Assert.ThrowsAsync<BoxNoAnswerException>(() => Exec("z"));
        await Assert.ThrowsAsync<NoReplException>(() => Exec("w"));

        Assert.Contains("MPY: soft reboot", LogText);
    }

    [Fact]
    public async Task NoLogReply_CancelledMidReply_TailNotLogged()
    {
        link.On("\x01", Banner, once: true);
        link.On("\x01", "\r\n");
        using var cts = new CancellationTokenSource();
        link.OnRead = _ =>
        {
            if (!link.Writes.Contains("\x04"))
                return;
            cts.Cancel();
            cts.Token.ThrowIfCancellationRequested();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repl.ExecAsync(new BoxCommand("check_card()") { LogReply = false }, Timeout, cts.Token));
        link.OnRead = null;
        link.Emit("OK@@CARD 23BE9603 599692803\r\n");   // the reply, still on its way

        await Assert.ThrowsAsync<NoReplException>(() => Exec("y"));

        AssertNotLogged("23BE9603", "599692803");
    }

    [Fact]
    public async Task NoLogReply_UnpluggedMidReply_TailNotLogged()
    {
        link.On("\x01", Banner, once: true);
        link.On("\x01", "\r\n");
        link.OnRead = _ =>
        {
            if (link.Writes.Contains("\x04"))
                link.Fail = new BoxDisconnectedException();
        };
        await Assert.ThrowsAsync<BoxDisconnectedException>(() => ExecQuiet("check_card()"));
        link.OnRead = null;
        link.Fail = null;
        link.Emit("OK@@CARD 23BE9603 599692803\r\n");

        await Assert.ThrowsAsync<NoReplException>(() => Exec("y"));

        AssertNotLogged("23BE9603", "599692803");
    }

    [Fact]
    public async Task NoLogReply_ReplyParsedAsUsual_NextCommandRuns()
    {
        AnswerRaw();
        link.MaxChunk = 1;
        AnswerRun(CardReply);
        AnswerRun("next\r\n");

        Assert.Equal(CardReply, await ExecQuiet("check_card()"));
        Assert.Equal("next\r\n", await Exec("y"));

        Assert.Contains("REPL >>> next", LogText);
        Assert.Single(link.Writes, w => w == "\x01");
    }

    [Fact]
    public async Task NoLogReply_LateTailAfterTimeout_NotLoggedWhenRawFails()
    {
        link.On("\x01", Banner, once: true);
        link.On("\x04", "OK@@CARD 23BE", once: true);
        link.On("\x03\x03", "9603 599692803\r\n");   // the rest of the hidden reply, late
        link.On("\x01", "MPY: soft reboot\r\n");

        await Assert.ThrowsAsync<BoxNoAnswerException>(() => ExecQuiet("check_card()"));
        await Assert.ThrowsAsync<NoReplException>(() => Exec("y"));
        await Assert.ThrowsAsync<NoReplException>(() => Exec("y"));   // a logged failure keeps it hidden

        Assert.Contains("Box did not enter raw REPL (output not logged,", LogText);
        AssertNotLogged("9603", "599692803", "soft reboot");
    }

    [Fact]
    public async Task NoLogReply_AfterRawComesBack_FailuresLogAgain()
    {
        link.On("\x01", Banner, once: true);
        link.On("\x04", "OK@@CARD", once: true);
        link.On("\x01", Banner, once: true);
        link.On("\x04", "OKback\x04\x04>", once: true);
        link.On("\x04", "OK", once: true);
        link.On("\x01", "MPY: soft reboot\r\n");

        await Assert.ThrowsAsync<BoxNoAnswerException>(() => ExecQuiet("check_card()"));
        Assert.Equal("back", await Exec("y"));
        await Assert.ThrowsAsync<BoxNoAnswerException>(() => Exec("z"));
        await Assert.ThrowsAsync<NoReplException>(() => Exec("w"));

        Assert.Contains("MPY: soft reboot", LogText);
    }

    [Fact]
    public async Task Default_StillLogsTheReply()
    {
        Assert.True(new BoxCommand("x").LogReply);
        AnswerRaw();
        AnswerRun(CardReply, "ValueError: 599692803\r\n");

        var e = await Assert.ThrowsAsync<BoxScriptException>(() => Exec("check_card()"));

        Assert.Equal("ValueError: 599692803\r\n", e.BoxError);
        Assert.Contains("REPL >>> @@CARD 23BE9603 599692803", LogText);
        Assert.Contains("REPL error: ValueError: 599692803", LogText);
    }

    private string LogFile()
    {
        using var s = new FileStream(Path.Combine(dir, "run.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return new StreamReader(s).ReadToEnd();
    }

    [Fact]
    public async Task Exec_WhenLinkThrows_RaisesBoxDisconnected()
    {
        var gone = new BoxDisconnectedException();
        link.Fail = gone;

        var e = await Assert.ThrowsAsync<BoxDisconnectedException>(() => Exec("x"));

        Assert.Same(gone, e);
    }

    [Fact]
    public async Task Exec_LinkIOException_IsDisconnected()
    {
        var io = new IOException("The device does not recognize the command.");
        link.Fail = io;

        var e = await Assert.ThrowsAsync<BoxDisconnectedException>(() => Exec("x"));

        Assert.Same(io, e.InnerException);
    }

    [Fact]
    public async Task StopAtRepl_LinkIOException_IsDisconnected()
    {
        link.Fail = new IOException("gone");

        await Assert.ThrowsAsync<BoxDisconnectedException>(() => repl.StopAtReplAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Exec_NoRawBanner_RaisesNoRepl()
    {
        link.On("\x01", "MPY: soft reboot\r\n");

        var e = await Assert.ThrowsAsync<NoReplException>(() => Exec("x"));

        Assert.Equal("The box did not stop for the installer.", e.Message);
        Assert.InRange(time.Elapsed, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3));
        Assert.Equal(["\x01"], link.Writes);
        Assert.Contains("MPY: soft reboot", LogText);
    }

    [Fact]
    public async Task Exec_BannerFromBeforeCtrlA_DoesNotCount()
    {
        link.OnReset = "raw REPL; CTRL-B to exit\r\n>";
        link.On(Probe, "REPL OK\r\n");
        await repl.StopAtReplAsync(CancellationToken.None);

        await Assert.ThrowsAsync<NoReplException>(() => Exec("x"));
    }

    [Fact]
    public async Task Exec_LateTailOfAnEarlierReply_Ignored()
    {
        AnswerRaw();
        link.On("\x04", "\x04\x04>" + "OK" + "fresh" + "\x04\x04>", once: true);

        Assert.Equal("fresh", await Exec("x"));
    }

    [Fact]
    public async Task Exec_Timeout_RaisesBoxNoAnswer()
    {
        AnswerRaw();
        link.On("\x04", "OKpartial output", once: true);

        var e = await Assert.ThrowsAsync<BoxNoAnswerException>(() => Exec("while True: pass"));

        Assert.Equal("The box stopped answering the installer.", e.Message);
        Assert.Equal("Press Try Again; Open Log has the box's last output.", e.NextAction);
        Assert.InRange(time.Elapsed, Timeout, Timeout + TimeSpan.FromSeconds(1));
        Assert.Contains("partial output", LogText);
    }

    [Fact]
    public async Task Exec_AfterTimeout_EntersRawAgain()
    {
        AnswerRaw();
        link.On("\x04", "OK", once: true);
        AnswerRun("back");

        await Assert.ThrowsAsync<BoxNoAnswerException>(() => Exec("x"));
        Assert.Equal("back", await Exec("y"));

        Assert.Equal(2, link.Writes.Count(w => w == "\x01"));
    }

    [Fact]
    public async Task Exec_Cancelled_Throws()
    {
        AnswerRaw();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repl.ExecAsync(new BoxCommand("x"), Timeout, new CancellationToken(canceled: true)));
    }

    // ---- After a cancelled or unanswered command the box's state is unknown

    /// <summary>Runs <paramref name="code"/> and cancels it once <paramref name="cancelWhen"/> holds at a read.</summary>
    private async Task CancelledExec(string code, Func<bool> cancelWhen)
    {
        using var cts = new CancellationTokenSource();
        link.OnRead = _ =>
        {
            if (!cancelWhen())
                return;
            cts.Cancel();
            cts.Token.ThrowIfCancellationRequested();   // as a real read does once cancelled
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repl.ExecAsync(new BoxCommand(code), Timeout, cts.Token));
        link.OnRead = null;
    }

    [Fact]
    public async Task Exec_CancelledWhileWaitingForReply_NextExecGetsItsOwnAnswer()
    {
        AnswerRaw();
        await CancelledExec("print('first')", () => link.Writes.Contains("\x04"));
        link.Emit("OKfirst\r\n\x04\x04>");   // the first command's reply, still on its way
        AnswerRun("second\r\n");

        Assert.Equal("second\r\n", await Exec("print('second')"));
    }

    [Fact]
    public async Task Exec_AfterCancel_InterruptsThenReentersRaw()
    {
        AnswerRaw();
        await CancelledExec("print('first')", () => link.Writes.Contains("\x04"));
        var before = link.Writes.Count;
        AnswerRun("2\r\n");

        await Exec("print(2)");

        Assert.Equal(["\x03\x03", "\x01", "print(2)", "\x04"], link.Writes.Skip(before));
    }

    [Fact]
    public async Task Exec_CancelledMidCode_NextExecStartsClean()
    {
        AnswerRaw();
        await CancelledExec(new string('a', 600), () => link.Writes.Count == 2);   // Ctrl-A and the first chunk
        var before = link.Writes.Count;
        AnswerRun("2\r\n");

        Assert.Equal("2\r\n", await Exec("print(2)"));
        Assert.Equal(["\x03\x03", "\x01", "print(2)", "\x04"], link.Writes.Skip(before));
    }

    [Fact]
    public async Task Exec_AfterTimeout_InterruptsBeforeReentering()
    {
        AnswerRaw();
        link.On("\x04", "OK", once: true);
        AnswerRun("back");

        await Assert.ThrowsAsync<BoxNoAnswerException>(() => Exec("x"));
        var before = link.Writes.Count;
        await Exec("y");

        Assert.Equal(["\x03\x03", "\x01", "y", "\x04"], link.Writes.Skip(before));
    }

    [Fact]
    public async Task Exec_InterruptsOnlyOnce_AfterRecovering()
    {
        AnswerRaw();
        await CancelledExec("print('first')", () => link.Writes.Contains("\x04"));
        AnswerRun("2\r\n");
        await Exec("print(2)");
        await repl.LeaveRawAsync(CancellationToken.None);
        var before = link.Writes.Count;
        AnswerRun("3\r\n");

        await Exec("print(3)");

        Assert.Equal(["\x01", "print(3)", "\x04"], link.Writes.Skip(before));
    }

    [Fact]
    public async Task Exec_AfterPythonError_NoInterrupt()
    {
        AnswerRaw();
        link.On("\x04", "OK\x04Traceback\x04>", once: true);
        AnswerRun("ok");

        await Assert.ThrowsAsync<BoxScriptException>(() => Exec("x"));
        await Exec("y");

        Assert.DoesNotContain("\x03\x03", link.Writes);
    }

    [Fact]
    public async Task StopAtRepl_ClearsAnEarlierCancel()
    {
        AnswerRaw();
        await CancelledExec("print('first')", () => link.Writes.Contains("\x04"));
        link.On(Probe, "REPL OK\r\n>>> ");
        await repl.StopAtReplAsync(CancellationToken.None);
        var before = link.Writes.Count;
        AnswerRun("2\r\n");

        await Exec("print(2)");

        Assert.Equal(["\x01", "print(2)", "\x04"], link.Writes.Skip(before));
    }

    [Fact]
    public async Task Exec_EmptyCode_Refused()
    {
        // A bare Ctrl-D in raw mode is a soft reset, which would restart the app.
        AnswerRaw();

        await Assert.ThrowsAsync<ArgumentException>(() => Exec(""));

        Assert.Empty(link.Writes);
    }
}
