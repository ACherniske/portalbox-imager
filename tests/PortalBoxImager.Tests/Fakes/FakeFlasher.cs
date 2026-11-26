using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Core.Logging;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>
/// esptool against a <see cref="FakeBox"/>. Like the real tool it needs the port to itself: a link
/// still open on the box makes it fail as "port busy".
/// </summary>
public sealed class FakeFlasher(FakeBox box) : IFlasher
{
    public int Erases { get; private set; }

    public int Writes { get; private set; }

    public List<string> Ports { get; } = [];

    /// <summary>The bytes of the firmware file at the time of the last write.</summary>
    public byte[]? Firmware { get; private set; }

    public string? FirmwarePath { get; private set; }

    /// <summary>Runs after a write, as the board resets (for a test that moves its port).</summary>
    public Action? AfterWrite { get; set; }

    public Task EraseAsync(string port, RunLog log, IProgress<FlashProgress> progress, CancellationToken ct)
    {
        Start(port, ct);
        Erases++;
        progress.Report(new FlashProgress(FlashProgress.Erasing, null));
        log.Write("esptool: Chip erase completed successfully");
        box.Erase();
        return Task.CompletedTask;
    }

    public Task WriteAsync(string port, string firmwarePath, RunLog log, IProgress<FlashProgress> progress, CancellationToken ct)
    {
        Start(port, ct);
        Writes++;
        FirmwarePath = firmwarePath;
        Firmware = File.ReadAllBytes(firmwarePath);
        progress.Report(new FlashProgress(FlashProgress.Writing, 50));
        progress.Report(new FlashProgress(FlashProgress.Writing, 100));
        log.Write("esptool: Hash of data verified.");
        box.Flash();
        AfterWrite?.Invoke();
        return Task.CompletedTask;
    }

    private void Start(string port, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Ports.Add(port);
        if (box.OpenLinks > 0)
            throw new FlashException(FlashFailure.PortBusy, $"Another program is using {port}.", "Close it, then press Try Again.");
    }
}
