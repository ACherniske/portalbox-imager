using System.Diagnostics;
using System.IO.Ports;

namespace PortalBoxImager.Core.Serial;

/// <summary>
/// <see cref="ISerialLink"/> over a real COM port at 115200, no handshake. Reads poll the driver's
/// buffer and return as soon as bytes are there; a port that goes away mid-call throws
/// <see cref="BoxDisconnectedException"/>. Opened by <see cref="SerialPortLinkFactory"/>.
/// </summary>
public sealed class SerialPortLink(SerialPort port) : ISerialLink
{
    public const int BaudRate = 115200;

    private const int FileNotFound = unchecked((int)0x80070002);
    private const int PathNotFound = unchecked((int)0x80070003);

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(5);
    private static readonly TimeSpan ResetHold = TimeSpan.FromMilliseconds(200);

    public string PortName => port.PortName;

    public async Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        try
        {
            await port.BaseStream.WriteAsync(data, ct);
        }
        catch (Exception e) when (MapLinkError(e) is { } mapped)
        {
            throw mapped;
        }
    }

    public async Task<byte[]> ReadAsync(TimeSpan wait, CancellationToken ct)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var ready = port.BytesToRead;
                if (ready > 0)
                {
                    var buffer = new byte[ready];
                    var got = port.Read(buffer, 0, ready);
                    return got == ready ? buffer : buffer[..got];
                }
                if (Stopwatch.GetElapsedTime(start) >= wait)
                    return [];
                await Task.Delay(Poll, ct);
            }
        }
        catch (Exception e) when (MapLinkError(e) is { } mapped)
        {
            throw mapped;
        }
    }

    public void PulseReset()
    {
        // On a closed port the RTS/DTR setters only store the value, so a pulled cable would look
        // like a reset that worked (seen on the bench).
        if (!port.IsOpen)
            throw new BoxDisconnectedException();
        try
        {
            port.DtrEnable = false;
            port.RtsEnable = true;
            Thread.Sleep(ResetHold);
            port.RtsEnable = false;
        }
        catch (Exception e) when (MapLinkError(e) is { } mapped)
        {
            throw mapped;
        }
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            port.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The port is already gone; nothing left to close.
        }
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// What a failed <see cref="SerialPort.Open"/> means to staff: access denied is another program
    /// holding the port; file or path not found (by HRESULT, so any Windows language; FileNotFoundException carries it too) is a box that is
    /// no longer plugged in; any other I/O error is a USB bridge in a bad state, which a replug
    /// fixes. Anything else is not mapped (null).
    /// </summary>
    public static ImagerException? MapOpenError(Exception e, string port) => e switch
    {
        UnauthorizedAccessException => new PortBusyException(port, e),
        IOException { HResult: FileNotFound or PathNotFound } => new BoxDisconnectedException(e),
        IOException => new PortOpenFailedException(port, e),
        _ => null,
    };

    /// <summary>
    /// A failure on an open port: the driver reports a pulled cable as an I/O error, access denied,
    /// a closed port or a stuck write, all of which mean the box is gone. Cancellation and anything
    /// else are not mapped (null).
    /// </summary>
    public static ImagerException? MapLinkError(Exception e) =>
        e is IOException or InvalidOperationException or UnauthorizedAccessException or TimeoutException
            ? new BoxDisconnectedException(e)
            : null;
}
