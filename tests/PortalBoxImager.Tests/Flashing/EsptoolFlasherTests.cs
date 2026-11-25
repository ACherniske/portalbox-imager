using System.ComponentModel;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Fakes;

namespace PortalBoxImager.Tests.Flashing;

public sealed class EsptoolFlasherTests : IDisposable
{
    private const string Exe = @"C:\tools\esptool-v5.6.0\esptool.exe";
    private const string Firmware = @"C:\x\fw.bin";

    private static readonly string[] OtherFailure =
    [
        "esptool v5.6.0",
        "Serial port COM7:",
        "Connecting....",
        "ERROR: A fatal error occurred: Packet content transfer stopped (received 8 bytes)",
    ];

    private readonly string dir = Directory.CreateTempSubdirectory("pbi-flash-").FullName;
    private readonly RunLog log;
    private readonly FakeProcessRunner runner = new();
    private readonly RecordingFlashProgress progress = new();
    private readonly EsptoolFlasher flasher;

    public EsptoolFlasherTests()
    {
        log = new RunLog(Path.Combine(dir, "run.log"));
        flasher = new EsptoolFlasher(runner, Exe);
    }

    public void Dispose()
    {
        log.Dispose();
        Directory.Delete(dir, recursive: true);
    }

    private static IEnumerable<string> Capture(string name) => EsptoolCapture.Lines(name);

    private Task Write() => flasher.WriteAsync("COM7", Firmware, log, progress, CancellationToken.None);

    private Task Erase() => flasher.EraseAsync("COM7", log, progress, CancellationToken.None);

    private bool Logged(string text) => log.Lines.Any(l => l.EndsWith(text, StringComparison.Ordinal));

    [Fact]
    public async Task Write_PassesPinnedArguments()
    {
        runner.Then(0, Capture("write-flash-460800"));

        await Write();

        var call = Assert.Single(runner.Calls);
        Assert.Equal(Exe, call.Exe);
        Assert.Equal(["--chip", "esp32s3", "--port", "COM7", "--baud", "460800", "write-flash", "0", Firmware], call.Args);
    }

    [Fact]
    public async Task Erase_PassesPinnedArguments()
    {
        runner.Then(0, Capture("erase-flash"));

        await Erase();

        var call = Assert.Single(runner.Calls);
        Assert.Equal(Exe, call.Exe);
        Assert.Equal(["--chip", "esp32s3", "--port", "COM7", "--baud", "460800", "erase-flash"], call.Args);
    }

    [Fact]
    public async Task Write_RealCapture_ReportsProgressAndSucceeds()
    {
        runner.Then(0, Capture("write-flash-460800"));

        await Write();

        Assert.Equal(new FlashProgress(FlashProgress.Connecting, null), progress.Values[0]);
        var writing = progress.Values.Skip(1).ToList();
        Assert.Equal(72, writing.Count);
        Assert.All(writing, p => Assert.Equal(FlashProgress.Writing, p.Stage));
        Assert.Equal(1.4, writing[0].Percent);
        Assert.Equal(100.0, writing[^1].Percent);
    }

    [Fact]
    public async Task Write_LogsCommandEveryLineAndExitCode()
    {
        var lines = Capture("write-flash-460800").ToList();
        runner.Then(0, lines);

        await Write();

        Assert.True(Logged($"esptool --chip esp32s3 --port COM7 --baud 460800 write-flash 0 {Firmware}"));
        Assert.All(lines, l => Assert.True(Logged("esptool: " + l), l));
        Assert.True(Logged("esptool exited with code 0."));
    }

    [Fact]
    public async Task Write_ExitZeroWithoutVerified_Fails()
    {
        var unverified = Capture("write-flash-460800").Where(l => !l.StartsWith("Hash of data", StringComparison.Ordinal)).ToList();
        runner.Then(0, unverified).Then(0, unverified);

        var e = await Assert.ThrowsAsync<FlashException>(Write);

        Assert.Null(e.Kind);
        Assert.Equal("Installing the firmware failed.", e.Message);
        Assert.Equal("Press Try again; Show details has the installer's output.", e.NextAction);
    }

    [Fact]
    public async Task Write_NonZeroExitDespiteVerified_Fails()
    {
        runner.Then(1, Capture("write-flash-460800")).Then(1, Capture("write-flash-460800"));

        var e = await Assert.ThrowsAsync<FlashException>(Write);

        Assert.Null(e.Kind);
        Assert.Equal(2, runner.Calls.Count);
    }

    [Fact]
    public async Task Write_OtherFailure_RetriesOnceAt115200()
    {
        runner.Then(2, OtherFailure).Then(0, Capture("write-flash"));

        await Write();

        Assert.Equal(2, runner.Calls.Count);
        Assert.Equal(["--chip", "esp32s3", "--port", "COM7", "--baud", "115200", "write-flash", "0", Firmware], runner.Calls[1].Args);
        Assert.True(Logged("Writing at 460800 baud failed; trying once more at 115200 baud."));
        Assert.True(Logged($"esptool --chip esp32s3 --port COM7 --baud 115200 write-flash 0 {Firmware}"));
    }

