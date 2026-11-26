namespace PortalBoxImager.Core.Serial;

/// <summary>
/// An open serial connection to the box. A port that goes away throws
/// <see cref="BoxDisconnectedException"/> from any call.
/// </summary>
public interface ISerialLink : IAsyncDisposable
{
    string PortName { get; }

    Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct);

    /// <summary>
    /// Waits up to <paramref name="wait"/> for bytes and returns as soon as some have arrived
    /// (not necessarily all the box is sending), or an empty array when none came in time.
    /// </summary>
    Task<byte[]> ReadAsync(TimeSpan wait, CancellationToken ct);

    /// <summary>Restarts the box through the reset line (RTS pulse, 200 ms, DTR low).</summary>
    void PulseReset();
}
