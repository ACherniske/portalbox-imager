namespace PortalBoxImager.Core.Serial;

/// <summary>
/// Windows refused to open the box's port for a reason other than another program having it or the
/// port being gone (for example "a device attached to the system is not functioning"): the USB
/// bridge is in a bad state, and replugging resets it.
/// </summary>
public sealed class PortOpenFailedException(string port, Exception? inner = null)
    : ImagerException($"Windows could not open {port}.", "Unplug the box, plug it back in, then press Try again.", inner);
