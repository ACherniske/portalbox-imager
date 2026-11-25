namespace PortalBoxImager.Core.Serial;

/// <summary>
/// Calls on an <see cref="ISerialLink"/> that turn a raw <see cref="IOException"/> (a link that
/// did not map its own failure) into <see cref="BoxDisconnectedException"/>.
/// </summary>
internal static class LinkCalls
{
    public static async Task<byte[]> ReadAsync(ISerialLink link, TimeSpan wait, CancellationToken ct)
    {
        try
        {
            return await link.ReadAsync(wait, ct);
        }
        catch (IOException e)
        {
            throw new BoxDisconnectedException(e);
        }
    }

    public static async Task WriteAsync(ISerialLink link, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        try
        {
            await link.WriteAsync(data, ct);
        }
        catch (IOException e)
        {
            throw new BoxDisconnectedException(e);
        }
    }

    public static void PulseReset(ISerialLink link)
    {
        try
        {
            link.PulseReset();
        }
        catch (IOException e)
        {
            throw new BoxDisconnectedException(e);
        }
    }
}
