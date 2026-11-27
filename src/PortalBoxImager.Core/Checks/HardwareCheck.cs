using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.Core.Checks;

/// <summary>Compares the hardware settings on a box with a release's and the saved hardware builds.</summary>
public static class HardwareCheck
{
    /// <summary>
    /// One line about the box's <c>pins.py</c> and <c>settings.py</c>, compared by value (layout and
    /// comments don't matter) over the release's settings only:
    /// "Release defaults"; "Same as &lt;build&gt;" (the release with that build's overrides, first by
    /// name if several); else "Custom: N changes from &lt;tag&gt; (labels)", pins first, in file order.
    /// </summary>
    public static string Describe(string? boxPins, string? boxSettings, ReleaseFiles? release, IEnumerable<HardwareProfile> builds)
    {
        if (release is null)
            return "Choose a Firmware release to compare.";
        if (boxPins is null || boxSettings is null)
            return "Hardware settings not found on the box.";

        var files = new[]
        {
            (Release: SettingsFile.Parse(release.PinsPy).Settings, Box: Values(boxPins), Overrides: (Func<HardwareProfile, IReadOnlyDictionary<string, SettingValue>>)(b => b.Pins)),
            (Release: SettingsFile.Parse(release.SettingsPy).Settings, Box: Values(boxSettings), Overrides: b => b.Settings),
        };

        var changed = files
            .SelectMany(f => f.Release.Where(s => !SameOnBox(f.Box, s.Name, s.Default)))
            .Select(s => SettingDisplay.LabelFor(s.Name))
            .ToList();
        if (changed.Count == 0)
            return "Release defaults";

        var same = builds
            .OrderBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase)
            .FirstOrDefault(b => files.All(f => f.Release.All(s =>
                SameOnBox(f.Box, s.Name, f.Overrides(b).TryGetValue(s.Name, out var o) ? o : s.Default))));
        if (same is not null)
            return $"Same as {same.Name}";

        var changes = changed.Count == 1 ? "1 change" : $"{changed.Count} changes";
        return $"Custom: {changes} from {release.Tag} ({string.Join(", ", changed)})";
    }

    // Name -> value; a name set twice keeps its last value, as Python would.
    private static Dictionary<string, SettingValue?> Values(string text)
    {
        var values = new Dictionary<string, SettingValue?>(StringComparer.Ordinal);
        foreach (var s in SettingsFile.Parse(text).Settings)
            values[s.Name] = s.Default;
        return values;
    }

    private static bool SameOnBox(Dictionary<string, SettingValue?> box, string name, SettingValue? expected) =>
        box.TryGetValue(name, out var value) && Equals(value, expected);
}
