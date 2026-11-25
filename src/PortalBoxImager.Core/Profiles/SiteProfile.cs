namespace PortalBoxImager.Core.Profiles;

/// <summary>Everything a site's boxes share: the Maker Portal server, WiFi and updates.</summary>
public sealed record SiteProfile(string Id, string Name, string ServerUrl, WifiSettings Wifi, OtaSettings Ota);
