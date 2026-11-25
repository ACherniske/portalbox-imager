using System.Text;

namespace PortalBoxImager.Core.Serial;

/// <summary>Follows the box's boot output until it reports to the server.</summary>
public static class BootWatcher
{
    private const string BootLine = "[BOOT] PortalBox bootloader starting...";
    private const string ReportPrefix = "[APP] Server startup report: ";

    /// <summary>
    /// Passes each non-empty output line to <paramref name="onLine"/> and returns at the first
    /// complete <c>[APP] Server startup report: ...</c> line. <see cref="StartupReport.Boots"/>
    /// counts bootloader starts (an OTA update restarts the box once more). Nothing within
    /// <paramref name="timeout"/> raises <see cref="NoStartupReportException"/>.
    /// </summary>
    public static async Task<StartupReport> WatchAsync(
        ISerialLink link, TimeSpan timeout, Action<string> onLine, CancellationToken ct, TimeProvider? time = null)
    {
        var clock = time ?? TimeProvider.System;
        var start = clock.GetTimestamp();
        var decoder = Encoding.UTF8.GetDecoder();
        var line = new StringBuilder();
        var boots = 0;

        TimeSpan left;
        while ((left = timeout - clock.GetElapsedTime(start)) > TimeSpan.Zero)
        {
            var bytes = await LinkCalls.ReadAsync(link, left, ct);
            var chars = new char[decoder.GetCharCount(bytes, flush: false)];
            decoder.GetChars(bytes, chars, flush: false);
            foreach (var c in chars)
            {
                if (c is not ('\r' or '\n'))
                {
                    line.Append(c);
                    continue;
                }

                if (line.Length == 0)
                    continue;
                var text = line.ToString();
                line.Clear();
                onLine(text);
                if (text.StartsWith(BootLine, StringComparison.Ordinal))
                    boots++;
                if (text.StartsWith(ReportPrefix, StringComparison.Ordinal))
                {
                    var result = text[ReportPrefix.Length..];
                    return new StartupReport(Map(result), result, boots);
                }
            }
        }

        if (line.Length > 0)
            onLine(line.ToString());
        throw new NoStartupReportException();
    }

    private static StartupResult Map(string result) => result switch
    {
        "ok" => StartupResult.Ok,
        "not registered" => StartupResult.NotRegistered,
        "out of service" => StartupResult.OutOfService,
        _ => StartupResult.Error,
    };
}
