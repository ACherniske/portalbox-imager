namespace PortalBoxImager.Core.Serial;

/// <summary>Another program (a serial monitor, Thonny, a second Imager) has the port open.</summary>
public sealed class PortBusyException(string port, Exception? inner = null)
    : ImagerException($"Another program is using {port}.", "Close it, then press Try again.", inner);
