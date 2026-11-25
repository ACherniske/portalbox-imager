using System.Globalization;
using System.Text.RegularExpressions;

namespace PortalBoxImager.Core.Flashing;

/// <summary>
/// Reads esptool v5.6.0's output, one line at a time. The strings come from bench captures
/// (bench-notes.md); a different esptool version may word them differently, which is why the
/// version is pinned.
/// </summary>
public static partial class EsptoolOutput
{
    /// <summary>The percentage in a <c>Writing at 0x0001ab49 &gt;   2.8% 32.00kB/1.12MB [2s]</c> line, else null.</summary>
    public static double? Percent(string line)
    {
        var m = ProgressLine().Match(line);
        return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>A failure staff can fix, if this line reports one.</summary>
    public static FlashFailure? Failure(string line)
    {
        if (line.Contains("Failed to connect to ESP32-S3", StringComparison.Ordinal))
            return FlashFailure.CannotConnect;
        if (line.Contains("PermissionError(13,", StringComparison.Ordinal))
            return FlashFailure.PortBusy;
        return null;
    }

    /// <summary>The detail line esptool prints when the port does not exist (board unplugged).</summary>
    public static bool IsPortMissing(string line) => line.Contains("FileNotFoundError(2,", StringComparison.Ordinal);

    /// <summary>esptool read the written flash back and its hash matched.</summary>
    public static bool IsVerified(string line) => line.StartsWith("Hash of data verified", StringComparison.Ordinal);

    /// <summary>esptool finished erasing the whole flash.</summary>
    public static bool IsErased(string line) => line.StartsWith("Flash memory erased successfully", StringComparison.Ordinal);

    [GeneratedRegex(@"^Writing at 0x[0-9a-f]+\s.*?(\d{1,3}\.\d)%", RegexOptions.CultureInvariant)]
    private static partial Regex ProgressLine();
}
