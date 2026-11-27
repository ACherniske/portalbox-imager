using System.Text;
using PortalBoxImager.Core.Checks;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Runs;

namespace PortalBoxImager.Tests.Checks;

public sealed class BoxCheckerTests : IDisposable
{
    private const string Secret = "SECRETVALUE";

    private readonly RunHarness h = new();

    public void Dispose() => h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<BoxCheckResult> Read() => new BoxChecker(h.Services, h.Log).ReadAsync(RunHarness.Port, Ct);

    private void PutCheckedBox()
    {
        h.PutBoxInService();
        h.Box.Mac = "80b54eea38b0";
        h.Box.Version = "v0.2.0";
        h.Box.Files["config/wifi_config.json"] = Encoding.UTF8.GetBytes(
            $$"""{"ssid": "ExampleNet", "network_type": 0, "psk_encrypted": "{{Secret}}", "psk_hash": "{{Secret}}"}""");
        h.Box.Files["log/events.log"] = "848970837 server startup: ok\n"u8.ToArray();
        h.Box.Files["log/events.log.1"] = "848970000 boot start\n"u8.ToArray();
    }

    [Fact]
    public async Task Read_GivesEverything_AndRestartsTheBox()
    {
        PutCheckedBox();

        var r = await Read();

        Assert.Equal("80b54eea38b0", r.Mac);
        Assert.Equal("v0.2.0", r.Box.Version);
        Assert.True(r.Box.Has("main.py"));
        Assert.Equal(new BoxLocation("https://old.example.edu", "ExampleNet", WifiSecurity.Wpa2Personal, false, null, true), r.Location);
        Assert.Equal(("PIN_RELAY = 21\n", "LED_COUNT = const(7)\n"), (r.PinsPy, r.SettingsPy));
        Assert.Equal(h.Box.Files["log/events.log"], r.EventsLog);
        Assert.Equal(h.Box.Files["log/events.log.1"], r.EventsLogOld);
        Assert.Equal(2, h.Box.ResetTimes.Count);   // the stop, then the restart into its app
        Assert.False(h.Box.AtRepl);
        Assert.Equal(0, h.Box.OpenLinks);
    }

    [Fact]
    public async Task Read_BoxWithoutLogsOrSettings_GivesNulls()
    {
        h.Box.Files["main.py"] = [];

        var r = await Read();

        Assert.Equal((null, null, null, null), (r.PinsPy, r.SettingsPy, r.EventsLog, r.EventsLogOld));
        Assert.Equal(new BoxLocation(null, null, null, false, null, false), r.Location);
    }

    [Fact]
    public async Task Read_BoxWithOnlyMicroPython_GivesMac()
    {
        h.Box.Mac = "80b54eea38b0";

        var r = await Read();

        Assert.Equal("80b54eea38b0", r.Mac);
        Assert.Empty(r.Box.Files);
    }

    [Fact]
    public async Task Read_WritesNothing()
    {
        PutCheckedBox();
        var before = h.Box.Files.ToDictionary(f => f.Key, f => Convert.ToHexString(f.Value));
        var dirs = h.Box.Dirs.Order(StringComparer.Ordinal).ToList();

        await Read();

        Assert.Equal(before, h.Box.Files.ToDictionary(f => f.Key, f => Convert.ToHexString(f.Value)));
        Assert.Equal(dirs, h.Box.Dirs.Order(StringComparer.Ordinal).ToList());
        Assert.Equal(0, h.Box.ClearStateCalls);
    }

    [Fact]
    public async Task Read_LogHasNoWifiPassword()
    {
        PutCheckedBox();

        await Read();

        Assert.DoesNotContain(Secret, h.LogFile());
    }

    [Fact]
    public async Task Unplugged_ThrowsDisconnected_NeverOpens()
    {
        h.Ports.Present = false;

        await Assert.ThrowsAsync<BoxDisconnectedException>(Read);

        Assert.Equal((0, 0), (h.Box.Opens, h.Box.ResetTimes.Count));
    }

    [Fact]
    public async Task UnpluggedMidRead_ThrowsDisconnected_Closes()
    {
        PutCheckedBox();
        h.Box.DisconnectOn = "print('@@TEXT +')";

        var e = await Assert.ThrowsAsync<BoxDisconnectedException>(Read);

        Assert.Equal(("The box was disconnected.", "Plug it back in, then press Try Again."), (e.Message, e.NextAction));
        Assert.Equal(0, h.Box.OpenLinks);
    }

    [Fact]
    public async Task PortTaken_ThrowsBusy_NothingLeftOpen()
    {
        h.Box.Busy = true;

        var e = await Assert.ThrowsAsync<PortBusyException>(Read);

        Assert.Equal($"Another program is using {RunHarness.Port.PortName}.", e.Message);
        Assert.Equal("Close it, then press Try Again.", e.NextAction);
        Assert.Equal((0, 0), (h.Box.OpenLinks, h.Box.ResetTimes.Count));
    }

    [Fact]
    public async Task NoRepl_Throws_RestartsAndCloses()
    {
        h.Box.RefuseRepl = 1;

        await Assert.ThrowsAsync<NoReplException>(Read);

        Assert.Equal(2, h.Box.ResetTimes.Count);
        Assert.Equal(0, h.Box.OpenLinks);
    }

    [Fact]
    public async Task FailsAfterStopping_Throws_RestartsAndCloses()
    {
        PutCheckedBox();
        h.Box.FailOn = "print('@@TEXT +')";

        await Assert.ThrowsAsync<BoxScriptException>(Read);

        Assert.Equal(2, h.Box.ResetTimes.Count);
        Assert.False(h.Box.AtRepl);
        Assert.Equal(0, h.Box.OpenLinks);
    }

    [Fact]
    public async Task Cancelled_Throws_StillRestartsAndCloses()
    {
        PutCheckedBox();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        h.Log.LineWritten += line =>
        {
            if (line.Contains("REPL <<<", StringComparison.Ordinal))
                cts.Cancel();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new BoxChecker(h.Services, h.Log).ReadAsync(RunHarness.Port, cts.Token));

        Assert.Equal(2, h.Box.ResetTimes.Count);
        Assert.Equal(0, h.Box.OpenLinks);
    }
}
