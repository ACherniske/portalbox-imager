namespace PortalBoxImager.Core.Flashing;

/// <summary>esptool failures staff can fix themselves; each has its own message.</summary>
public enum FlashFailure
{
    /// <summary>esptool opened the port but the chip never answered (not in download mode).</summary>
    CannotConnect,

    /// <summary>Another program has the port open.</summary>
    PortBusy,
}
