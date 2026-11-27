using System.Globalization;
using System.Text.RegularExpressions;

namespace PortalBoxImager.Core.Checks;

/// <summary>The end of a box's <c>/log/events.log</c>, ready to read.</summary>
public static partial class BoxLogLines
{
    // MicroPython on the ESP32 counts time from 2000-01-01 UTC; recovery.log starts each line with it.
    private static readonly DateTime Epoch = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The last <paramref name="count"/> lines. A line that starts with whole seconds since 2000
    /// and a space has that number replaced by the time in <paramref name="zone"/>
    /// (<c>yyyy-MM-dd HH:mm:ss</c>); every other line is left as it is.
    /// </summary>
    public static IReadOnlyList<string> Tail(string text, int count, TimeZoneInfo zone)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        return [.. lines.Skip(Math.Max(0, lines.Count - count)).Select(l => Readable(l, zone))];
    }

    private static string Readable(string line, TimeZoneInfo zone)
    {
        var m = Stamped().Match(line);
        if (!m.Success || !long.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            return line;
        var local = TimeZoneInfo.ConvertTimeFromUtc(Epoch.AddSeconds(seconds), zone);
        return local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + m.Groups[2].Value;
    }

    // Up to 10 digits: any later date than 2316 is not a box clock.
    [GeneratedRegex(@"^(\d{1,10}) (.*)$")]
    private static partial Regex Stamped();
}
