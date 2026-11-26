using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Core.Wifi;

/// <summary>
/// The WiFi this PC is on: its name, the box security that matches it (null when none does or it
/// could not be told), and a note for the person, or null.
/// </summary>
public sealed record PcWifiReading(string Ssid, WifiSecurity? Security, string? Note);
