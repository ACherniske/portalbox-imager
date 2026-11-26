using System.Text;
using System.Text.RegularExpressions;
using PortalBoxImager.Core.Releases;

namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// Everything a site's boxes share: the Maker Portal server, WiFi and updates. People see a site as
/// a "location" (screens, messages and the <c>.pbloc</c> file type); the code keeps "site".
/// </summary>
public sealed partial record SiteProfile(string Id, string Name, string ServerUrl, WifiSettings Wifi, OtaSettings Ota)
{
    /// <summary>
    /// What stops <paramref name="site"/> from working on a box, in the editor's order; empty when
    /// nothing does. An empty server address is allowed (the box then accepts built-in test cards only).
    /// </summary>
    public static IReadOnlyList<string> Validate(SiteProfile site)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(site.Name))
            errors.Add("Give the location a name.");

        if (site.ServerUrl.Length > 0 && !IsHttpsAddress(site.ServerUrl))
            errors.Add("The Maker Portal address must be an https:// address, such as https://portal.example.edu.");

        var wifi = site.Wifi;
        var ssidBytes = Encoding.UTF8.GetByteCount(wifi.Ssid);
        if (ssidBytes == 0)
            errors.Add("Enter the network name.");
        else if (ssidBytes > 32)
            errors.Add($"The network name is {ssidBytes} bytes; a box takes at most 32.");

        switch (wifi.Security)
        {
            case WifiSecurity.Wpa2Personal or WifiSecurity.Wpa3Personal:
                if (wifi.Password.Length is < 8 or > 63)
                    errors.Add($"A {(wifi.Security == WifiSecurity.Wpa2Personal ? "WPA2" : "WPA3")} personal password must be 8 to 63 characters.");
                break;
            default:
                if (string.IsNullOrWhiteSpace(wifi.Username))
                    errors.Add("Enter the WiFi username.");
                if (wifi.Password.Length == 0)
                    errors.Add("Enter the WiFi password.");
                if (string.IsNullOrWhiteSpace(wifi.CaCertPem))
                    errors.Add("Choose the network's CA certificate.");
                else if (!CaCertificate.IsPem(wifi.CaCertPem))
                    errors.Add("The CA certificate is not a PEM certificate.");
                break;
        }

        if (wifi.Bssid is { Length: > 0 } bssid && !BssidPattern().IsMatch(bssid))
            errors.Add("The BSSID must look like aa:bb:cc:dd:ee:ff.");

        if (site.Ota.Enabled && !RepoRef.TryParse(site.Ota.Repository, out _))
            errors.Add("The update repository must be written owner/name, such as ACherniske/portalbox-firmware.");

        return errors;
    }

    /// <summary>True for an absolute <c>https://</c> address with a host name.</summary>
    public static bool IsHttpsAddress(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.Length > 0;

    [GeneratedRegex(@"\A[0-9A-Fa-f]{2}(?::[0-9A-Fa-f]{2}){5}\z")]
    private static partial Regex BssidPattern();
}
