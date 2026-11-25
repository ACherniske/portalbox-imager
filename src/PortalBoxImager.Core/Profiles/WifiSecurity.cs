namespace PortalBoxImager.Core.Profiles;

/// <summary>How a box joins the site's WiFi. PEAP and TTLS are WPA2-Enterprise.</summary>
public enum WifiSecurity
{
    Wpa2Personal,
    Wpa3Personal,
    Peap,
    Ttls,
}