    [Fact]
    public async Task Write_OtherFailureTwice_FailsAfterTwoRuns()
    {
        runner.Then(2, OtherFailure).Then(2, OtherFailure);

        var e = await Assert.ThrowsAsync<FlashException>(Write);

        Assert.Null(e.Kind);
        Assert.Equal(2, runner.Calls.Count);
    }

    [Fact]
    public async Task Write_RetryThatCannotConnect_RaisesCannotConnect()
    {
        runner.Then(2, OtherFailure).Then(2, Capture("cannot-connect"));

        var e = await Assert.ThrowsAsync<FlashException>(Write);

        Assert.Equal(FlashFailure.CannotConnect, e.Kind);
    }

    [Fact]
    public async Task Write_CannotConnect_NoRetry()
    {
        runner.Then(2, Capture("cannot-connect"));

        var e = await Assert.ThrowsAsync<FlashException>(Write);

        Assert.Single(runner.Calls);
        Assert.Equal(FlashFailure.CannotConnect, e.Kind);
        Assert.Equal("The box did not answer the installer.", e.Message);
        Assert.Equal("Hold BOOT, tap RESET, release BOOT, then press Try again.", e.NextAction);
    }

    [Fact]
    public async Task Write_PortBusy_NoRetry()
    {
        runner.Then(2, Capture("port-busy"));

        var e = await Assert.ThrowsAsync<FlashException>(Write);

        Assert.Single(runner.Calls);
        Assert.Equal(FlashFailure.PortBusy, e.Kind);
        Assert.Equal("Another program is using COM7.", e.Message);
        Assert.Equal("Close it, then press Try again.", e.NextAction);
    }

    [Fact]
    public async Task Write_PortMissing_IsDisconnected()
    {
        runner.Then(2, Capture("port-missing"));

        var e = await Assert.ThrowsAsync<BoxDisconnectedException>(Write);

        Assert.Single(runner.Calls);
        Assert.Equal("The box was disconnected.", e.Message);
        Assert.Equal("Plug it back in, then press Try again.", e.NextAction);
    }

    [Fact]
    public async Task Write_CablePulledMidWrite_IsDisconnectedNotBusy()
    {
        runner.Then(2, ["Writing at 0x0001ab49 >   2.8% 32.00kB/1.12MB [2s]", EsptoolOutputTests.LostMidWrite]);

        await Assert.ThrowsAsync<BoxDisconnectedException>(Write);

        Assert.Single(runner.Calls);
    }

    [Fact]
    public async Task Write_Cancelled_NoRetry()
    {
        runner.ThenThrow(new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(Write);

        Assert.Single(runner.Calls);
    }

    [Fact]
    public async Task Write_EsptoolWontStart_SaysSo()
    {
        var cause = new Win32Exception(2);
        runner.ThenThrow(cause);

        var e = await Assert.ThrowsAsync<ImagerException>(Write);

        Assert.Single(runner.Calls);
        Assert.Same(cause, e.InnerException);
        Assert.Equal("Windows could not start the installer (esptool).", e.Message);
        Assert.Equal("Restart Portal Box Imager. If this happens again, check whether antivirus software removed esptool.exe.", e.NextAction);
        Assert.True(Logged($"esptool did not start: {cause.Message}"));
    }

    [Fact]
    public async Task Erase_RealCapture_Succeeds()
    {
        runner.Then(0, Capture("erase-flash"));

        await Erase();

        Assert.Equal([new FlashProgress(FlashProgress.Erasing, null)], progress.Values);
        Assert.True(Logged("esptool --chip esp32s3 --port COM7 --baud 460800 erase-flash"));
        Assert.True(Logged("esptool: Flash memory erased successfully in 13.3 seconds."));
        Assert.True(Logged("esptool exited with code 0."));
    }

    [Fact]
    public async Task Erase_ExitZeroWithoutErasedLine_FailsWithoutRetry()
    {
        runner.Then(0, Capture("erase-flash").Where(l => !l.StartsWith("Flash memory erased", StringComparison.Ordinal)));

        var e = await Assert.ThrowsAsync<FlashException>(Erase);

        Assert.Single(runner.Calls);
        Assert.Null(e.Kind);
        Assert.Equal("Erasing the box failed.", e.Message);
        Assert.Equal("Press Try again; Show details has the installer's output.", e.NextAction);
    }

    [Fact]
    public async Task Erase_NonZeroExitDespiteErasedLine_Fails()
    {
        runner.Then(1, Capture("erase-flash"));

        var e = await Assert.ThrowsAsync<FlashException>(Erase);

        Assert.Null(e.Kind);
    }

    [Fact]
    public async Task Erase_CannotConnect_RaisesCannotConnect()
    {
        runner.Then(2, Capture("cannot-connect"));

        var e = await Assert.ThrowsAsync<FlashException>(Erase);

        Assert.Equal(FlashFailure.CannotConnect, e.Kind);
    }

    [Fact]
    public async Task Erase_PortBusy_RaisesPortBusy()
    {
        runner.Then(2, Capture("port-busy"));

        var e = await Assert.ThrowsAsync<FlashException>(Erase);

        Assert.Equal(FlashFailure.PortBusy, e.Kind);
    }

    [Fact]
    public async Task Erase_PortMissing_IsDisconnected()
    {
        runner.Then(2, Capture("port-missing"));

        await Assert.ThrowsAsync<BoxDisconnectedException>(Erase);
    }
}
