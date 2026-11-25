using PortalBoxImager.Core.Bundles;

namespace PortalBoxImager.Core.Releases;

/// <summary>Everything a run takes from one release: firmware image, app bundle, and the two settings files at the tag.</summary>
public sealed record ReleaseFiles(string Tag, byte[] Firmware, Bundle Bundle, string PinsPy, string SettingsPy);
