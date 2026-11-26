using System.Text.RegularExpressions;

namespace PortalBoxImager.Core.Settings;

/// <summary>
/// How the hardware editor shows one setting, worked out from the release's file alone so a new
/// release needs no tool update: its kind, a readable label (<c>LED_COUNT</c> is "LED Count"),
/// the values a <see cref="DisplayKind.Choice"/> offers, and the file's time unit in milliseconds
/// for a <see cref="DisplayKind.Duration"/> (1 for <c>_MS</c>, 1000 for <c>_S</c>; 0 otherwise).
/// </summary>
public sealed partial record SettingDisplay(DisplayKind Kind, string Label, IReadOnlyList<string> Options, long UnitMs)
{
    private const string EnablePrefix = "ENABLE_";

    // Abbreviations kept in capitals in labels.
    private static readonly HashSet<string> Abbreviations =
    [
        "AC", "API", "CS", "DC", "GPIO", "I2C", "ID", "IO", "LED", "MISO", "MOSI", "OTA", "PWM", "RFID", "RGB",
        "RST", "RX", "SCK", "SCL", "SDA", "SPI", "TX", "UART", "URL", "USB",
    ];

    /// <param name="inPinsFile">True for a setting from <c>pins.py</c>, where numbers and <c>None</c> are GPIOs.</param>
    public static SettingDisplay For(Setting setting, bool inPinsFile = false)
    {
        var name = setting.Name;
        if (inPinsFile && (setting.Kind == SettingKind.None || (setting.Kind == SettingKind.Int && !NotAPin(name))))
            return new(DisplayKind.Pin, LabelFor(name), [], 0);

        switch (setting.Kind)
        {
            case SettingKind.Int when name.StartsWith(EnablePrefix, StringComparison.Ordinal)
                                      && setting.Default is SettingValue.Int { Value: 0 or 1 }
                                      && name.Length > EnablePrefix.Length:
                return new(DisplayKind.Toggle, LabelFor(name[EnablePrefix.Length..]), [], 0);
            case SettingKind.Int when name.EndsWith("_MS", StringComparison.Ordinal) && name.Length > 3:
                return new(DisplayKind.Duration, LabelFor(name[..^3]), [], 1);
            case SettingKind.Int when name.EndsWith("_S", StringComparison.Ordinal) && name.Length > 2:
                return new(DisplayKind.Duration, LabelFor(name[..^2]), [], 1000);
            case SettingKind.Int:
                return new(DisplayKind.Number, LabelFor(name), [], 0);
            case SettingKind.Str:
                var options = Quoted().Matches(setting.Comment ?? "")
                    .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                return options.Count >= 2 && setting.Default is SettingValue.Str s && options.Contains(s.Value)
                    ? new(DisplayKind.Choice, LabelFor(name), options, 0)
                    : new(DisplayKind.Text, LabelFor(name), [], 0);
            default:
                return new(DisplayKind.Fixed, LabelFor(name), [], 0);
        }
    }

    /// <summary>
    /// <c>NAME_PARTS</c> as "Name Parts": each word capitalised, known abbreviations in capitals
    /// (a plural one keeps a small s: <c>LEDS</c> is "LEDs").
    /// </summary>
    public static string LabelFor(string name) =>
        string.Join(' ', name.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(Word));

    private static bool NotAPin(string name) =>
        name.EndsWith("_ID", StringComparison.Ordinal)
        || name.EndsWith("_BAUDRATE", StringComparison.Ordinal)
        || name.EndsWith("_FREQ", StringComparison.Ordinal);

    private static string Word(string word)
    {
        if (word == "WIFI")
            return "WiFi";
        if (Abbreviations.Contains(word))
            return word;
        if (word.Length > 1 && word.EndsWith('S') && Abbreviations.Contains(word[..^1]))
            return word[..^1] + "s";
        return word[..1].ToUpperInvariant() + word[1..].ToLowerInvariant();
    }

    [GeneratedRegex(@"'([^']*)'|""([^""]*)""")]
    private static partial Regex Quoted();
}
