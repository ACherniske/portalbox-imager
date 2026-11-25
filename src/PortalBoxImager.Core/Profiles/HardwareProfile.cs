using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.Core.Profiles;

/// <summary>A saved hardware build: overrides applied to the release's <c>pins.py</c> and <c>settings.py</c>.</summary>
public sealed record HardwareProfile(
    string Id,
    string Name,
    IReadOnlyDictionary<string, SettingValue> Pins,
    IReadOnlyDictionary<string, SettingValue> Settings);
