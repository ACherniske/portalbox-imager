using System.Text.Json.Nodes;

namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// A site as JSON. The store and the export share this shape; they differ in whether the id is
/// written and in how the two secrets are written (<c>passwordProtected</c> vs <c>password</c>).
/// </summary>
internal static class SiteJson
{
    public static JsonObject Write(SiteProfile site, bool withId, string secretSuffix, Func<string, string> encode)
    {
        var o = new JsonObject { ["format"] = 1 };
        if (withId)
        {
            o["id"] = site.Id;
        }

        o["name"] = site.Name;
        o["serverUrl"] = site.ServerUrl;
        o["wifi"] = new JsonObject
        {
            ["ssid"] = site.Wifi.Ssid,
            ["security"] = site.Wifi.Security.ToString(),
            ["password" + secretSuffix] = encode(site.Wifi.Password),
            ["username"] = site.Wifi.Username,
            ["identity"] = site.Wifi.Identity,
            ["caCertPem"] = site.Wifi.CaCertPem,
            ["bssid"] = site.Wifi.Bssid,
        };
        o["ota"] = new JsonObject
        {
            ["enabled"] = site.Ota.Enabled,
            ["repository"] = site.Ota.Repository,
            ["token" + secretSuffix] = encode(site.Ota.Token),
            ["ignore"] = new JsonArray(site.Ota.Ignore.Select(p => (JsonNode?)p).ToArray()),
        };
        return o;
    }

    public static SiteProfile Read(JsonObject o, string id, string secretSuffix, Func<string, string> decode)
    {
        JsonRead.Format1(o);
        var wifi = JsonRead.Object(o, "wifi");
        var ota = JsonRead.Object(o, "ota");
        return new SiteProfile(
            id,
            JsonRead.Str(o, "name"),
            JsonRead.Str(o, "serverUrl"),
            new WifiSettings(
                JsonRead.Str(wifi, "ssid"),
                Security(JsonRead.Str(wifi, "security")),
                decode(JsonRead.Str(wifi, "password" + secretSuffix)),
                JsonRead.OptStr(wifi, "username"),
                JsonRead.OptStr(wifi, "identity"),
                JsonRead.OptStr(wifi, "caCertPem"),
                JsonRead.OptStr(wifi, "bssid")),
            new OtaSettings(
                JsonRead.Bool(ota, "enabled"),
                JsonRead.Str(ota, "repository"),
                decode(JsonRead.Str(ota, "token" + secretSuffix)),
                JsonRead.StrList(ota, "ignore")));
    }

    // Exact names only: Enum.TryParse would also accept "1" or "wpa2personal".
    private static WifiSecurity Security(string name) =>
        Enum.GetNames<WifiSecurity>().Contains(name, StringComparer.Ordinal)
            ? Enum.Parse<WifiSecurity>(name)
            : throw new FormatException("unknown WiFi security");
}
