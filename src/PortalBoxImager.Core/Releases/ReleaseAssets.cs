namespace PortalBoxImager.Core.Releases;

/// <summary>The file names a firmware release publishes, and the repo files a run takes at its tag.</summary>
public static class ReleaseAssets
{
    /// <summary>MicroPython for the ESP32-S3, flashed at 0x0.</summary>
    public const string Firmware = "portalbox-firmware-esp32s3.bin";

    /// <summary>The app, as a bundle (see <see cref="Bundles.Bundle"/>).</summary>
    public const string Bundle = "portalbox.bundle";

    /// <summary>Repo path of the pin settings at the release tag (on the box it is /config/pins.py).</summary>
    public const string PinsPath = "src/config/pins.py";

    /// <summary>Repo path of the box settings at the release tag (on the box it is /config/settings.py).</summary>
    public const string SettingsPath = "src/config/settings.py";
}
