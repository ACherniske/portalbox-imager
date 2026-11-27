using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Core.Checks;

/// <summary>Compares the location settings a box holds with the saved locations, and words them.</summary>
public static class LocationCheck
{
    /// <summary>
    /// The one saved location that would have set the box up this way: the same server address
    /// (one trailing <c>/</c> aside), WiFi name, WiFi security, updates on or off, and update
    /// repository. Null when none matches, or more than one does.
    /// </summary>
    public static SiteProfile? Match(BoxLocation box, IEnumerable<SiteProfile> sites)
    {
        var matches = sites.Where(s => Matches(box, s)).Take(2).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    private static bool Matches(BoxLocation box, SiteProfile site) =>
        box.Url is not null
        && string.Equals(Plain(box.Url), Plain(site.ServerUrl), StringComparison.Ordinal)
        && string.Equals(box.Ssid, site.Wifi.Ssid, StringComparison.Ordinal)
        && box.Security == site.Wifi.Security
        && box.OtaEnabled == site.Ota.Enabled
        && string.Equals(box.Repository, site.Ota.Repository, StringComparison.Ordinal);

    /// <summary>
    /// One line: <c>portal.example.edu · ExampleNet (WPA2) · updates on from owner/repo</c>. Enterprise
    /// WiFi without <c>/ca-cert.pem</c> on the box reads <c>(PEAP, no CA certificate)</c>.
    /// </summary>
    public static string Describe(BoxLocation box)
    {
        var server = box.Url switch
        {
            null => "No server set",
            "" => "Test cards (no server)",
            var url => WithoutScheme(Plain(url)),
        };
        var wifi = box.Ssid is null
            ? "No WiFi set"
            : box.Security is { } security ? $"{box.Ssid} ({Name(security)}{CaCert(box, security)})" : box.Ssid;
        var updates = !box.OtaEnabled
            ? "updates off"
            : box.Repository is null ? "updates on" : $"updates on from {box.Repository}";
        return $"{server} · {wifi} · {updates}";
    }

    // Enterprise WiFi checks the server against /ca-cert.pem; without it the box cannot join.
    private static string CaCert(BoxLocation box, WifiSecurity security) =>
        security is WifiSecurity.Peap or WifiSecurity.Ttls && !box.HasCaCert ? ", no CA certificate" : "";

    private static string Plain(string url) => url.EndsWith('/') ? url[..^1] : url;

    private static string WithoutScheme(string url) =>
        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? url["https://".Length..] : url;

    private static string Name(WifiSecurity security) => security switch
    {
        WifiSecurity.Wpa2Personal => "WPA2",
        WifiSecurity.Wpa3Personal => "WPA3",
        WifiSecurity.Peap => "PEAP",
        WifiSecurity.Ttls => "TTLS",
        _ => security.ToString(),
    };
}
