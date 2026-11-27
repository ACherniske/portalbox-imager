using System.Text;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Checks;

/// <summary>
/// Check Box's one read: stop the box at its prompt, read what the page shows, then restart it
/// into its app. It runs only reading scripts, so the imager changes nothing on the box.
/// </summary>
public sealed class BoxChecker(Services services, RunLog log)
{
    /// <summary>
    /// Reads the box on <paramref name="port"/>. Whatever happens once the port is open (an error,
    /// a cancel), the box is restarted into its app and the port closed before this returns.
    /// </summary>
    /// <exception cref="ImagerException">The box is unplugged, will not stop, or answers oddly.</exception>
    public async Task<BoxCheckResult> ReadAsync(BoxPort port, CancellationToken ct)
    {
        var session = new BoxSession(services, log, port);
        var opened = false;
        try
        {
            await session.LinkAsync(ct);
            opened = true;
            log.Write("Check Box: reading the box; nothing on it is changed.");
            var repl = await session.ReplAsync(ct);
            var mac = await BoxCalls.ReadMacAsync(repl, ct);
            var box = await BoxCalls.ReadBoxAsync(repl, ct);
            var location = BoxLocation.Parse(await BoxCalls.ExecAsync(repl, BoxScripts.ReadLocation(), ct));
            var pins = await ReadTextAsync(repl, "/config/pins.py", ct);
            var settings = await ReadTextAsync(repl, "/config/settings.py", ct);
            var events = await ReadTextAsync(repl, "/log/events.log", ct);
            var eventsOld = await ReadTextAsync(repl, "/log/events.log.1", ct);
            log.Write($"Check Box: read MAC {mac}, {box.Files.Count} files, version {box.Version ?? "none"}.");
            return new BoxCheckResult(mac, box, location, Utf8(pins), Utf8(settings), events, eventsOld);
        }
        finally
        {
            if (opened)
                await RestartAsync(session);
            await session.CloseAsync();
        }
    }

    private static async Task<byte[]?> ReadTextAsync(RawRepl repl, string path, CancellationToken ct) =>
        BoxText.Parse(await BoxCalls.ExecAsync(repl, BoxScripts.ReadText(path), ct));

    private static string? Utf8(byte[]? data) => data is null ? null : Encoding.UTF8.GetString(data);

    // Back into its app even after a failure; a failed restart must not hide the first error.
    private async Task RestartAsync(BoxSession session)
    {
        try
        {
            await session.RestartAsync(CancellationToken.None);
            log.Write("Check Box: the box is starting its app again.");
        }
        catch (Exception e) when (e is ImagerException or IOException or InvalidOperationException
                                      or UnauthorizedAccessException or OperationCanceledException)
        {
            log.Write($"Check Box: could not restart the box: {e.Message}");
        }
    }
}
