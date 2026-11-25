using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.Tests.Profiles;

public static class Samples
{
    public static SiteProfile Personal { get; } = new(
        "0f1e2d3c4b5a69788796a5b4c3d2e1f0",
        "Example Makerspace",
        "https://portal.example.edu",
        new WifiSettings("ExampleNet", WifiSecurity.Wpa2Personal, "S3cret-pw", null, null, null, null),
        new OtaSettings(true, "ACherniske/portalbox-firmware", "ghp_example", ["/config/keep.txt", "/data"]));

    public static SiteProfile Enterprise { get; } = new(
        "enterprise-1",
        "Campus Lab",
        "https://portal.example.edu/lab",
        new WifiSettings(
            "ExampleNet-Secure",
            WifiSecurity.Ttls,
            "p\"w\\ünï",
            "jdoe",
            "anon@example.edu",
            "-----BEGIN CERTIFICATE-----\nMIIB\n-----END CERTIFICATE-----\n",
            "aa:bb:cc:dd:ee:ff"),
        new OtaSettings(false, "owner/repo", "", []));

    public static HardwareProfile Hardware { get; } = new(
        "hw-1",
        "Rev C board",
        new Dictionary<string, SettingValue>
        {
            ["PIN_RELAY"] = new SettingValue.Int(5),
            ["PIN_BUZZER"] = new SettingValue.Int(-1),
            ["BIG"] = new SettingValue.Int(long.MaxValue),
        },
        new Dictionary<string, SettingValue>
        {
            ["DISPLAY"] = new SettingValue.Str("st7789 \"wide\"\n"),
            ["TIMEOUT_MS"] = new SettingValue.Int(250),
        });
}
