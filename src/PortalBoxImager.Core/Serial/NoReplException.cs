namespace PortalBoxImager.Core.Serial;

/// <summary>The box kept running its app instead of stopping at the MicroPython prompt.</summary>
public sealed class NoReplException()
    : ImagerException(
        "The box did not stop for the installer.",
        "Unplug the box, hold its button, plug it back in, keep holding for 5 seconds, release, then press Try again.");
