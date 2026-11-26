namespace PortalBoxImager.Core.Serial;

/// <summary>The box's serial port went away (cable pulled, board reset off the bus).</summary>
public sealed class BoxDisconnectedException(Exception? inner = null)
    : ImagerException("The box was disconnected.", "Plug it back in, then press Try Again.", inner);
