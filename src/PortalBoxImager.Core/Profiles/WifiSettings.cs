using System.Text;

namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// The WiFi a site's boxes join. <see cref="Username"/> and <see cref="Identity"/> are for
/// PEAP/TTLS only (a null identity means the username); <see cref="CaCertPem"/> is the
/// enterprise CA certificate written to the box as <c>/ca-cert.pem</c>; a null
/// <see cref="Bssid"/> lets the box pick the access point.
/// </summary>
public sealed record WifiSettings(
    string Ssid,
    WifiSecurity Security,
    string Password,
    string? Username,
    string? Identity,
    string? CaCertPem,
    string? Bssid)
{
    // The record's text form goes into logs and messages: never the password, and not the whole certificate.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Ssid = {Ssid}, Security = {Security}, Password = ***, Username = {Username}, ")
            .Append($"Identity = {Identity}, CaCertPem = {(CaCertPem is null ? "" : $"{CaCertPem.Length} characters")}, ")
            .Append($"Bssid = {Bssid}");
        return true;
    }
}
