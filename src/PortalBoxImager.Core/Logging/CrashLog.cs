using System.Globalization;
using System.Text;

namespace PortalBoxImager.Core.Logging;

/// <summary>
/// The app's last resort: an error nothing else caught, written to <c>logs\&lt;yyyyMMdd-HHmmss&gt;-crash.log</c>.
/// Each exception in the chain gives its type and stack trace; only an <see cref="ImagerException"/>
/// gives its message, since any other message could hold a value the person typed (a password).
/// </summary>
public static class CrashLog
{
    /// <summary>The log's path, or null when it could not be written (never throws).</summary>
    public static string? Write(string logsDir, Exception error, DateTimeOffset now)
    {
        var text = new StringBuilder();
        text.Append("Unexpected error at ").AppendLine(now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture));
        for (Exception? e = error; e is not null; e = e.InnerException)
        {
            text.AppendLine();
            text.Append(e.GetType().FullName);
            if (e is ImagerException imager)
                text.Append(": ").Append(imager.Message).Append(' ').Append(imager.NextAction);
            text.AppendLine();
            if (e.StackTrace is { } stack)
                text.AppendLine(stack);
        }

        try
        {
            Directory.CreateDirectory(logsDir);
            var path = Path.Combine(logsDir, $"{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-crash.log");
            File.AppendAllText(path, text.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
