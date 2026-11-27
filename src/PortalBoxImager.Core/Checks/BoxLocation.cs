using System.Text.Json;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Core.Checks;

/// <summary>
/// The location settings a box holds, as <see cref="Box.BoxScripts.ReadLocation"/> reads them on the box.
/// Null means not set (no file, a damaged file, or a value of the wrong type). <see cref="Url"/> <c>""</c>
/// is the firmware's built-in test cards. <see cref="Repository"/> is <c>user/repository</c>.
/// </summary>
public sealed record BoxLocation(string? Url, string? Ssid, WifiSecurity? Security, bool OtaEnabled, string? Repository, bool HasCaCert)
{
    public const string Marker = "@@LOC ";

    /// <summary>Reads the first line that starts with <see cref="Marker"/>, followed by a JSON object.</summary>
    /// <exception cref="ImagerException">No such line, or not a JSON object.</exception>
    public static BoxLocation Parse(string replOutput)
    {
        var line = BoxReply.Line(replOutput, Marker);
        try
        {
            using var doc = JsonDocument.Parse(line);
            var o = doc.RootElement;
            if (o.ValueKind != JsonValueKind.Object)
                throw BoxReply.Unexpected();

            var user = Str(o, "ota_user");
            var repo = Str(o, "ota_repository");
            return new BoxLocation(
                Str(o, "url"),
                Str(o, "ssid"),
                SecurityOf(o),
                Is(o, "ota_enabled", JsonValueKind.True),
                string.IsNullOrEmpty(user) || string.IsNullOrEmpty(repo) ? null : $"{user}/{repo}",
                Is(o, "ca_cert", JsonValueKind.True));
        }
        catch (JsonException e)
        {
            throw BoxReply.Unexpected(e);
        }
    }

    // The inverse of BoxScripts.WriteWifi: the firmware's NetworkType 0/1/2 and EAPMethod.
    private static WifiSecurity? SecurityOf(JsonElement o)
    {
        if (!o.TryGetProperty("network_type", out var t) || t.ValueKind != JsonValueKind.Number || !t.TryGetInt32(out var type))
            return null;
        return type switch
        {
            0 => WifiSecurity.Wpa2Personal,
            1 => WifiSecurity.Wpa3Personal,
            2 => Str(o, "eap_method") switch
            {
                "PEAP" => WifiSecurity.Peap,
                "TTLS" => WifiSecurity.Ttls,
                _ => null,
            },
            _ => null,
        };
    }

    private static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Is(JsonElement o, string name, JsonValueKind kind) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == kind;
}
