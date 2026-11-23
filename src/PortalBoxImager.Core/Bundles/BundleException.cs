namespace PortalBoxImager.Core.Bundles;

/// <summary>A bundle that is damaged, or written in a format this build does not know.</summary>
public sealed class BundleException(string detail, Exception? inner = null)
    : ImagerException(
        "The downloaded app bundle is damaged or from a newer tool.",
        "Try again; if it keeps failing, update Portal Box Imager.",
        inner)
{
    /// <summary>What exactly was wrong, for the log.</summary>
    public string Detail { get; } = detail;
}
