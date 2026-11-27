using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>
/// One open port to a <see cref="FakeBox"/>. After the box's cable is pulled, or after dispose,
/// every call throws <see cref="BoxDisconnectedException"/>, as the real link does.
/// </summary>
public sealed class FakeBoxLink(FakeBox box, string portName) : ISerialLink
{
    private bool dead, disposed;

    public string PortName { get; } = portName;

    public Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ThrowIfDead();
        try
        {
            box.Receive(data.Span);
        }
        catch (BoxDisconnectedException)
        {
            dead = true;
            throw;
        }

        return Task.CompletedTask;
    }

    public async Task<byte[]> ReadAsync(TimeSpan wait, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ThrowIfDead();
        if (box.TakeHold() is { } hold)
            await (box.HoldIgnoresCancel ? hold.Task : hold.Task.WaitAsync(ct));
        var output = box.Take();
        if (output.Length == 0)
        {
            box.Time.Advance(wait);
            return [];
        }

        box.Time.Advance(TimeSpan.FromMilliseconds(1));
        return System.Text.Encoding.UTF8.GetBytes(output);
    }

    public void PulseReset()
    {
        ThrowIfDead();
        box.Reset();
    }

    public ValueTask DisposeAsync()
    {
        dead = true;
        if (!disposed)
        {
            disposed = true;
            box.LinkClosed();
        }

        return ValueTask.CompletedTask;
    }

    private void ThrowIfDead()
    {
        if (dead)
            throw new BoxDisconnectedException();
    }
}
