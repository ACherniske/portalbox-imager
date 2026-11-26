namespace PortalBoxImager.Core.Wifi;

/// <summary>Reads the WiFi this PC is connected to, for the site editor's "Use this PC's WiFi". Never the password.</summary>
public interface IPcWifi
{
    /// <exception cref="ImagerException">The PC is not on WiFi, or its WiFi could not be read.</exception>
    Task<PcWifiReading> ReadAsync(CancellationToken ct);
}
