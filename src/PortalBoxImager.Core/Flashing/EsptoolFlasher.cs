using System.ComponentModel;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Flashing;

/// <summary>
/// <see cref="IFlasher"/> over Espressif's pinned esptool.exe at 460800 baud. Success needs exit
/// code 0 and esptool's own confirmation line. A write that fails for a reason staff cannot fix
/// is tried once more at 115200 baud (slower, but survives poor cables). Every esptool line goes
/// to the run log.
/// </summary>
public sealed class EsptoolFlasher(IProcessRunner runner, string esptoolExe) : IFlasher
{
    private const int FastBaud = 460800;
    private const int SafeBaud = 115200;
    private const string SeeDetails = "Press Try again; Show details has the installer's output.";

    public async Task EraseAsync(string port, RunLog log, IProgress<FlashProgress> progress, CancellationToken ct)
    {
        progress.Report(new FlashProgress(FlashProgress.Erasing, null));
        var run = await RunAsync(port, FastBaud, ["erase-flash"], log, progress, ct);
        if (run.Exit == 0 && run.Done)
            return;
        throw run.Error(port, "Erasing the box failed.");
    }

    public async Task WriteAsync(string port, string firmwarePath, RunLog log, IProgress<FlashProgress> progress, CancellationToken ct)
    {
        string[] write = ["write-flash", "0", firmwarePath];
        progress.Report(new FlashProgress(FlashProgress.Connecting, null));
        var run = await RunAsync(port, FastBaud, write, log, progress, ct);
        if (run.Exit == 0 && run.Done)
            return;
        if (run.Known)
            throw run.Error(port, "Installing the firmware failed.");

        log.Write($"Writing at {FastBaud} baud failed; trying once more at {SafeBaud} baud.");
        run = await RunAsync(port, SafeBaud, write, log, progress, ct);
        if (run.Exit == 0 && run.Done)
            return;
        throw run.Error(port, "Installing the firmware failed.");
    }

    private async Task<Outcome> RunAsync(
        string port, int baud, string[] command, RunLog log, IProgress<FlashProgress> progress, CancellationToken ct)
    {
        string[] args = ["--chip", "esp32s3", "--port", port, "--baud", baud.ToString(System.Globalization.CultureInfo.InvariantCulture), .. command];
        log.Write("esptool " + string.Join(' ', args));

        var outcome = new Outcome();
        int exit;
        try
        {
            exit = await runner.RunAsync(esptoolExe, args, line =>
            {
                log.Write("esptool: " + line);
                outcome.See(line, progress);
            }, ct);
        }
        catch (Win32Exception e)
        {
            log.Write($"esptool did not start: {e.Message}");
            throw new ImagerException(
                "Windows could not start the installer (esptool).",
                "Restart Portal Box Imager. If this happens again, check whether antivirus software removed esptool.exe.",
                e);
        }

        log.Write($"esptool exited with code {exit}.");
        outcome.Exit = exit;
        return outcome;
    }

    /// <summary>What one esptool run said.</summary>
    private sealed class Outcome
    {
        private FlashFailure? failure;
        private bool portMissing;

        public int Exit { get; set; }

        /// <summary>esptool confirmed the erase or the verified write.</summary>
        public bool Done { get; private set; }

        /// <summary>A failure with specific advice, where trying again at a slower speed would not help.</summary>
        public bool Known => portMissing || failure is not null;

        public void See(string line, IProgress<FlashProgress> progress)
        {
            if (EsptoolOutput.Percent(line) is { } percent)
                progress.Report(new FlashProgress(FlashProgress.Writing, percent));
            Done |= EsptoolOutput.IsVerified(line) || EsptoolOutput.IsErased(line);
            portMissing |= EsptoolOutput.IsPortMissing(line);
            failure ??= EsptoolOutput.Failure(line);
        }

        public ImagerException Error(string port, string otherMessage)
        {
            if (portMissing)
                return new BoxDisconnectedException();
            return failure switch
            {
                FlashFailure.CannotConnect => new FlashException(
                    FlashFailure.CannotConnect,
                    "The box did not answer the installer.",
                    "Hold BOOT, tap RESET, release BOOT, then press Try again."),
                FlashFailure.PortBusy => new FlashException(
                    FlashFailure.PortBusy, $"Another program is using {port}.", "Close it, then press Try again."),
                _ => new FlashException(null, otherMessage, SeeDetails),
            };
        }
    }
}
