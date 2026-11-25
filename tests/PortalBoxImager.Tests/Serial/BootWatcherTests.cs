using System.Text;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Fakes;

namespace PortalBoxImager.Tests.Serial;

public class BootWatcherTests
{
    private const string BootLine = "[BOOT] PortalBox bootloader starting...";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly ManualTime time = new();
    private readonly ScriptedSerialLink link;
    private readonly List<string> lines = [];

    public BootWatcherTests() => link = new ScriptedSerialLink(time);

    private Task<StartupReport> Watch() =>
        BootWatcher.WatchAsync(link, Timeout, lines.Add, CancellationToken.None, time);

    [Fact]
    public async Task Watch_RealBoot_FindsReport()
    {
        link.MaxChunk = 50;
        link.Emit(Fixture.Text("boot", "boot-ok.txt"));

        var report = await Watch();

        Assert.Equal(new StartupReport(StartupResult.Ok, "ok", 1), report);
        Assert.Equal("ESP-ROM:esp32s3-20210327", lines[0]);
        Assert.Equal("[APP] Server startup report: ok", lines[^1]);
        Assert.Contains("[WiFi] Connecting to ExampleNet (WPA2-PSK)...", lines);
        Assert.DoesNotContain("", lines);
    }

    [Fact]
    public async Task Watch_OtaReset_CountsTwoBoots()
    {
        link.Emit($"\r\n{BootLine}\r\n[SYSTEM] OTA: update applied, restarting\r\n\r\n{BootLine}\r\n[APP] Server startup report: ok\r\n");

        var report = await Watch();

        Assert.Equal(2, report.Boots);
    }

    [Theory]
    [InlineData("ok", StartupResult.Ok)]
    [InlineData("not registered", StartupResult.NotRegistered)]
    [InlineData("out of service", StartupResult.OutOfService)]
    [InlineData("error OSError(-202)", StartupResult.Error)]
    [InlineData("error", StartupResult.Error)]
    [InlineData("okay", StartupResult.Error)]
    public async Task Watch_MapsResult(string text, StartupResult expected)
    {
        link.Emit($"{BootLine}\r\n[APP] Server startup report: {text}\r\n");

        var report = await Watch();

        Assert.Equal(new StartupReport(expected, text, 1), report);
    }

    [Fact]
    public async Task Watch_ReportMustBeACompleteLine()
    {
        link.Emit("[APP] Server startup report: not registered");

        await Assert.ThrowsAsync<NoStartupReportException>(Watch);
    }

    [Fact]
    public async Task Watch_ReportMustStartTheLine()
    {
        link.Emit("[FSM] [APP] Server startup report: ok\r\n");

        await Assert.ThrowsAsync<NoStartupReportException>(Watch);
    }

    [Fact]
    public async Task Watch_Timeout_RaisesNoStartupReport()
    {
        var e = await Assert.ThrowsAsync<NoStartupReportException>(Watch);

        Assert.Equal("The box started but did not report to the server.", e.Message);
        Assert.Equal("Check the WiFi settings; Show details has the box's last lines.", e.NextAction);
        Assert.InRange(time.Elapsed, Timeout, Timeout + TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task Watch_Timeout_PassesTheUnfinishedLastLine()
    {
        link.Emit($"{BootLine}\r\n[WiFi] Attempt 3/3");

        await Assert.ThrowsAsync<NoStartupReportException>(Watch);

        Assert.Equal([BootLine, "[WiFi] Attempt 3/3"], lines);
    }

    [Fact]
    public async Task Watch_Utf8SplitAcrossReads()
    {
        link.MaxChunk = 1;
        link.Emit(Encoding.Latin1.GetString(Encoding.UTF8.GetBytes("[LED] café\r\n[APP] Server startup report: ok\r\n")));

        await Watch();

        Assert.Equal("[LED] café", lines[0]);
    }

    [Fact]
    public async Task Watch_LinkThrows_Propagates()
    {
        var gone = new BoxDisconnectedException();
        link.Fail = gone;

        Assert.Same(gone, await Assert.ThrowsAsync<BoxDisconnectedException>(Watch));
    }

    [Fact]
    public async Task Watch_LinkIOException_IsDisconnected()
    {
        var io = new IOException("gone");
        link.Fail = io;

        var e = await Assert.ThrowsAsync<BoxDisconnectedException>(Watch);

        Assert.Same(io, e.InnerException);
    }
}
