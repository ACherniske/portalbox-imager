using PortalBoxImager.Core.Logging;

namespace PortalBoxImager.Core.Flashing;

/// <summary>
/// Erases and writes the ESP32-S3's flash. Both write the tool's output to <c>log</c> and throw
/// <see cref="FlashException"/>, <see cref="Serial.BoxDisconnectedException"/> or another
/// <see cref="ImagerException"/> on failure.
/// </summary>
public interface IFlasher
{
    Task EraseAsync(string port, RunLog log, IProgress<FlashProgress> progress, CancellationToken ct);

    Task WriteAsync(string port, string firmwarePath, RunLog log, IProgress<FlashProgress> progress, CancellationToken ct);
}
