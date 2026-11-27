using System.Text;
using System.Text.Json;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Cards;
using PortalBoxImager.Tests.Box;
using PortalBoxImager.Tests.Fakes;
using PortalBoxImager.Tests.Runs;

namespace PortalBoxImager.Tests.Cards;

/// <summary>
/// The card scripts run under CPython against the stubs in Fixtures/pybox (set up through
/// <c>_pybox.json</c>), and the <see cref="FakeBox"/> answers them as they do.
/// </summary>
public sealed class CardScriptsTests : IDisposable
{
    private const string Uid = "23BE9603", Card = "599692803";
    private const string Accepts60 = """{"equipment": {"timeout": 60}}""";

    private static readonly int[] UidBytes = [0x23, 0xBE, 0x96, 0x03];
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan ReplWait = TimeSpan.FromSeconds(15);

    private readonly string root = Directory.CreateTempSubdirectory("pbi-card-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void Put(string path, string text)
    {
        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text, new UTF8Encoding(false));
    }

    private bool BoxHas(string path) => Path.Exists(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>A set-up box: server address and WiFi saved, a card on the reader, the server accepting it.</summary>
    private void PutBox(object? ctl = null, string? url = "https://portal.example.edu", bool wifi = true)
    {
        if (url is not null)
            Put("config/api_config.json", JsonSerializer.Serialize(new { url }));
        if (wifi)
            Put("config/wifi_config.json", """{"ssid": "Café", "network_type": 1, "psk_encrypted": "x"}""");
        Put("_pybox.json", JsonSerializer.Serialize(ctl ?? Ctl()));
    }

    private static Dictionary<string, object?> Ctl(object? activate = null, object? deactivate = null) => new()
    {
        ["cards"] = new[] { UidBytes },
        ["server"] = new Dictionary<string, object?>
        {
            ["activate"] = activate ?? new object[] { new object[] { 200, Accepts60 } },
            ["deactivate"] = deactivate ?? new object[] { new object[] { 200, "" } },
        },
    };

    private static Dictionary<string, object?> With(string key, object? value)
    {
        var ctl = Ctl();
        ctl[key] = value;
        return ctl;
    }

    private static object?[] Replies(params object?[] replies) => replies;

    private static object Reply(int status, string body = "") => new object[] { status, body };

    private PyRun RunOk(params BoxCommand[] commands)
    {
        var run = Python.RunBox(root, commands);
        Assert.True(run.ExitCode == 0, run.Stderr);
        return run;
    }

    /// <summary>WiFi, then one card check; the parsed result and the stubs' record of what ran.</summary>
    private (CardCheckResult Result, IReadOnlyList<string> Stub) Check()
    {
        var run = RunOk(CardScripts.SetUpWifi(), CardScripts.CheckCard(Wait));
        return (CardCheckResult.Parse(run.Stdout), Stubs(run));
    }

    private static IReadOnlyList<string> Stubs(PyRun run) =>
        run.Marked.Where(m => m.StartsWith("STUB ", StringComparison.Ordinal)).Select(m => m[5..]).ToList();

    private static int Calls(IReadOnlyList<string> stub, string name) =>
        stub.Count(s => s.StartsWith("call " + name + " ", StringComparison.Ordinal));

    // ---- the script text

    [Fact]
    public void CheckCard_UsesDetectNotRead_AndNoLogReply()
    {
        var cmd = CardScripts.CheckCard(Wait);

        Assert.Contains("detect_card(", cmd.Code);
        Assert.DoesNotContain("read_card(", cmd.Code);
        Assert.False(cmd.LogReply);
        Assert.Empty(cmd.Secrets);
    }

    [Fact]
    public void CheckCard_NeverTouchesTheRelay()
    {
        var code = CardScripts.CheckCard(Wait).Code;

        foreach (var word in (string[])["relay", "get_device", "DeviceFSM", "core.device", "core.main"])
            Assert.DoesNotContain(word, code, StringComparison.OrdinalIgnoreCase);
    }

    // Owner ruling (Task 7): a hidden script is synchronous, never catches Ctrl-C, never reads stdin.
    [Fact]
    public void CheckCard_FollowsTheHiddenScriptRules()
    {
        var code = CardScripts.CheckCard(Wait).Code;

        foreach (var word in (string[])["BaseException", "KeyboardInterrupt", "except:", "stdin", "input(", "Timer", "_thread", "irq", "schedule"])
            Assert.DoesNotContain(word, code, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void CheckCard_NoWait_Throws(int seconds) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CardScripts.CheckCard(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void SetUpWifi_CreatesTheInterfaceFirst()
    {
        var code = CardScripts.SetUpWifi().Code;

        Assert.True(code.IndexOf("WLAN(network.STA_IF)", StringComparison.Ordinal) >= 0, code);
        Assert.True(code.IndexOf("WLAN(network.STA_IF)", StringComparison.Ordinal) < code.IndexOf("core import system", StringComparison.Ordinal), code);
        Assert.True(code.IndexOf("core import system", StringComparison.Ordinal) < code.IndexOf("_connect_wifi", StringComparison.Ordinal), code);
    }

    // Nothing secret goes in or comes out: the box decrypts its own password, so the reply is logged as usual.
    [Fact]
    public void SetUpWifi_SendsNoSecret_LogsItsReply()
    {
        var cmd = CardScripts.SetUpWifi();

        Assert.True(cmd.LogReply);
        Assert.Empty(cmd.Secrets);
    }

    // ---- SetUpWifi on the stubs

    [Fact]
    public void SetUpWifi_Joins()
    {
        Python.SkipIfMissing();
        PutBox();

        var run = RunOk(CardScripts.SetUpWifi());

        Assert.Contains("WIFI ok", run.Marked);
        Assert.Contains("STUB join Café", run.Marked);
    }

    [Fact]
    public void SetUpWifi_NoWifiConfig_IsNone()
    {
        Python.SkipIfMissing();
        PutBox(wifi: false);

        var run = RunOk(CardScripts.SetUpWifi());

        Assert.Contains("WIFI none", run.Marked);
        Assert.DoesNotContain(Stubs(run), s => s.StartsWith("join", StringComparison.Ordinal));
    }

    [Fact]
    public void SetUpWifi_PasswordDoesNotDecrypt_Fails()
    {
        Python.SkipIfMissing();
        PutBox(With("decrypt_ok", false));

        var run = RunOk(CardScripts.SetUpWifi());

        Assert.Contains("WIFI fail", run.Marked);
        Assert.DoesNotContain(Stubs(run), s => s.StartsWith("join", StringComparison.Ordinal));
    }

    [Fact]
    public void SetUpWifi_JoinFails_Fails()
    {
        Python.SkipIfMissing();
        PutBox(With("wifi_joins", false));

        Assert.Contains("WIFI fail", RunOk(CardScripts.SetUpWifi()).Marked);
    }

    [Fact]
    public void SetUpWifi_PrintsNoPassword_KeepsNoneInTheRepl()
    {
        Python.SkipIfMissing();
        PutBox();

        // The REPL's namespace outlives the command: nothing in it may still hold the password.
        var run = RunOk(CardScripts.SetUpWifi(), new BoxCommand("""
            print('@@leak', any('DECRYPTEDPW' in repr(v) for v in list(globals().values())))
            """));

        Assert.DoesNotContain("DECRYPTEDPW", run.Stdout + run.Stderr);
        Assert.Contains("leak False", run.Marked);
    }

    [Fact]
    public void SetUpWifi_WritesNothingOnTheBox_ThenTheBoxLogsAgain()
    {
        Python.SkipIfMissing();
        PutBox(With("wifi_joins", false));

        RunOk(CardScripts.SetUpWifi());
        Assert.False(BoxHas("log"));

        RunOk(CardScripts.SetUpWifi(), new BoxCommand("import recovery\nrecovery.log('t', 'm')"));
        Assert.True(BoxHas("log/events.log"));
    }

    // ---- CheckCard on the stubs: what the server says

    [Fact]
    public void Accepted_DeactivatesAtOnce()
    {
        Python.SkipIfMissing();
        PutBox();

        var (r, stub) = Check();

        Assert.Equal(new CardCheckResult(CardOutcome.Accepted, true, Card, Uid, 200, 3_600_000, false), r);
        Assert.Equal(["call activate PUT " + Card, "call deactivate DELETE " + Card], stub.Where(s => s.StartsWith("call", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(401, CardOutcome.Refused)]
    [InlineData(403, CardOutcome.Refused)]
    [InlineData(404, CardOutcome.BoxNotOnPortal)]
    [InlineData(409, CardOutcome.OutOfService)]
    [InlineData(500, CardOutcome.ServerSaidNo)]
    public void ServerSaysNo_NoDeactivate(int status, CardOutcome outcome)
    {
        Python.SkipIfMissing();
        PutBox(Ctl(activate: Replies(Reply(status))));

        var (r, stub) = Check();

        Assert.Equal((outcome, false, (int?)status, Card), (r.Outcome, r.Accepted, r.Status, r.CardNumber));
        Assert.Equal(0, Calls(stub, "deactivate"));
    }

    [Fact]
    public void ServerDoesNotAnswer_Unreachable()
    {
        Python.SkipIfMissing();
        PutBox(Ctl(activate: Replies((object?)null)));

        var (r, stub) = Check();

        Assert.Equal(new CardCheckResult(CardOutcome.Unreachable, false, Card, Uid, null, null, false), r);
        Assert.Equal(0, Calls(stub, "deactivate"));
    }

    // Owner ruling: WiFi first, then the tap; a WiFi failure still reads the card.
    [Fact]
    public void NoWifi_StillReadsTheCard_Unreachable()
    {
        Python.SkipIfMissing();
        PutBox(With("wifi_joins", false));

        var (r, stub) = Check();

        Assert.Equal((CardOutcome.Unreachable, Card), (r.Outcome, r.CardNumber));
        Assert.Equal(0, Calls(stub, "activate"));
    }

    // Review Focus 2: a half-set-up box.
    [Fact]
    public void NoApiConfig_Unreachable()
    {
        Python.SkipIfMissing();
        PutBox(url: null);

        var (r, stub) = Check();

        Assert.Equal(new CardCheckResult(CardOutcome.Unreachable, false, Card, Uid, null, null, false), r);
        Assert.Equal(0, Calls(stub, "activate"));
    }

    [Theory]
    [InlineData(new[] { 0x23, 0xBE, 0x96, 0x03 }, true)]
    [InlineData(new[] { 0x83, 0xEE, 0x8F, 0x03 }, false)]
    public void EmptyUrl_TestCards(int[] uid, bool accepted)
    {
        Python.SkipIfMissing();
        var ctl = Ctl();
        ctl["cards"] = new[] { uid };
        PutBox(ctl, url: "");

        var (r, stub) = Check();

        Assert.Equal((CardOutcome.TestCards, accepted, (int?)null), (r.Outcome, r.Accepted, r.Status));
        Assert.Equal(accepted, stub.Contains("mock deactivate"));
        Assert.Equal(0, Calls(stub, "activate"));
    }

    // Owner ruling: a 200 the box can't read starts a session on the portal, so it is ended too.
    [Fact]
    public void Status200_UnreadableBody_StillDeactivates()
    {
        Python.SkipIfMissing();
        PutBox(Ctl(activate: Replies(Reply(200, "not json"))));

        var (r, stub) = Check();

        Assert.Equal((CardOutcome.ServerSaidNo, false, (int?)200, false), (r.Outcome, r.Accepted, r.Status, r.SessionLeftOpen));
        Assert.Equal(1, Calls(stub, "deactivate"));
    }

    [Fact]
    public void Status200_NoTimeLimit()
    {
        Python.SkipIfMissing();
        PutBox(Ctl(activate: Replies(Reply(200, """{"equipment": {"timeout": 0}}"""))));

        var (r, _) = Check();

        Assert.Equal((CardOutcome.Accepted, (long?)0, "No time limit"), (r.Outcome, r.TimeoutMs, r.Detail));
    }

    [Fact]
    public void DeactivateFailsOnce_RetriedOnce()
    {
        Python.SkipIfMissing();
        PutBox(Ctl(deactivate: Replies(Reply(500), Reply(200))));

        var (r, stub) = Check();

        Assert.Equal((CardOutcome.Accepted, false), (r.Outcome, r.SessionLeftOpen));
        Assert.Equal(2, Calls(stub, "deactivate"));
    }

    [Fact]
    public void DeactivateFailsTwice_SessionLeftOpen()
    {
        Python.SkipIfMissing();
        PutBox(Ctl(deactivate: Replies(Reply(500))));

        var (r, stub) = Check();

        Assert.Equal((CardOutcome.Accepted, true), (r.Outcome, r.SessionLeftOpen));
        Assert.Equal(2, Calls(stub, "deactivate"));
    }

    // ---- CheckCard on the stubs: the reader

    [Fact]
    public void Reader_BuiltAsTheBoxBuildsIt()
    {
        Python.SkipIfMissing();
        PutBox();

        var (_, stub) = Check();

        Assert.Equal(["spi 1 1000000 0 0 38 37 36", "reader 1 2 21"], stub.Where(s => s.StartsWith("spi", StringComparison.Ordinal) || s.StartsWith("reader", StringComparison.Ordinal)));
    }

    [Fact]
    public void ReaderOffInSettings_Off_NoReaderMade()
    {
        Python.SkipIfMissing();
        PutBox(With("enable_rfid", 0));

        var (r, stub) = Check();

        Assert.Equal(CardOutcome.ReaderOff, r.Outcome);
        Assert.DoesNotContain(stub, s => s.StartsWith("reader", StringComparison.Ordinal) || s.StartsWith("spi", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("reader_fails")]
    [InlineData("spi_fails")]
    public void ReaderDoesNotStart_Fail_NoServerCall(string fault)
    {
        Python.SkipIfMissing();
        PutBox(With(fault, true));

        var (r, stub) = Check();

        Assert.Equal(CardOutcome.ReaderFailed, r.Outcome);
        Assert.Equal(0, Calls(stub, "activate"));
    }

    [Fact]
    public void NoCard_None_NoServerCall()
    {
        Python.SkipIfMissing();
        PutBox(With("cards", new object?[] { null }));

        var (r, stub) = Check();

        Assert.Equal(new CardCheckResult(CardOutcome.NoCard, false, null, null, null, null, false), r);
        Assert.Equal(0, Calls(stub, "activate"));
    }

    [Theory]
    [InlineData(19_900, CardOutcome.Accepted)]
    [InlineData(20_100, CardOutcome.NoCard)]
    public void CardTappedLate_ReadUntilTheWaitEnds(int atMs, CardOutcome outcome)
    {
        Python.SkipIfMissing();
        PutBox(With("card_at_ms", atMs));

        Assert.Equal(outcome, Check().Result.Outcome);
    }

    // Review Focus 3: a card left on the reader is read again by the next check.
    [Fact]
    public void SameCardTwice_ReadsTwice()
    {
        Python.SkipIfMissing();
        PutBox();

        var run = RunOk(CardScripts.SetUpWifi(), CardScripts.CheckCard(Wait), CardScripts.CheckCard(Wait));

        Assert.Equal(2, run.Marked.Count(m => m == $"CARD {Uid} {Card} 1 200 3600000 1 0"));
        Assert.Equal(2, Stubs(run).Count(s => s.StartsWith("reader", StringComparison.Ordinal)));
    }

    [Fact]
    public void CardTakenAway_NextCheckSeesNone()
    {
        Python.SkipIfMissing();
        PutBox(With("cards", new object?[] { UidBytes, null }));

        var run = RunOk(CardScripts.SetUpWifi(), CardScripts.CheckCard(Wait), CardScripts.CheckCard(Wait));

        Assert.Equal([$"CARD {Uid} {Card} 1 200 3600000 1 0", "CARD none"], run.Marked.Where(m => m.StartsWith("CARD", StringComparison.Ordinal)));
    }

    // The card ID is the first 4 UID bytes as upper-case hex, as the firmware's read_card makes it.
    [Fact]
    public void LongUid_FirstFourBytes_UpperHexWithZeros()
    {
        Python.SkipIfMissing();
        PutBox(With("cards", new[] { new[] { 0x03, 0x0A, 0xBE, 0x96, 0x11, 0x22, 0x33 } }));

        var (r, stub) = Check();

        Assert.Equal(("030ABE96", "51035798"), (r.UidHex, r.CardNumber));
        Assert.Contains("call activate PUT 51035798", stub);
    }

    // Owner ruling: nothing is written on the box; the box logs again once the check is over.
    [Fact]
    public void CheckCard_WritesNothingOnTheBox_ThenTheBoxLogsAgain()
    {
        Python.SkipIfMissing();
        PutBox(Ctl(activate: Replies(Reply(404))));

        Check();
        Assert.False(BoxHas("log"));

        var run = RunOk(CardScripts.CheckCard(Wait), new BoxCommand("""
            from core import api
            print('@@call', api._call.__name__)
            api._log('m')
            """));
        Assert.Contains("call _call", run.Marked);
        Assert.True(BoxHas("log/events.log"));
    }

    [Fact]
    public void CheckCard_LeavesNoCardInTheRepl()
    {
        Python.SkipIfMissing();
        PutBox();

        var run = RunOk(CardScripts.CheckCard(Wait), new BoxCommand("""
            print('@@leak', any('23BE9603' in repr(v) or '599692803' in repr(v) for v in list(globals().values())))
            """));

        Assert.Contains("leak False", run.Marked);
    }

    // ---- the fake box answers as the scripts do

    public static TheoryData<string> Scenarios() =>
        ["accepted", "refused", "not on portal", "no answer", "no api config", "test cards", "no wifi config", "wifi fails", "reader off", "reader fails", "no card", "deactivate fails once", "deactivate fails"];

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task FakeBox_AnswersLikeTheScripts(string scenario)
    {
        Python.SkipIfMissing();
        using var h = new RunHarness();
        string? url = "https://portal.example.edu";
        var wifi = true;
        var ctl = Ctl();
        h.Box.CardUid = Uid;
        switch (scenario)
        {
            case "refused":
                ctl = Ctl(activate: Replies(Reply(403)));
                h.Box.ServerStatus = 403;
                break;
            case "not on portal":
                ctl = Ctl(activate: Replies(Reply(404)));
                h.Box.ServerStatus = 404;
                break;
            case "no answer":
                ctl = Ctl(activate: Replies((object?)null));
                h.Box.ServerStatus = null;
                break;
            case "no api config":
                url = null;
                break;
            case "test cards":
                url = "";
                break;
            case "no wifi config":
                wifi = false;
                break;
            case "wifi fails":
                ctl["wifi_joins"] = false;
                h.Box.WifiJoins = false;
                break;
            case "reader off":
                ctl["enable_rfid"] = 0;
                h.Box.RfidEnabled = false;
                break;
            case "reader fails":
                ctl["reader_fails"] = true;
                h.Box.ReaderFails = true;
                break;
            case "no card":
                ctl["cards"] = new object?[] { null };
                h.Box.CardUid = null;
                break;
            case "deactivate fails once":
                ctl = Ctl(deactivate: Replies(Reply(500), Reply(200)));
                h.Box.DeactivateFails = 1;
                break;
            case "deactivate fails":
                ctl = Ctl(deactivate: Replies(Reply(500)));
                h.Box.DeactivateFails = 2;
                break;
        }

        PutBox(ctl, url, wifi);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith("_pybox.json", StringComparison.Ordinal)))
            h.Box.Files[Path.GetRelativePath(root, file).Replace('\\', '/')] = File.ReadAllBytes(file);
        var ct = TestContext.Current.CancellationToken;
        var repl = await h.Context(RunHarness.Options()).Session.ReplAsync(ct);

        var fakeWifi = await repl.ExecAsync(CardScripts.SetUpWifi(), ReplWait, ct);
        var fakeCard = await repl.ExecAsync(CardScripts.CheckCard(Wait), ReplWait, ct);
        var run = RunOk(CardScripts.SetUpWifi(), CardScripts.CheckCard(Wait));

        Assert.Equal(run.Marked.Single(m => m.StartsWith("WIFI", StringComparison.Ordinal)), BoxMarked(fakeWifi).Single());
        Assert.Equal(CardCheckResult.Parse(run.Stdout), CardCheckResult.Parse(fakeCard));
    }

    // Review Focus 3, on the fake box the later tasks use.
    [Fact]
    public async Task FakeBox_SameCardTwice_ReadsTwice()
    {
        using var h = FakeBoxWithCard();
        var ct = TestContext.Current.CancellationToken;
        var repl = await h.Context(RunHarness.Options()).Session.ReplAsync(ct);
        await repl.ExecAsync(CardScripts.SetUpWifi(), ReplWait, ct);

        var first = CardCheckResult.Parse(await repl.ExecAsync(CardScripts.CheckCard(Wait), ReplWait, ct));
        var second = CardCheckResult.Parse(await repl.ExecAsync(CardScripts.CheckCard(Wait), ReplWait, ct));

        Assert.Equal((CardOutcome.Accepted, Card), (first.Outcome, first.CardNumber));
        Assert.Equal(first, second);
        Assert.Equal((2, 2), (h.Box.Activations, h.Box.Deactivations));
    }

    // Review Focus 2, on the fake box.
    [Fact]
    public async Task FakeBox_NoApiConfig_IsUnreachable()
    {
        using var h = FakeBoxWithCard();
        h.Box.Files.Remove("config/api_config.json");
        var ct = TestContext.Current.CancellationToken;
        var repl = await h.Context(RunHarness.Options()).Session.ReplAsync(ct);
        await repl.ExecAsync(CardScripts.SetUpWifi(), ReplWait, ct);

        var r = CardCheckResult.Parse(await repl.ExecAsync(CardScripts.CheckCard(Wait), ReplWait, ct));

        Assert.Equal((CardOutcome.Unreachable, Card), (r.Outcome, r.CardNumber));
        Assert.Equal(0, h.Box.Activations);
    }

    [Fact]
    public async Task FakeBox_RestartedBox_HasNoWifiUntilSetUpAgain()
    {
        using var h = FakeBoxWithCard();
        var ct = TestContext.Current.CancellationToken;
        var session = h.Context(RunHarness.Options()).Session;
        await (await session.ReplAsync(ct)).ExecAsync(CardScripts.SetUpWifi(), ReplWait, ct);
        await session.RestartAsync(ct);

        var r = CardCheckResult.Parse(await (await session.ReplAsync(ct)).ExecAsync(CardScripts.CheckCard(Wait), ReplWait, ct));

        Assert.Equal(CardOutcome.Unreachable, r.Outcome);
    }

    private static RunHarness FakeBoxWithCard()
    {
        var h = new RunHarness();
        h.Box.Files["config/api_config.json"] = """{"url": "https://portal.example.edu"}"""u8.ToArray();
        h.Box.Files["config/wifi_config.json"] = """{"ssid": "Café"}"""u8.ToArray();
        h.Box.CardUid = Uid;
        return h;
    }

    private static IEnumerable<string> BoxMarked(string output) =>
        output.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("@@", StringComparison.Ordinal)).Select(l => l[2..]);
}
