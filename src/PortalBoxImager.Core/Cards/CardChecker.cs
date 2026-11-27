using PortalBoxImager.Core.Checks;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Cards;

/// <summary>
/// Card Check on one page: the first check pauses the box at its prompt and joins WiFi with the
/// box's own settings; later checks reuse that pause; <see cref="EndAsync"/> restarts the box into
/// its app. The run log says what each check found, never the card number or UID. After any
/// failure the box is reset (stopping a command still running), its output thrown away unlogged
/// for <see cref="DiscardFor"/>, and the port closed, so no later reader sees the rest of a hidden
/// reply; the next check pauses the box again.
/// </summary>
public sealed class CardChecker(Services services, RunLog log, BoxPort port) : IAsyncDisposable
{
    /// <summary>The box's own WiFi retries take about 2 minutes.</summary>
    public static readonly TimeSpan WifiTimeout = TimeSpan.FromSeconds(150);

    /// <summary>How long the box waits for a card to be tapped.</summary>
    public static readonly TimeSpan CardWait = TimeSpan.FromSeconds(20);

    /// <summary>The card wait plus the server's answer and ending its session.</summary>
    public static readonly TimeSpan CardTimeout = TimeSpan.FromSeconds(40);

    /// <summary>How long box output is thrown away after a failure's reset.</summary>
    public static readonly TimeSpan DiscardFor = TimeSpan.FromMilliseconds(300);

    private const string WifiMarker = "@@WIFI ";

    private readonly BoxSession session = new(services, log, port);

    // One user of the link at a time: End waits for a check still finishing.
    private readonly SemaphoreSlim gate = new(1, 1);

    // The pause in use, or null: the next check pauses the box first.
    private RawRepl? repl;
    private bool wifiUp;

    // The box may be sitting at its prompt: End restarts it.
    private bool paused;

    // Set by DisposeAsync inside the gate: a check queued behind it must not pause the box again.
    private bool disposed;

    /// <summary>
    /// Reads one card. Reports <c>"Joining WiFi…"</c> while a new pause joins WiFi, then
    /// <c>"Tap a card on the box…"</c>. When WiFi did not come up, a server answer is
    /// <see cref="CardOutcome.Unreachable"/> (<see cref="CardCheckResult.WithoutWifi"/>).
    /// </summary>
    /// <exception cref="ImagerException">The box is unplugged, will not stop, or answers oddly.</exception>
    public async Task<CardCheckResult> CheckAsync(IProgress<string> status, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(status);
        await gate.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            try
            {
                return await ReadCardAsync(status, ct);
            }
            catch (Exception e)
            {
                repl = null;
                await StopScriptAsync(e);
                await session.CloseAsync();
                throw;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    // A failed command may still be running, and its reply (a hidden one holds the card) can wait in
    // the USB bridge past a close until the port opens again: reset the box to stop it, and throw
    // away what arrives for a while, unlogged. The box then boots into its app.
    private async Task StopScriptAsync(Exception failure)
    {
        if (!paused || failure is BoxDisconnectedException)
            return;
        try
        {
            var link = await session.RestartAsync(CancellationToken.None);
            paused = false;
            var start = services.Time.GetTimestamp();
            TimeSpan left;
            while ((left = DiscardFor - services.Time.GetElapsedTime(start)) > TimeSpan.Zero)
                await LinkCalls.ReadAsync(link, left, CancellationToken.None);
            log.Write("Card check: the box is starting its app again (its output for a moment is not logged).");
        }
        catch (Exception e) when (e is ImagerException or IOException or InvalidOperationException
                                      or UnauthorizedAccessException)
        {
            log.Write($"Card check: could not restart the box: {e.Message}");
        }
    }

    private async Task<CardCheckResult> ReadCardAsync(IProgress<string> status, CancellationToken ct)
    {
        if (repl is null)
        {
            await session.LinkAsync(ct);
            paused = true;
            log.Write("Card check: pausing the box; nothing on it is changed.");
            repl = await session.ReplAsync(ct);
            status.Report("Joining WiFi…");
            wifiUp = Wifi(await repl.ExecAsync(CardScripts.SetUpWifi(), WifiTimeout, ct));
        }

        status.Report("Tap a card on the box…");
        var result = CardCheckResult.Parse(await repl.ExecAsync(CardScripts.CheckCard(CardWait), CardTimeout, ct));
        if (!wifiUp)
            result = CardCheckResult.WithoutWifi(result);
        log.Write(result.CardNumber is null
            ? $"Card check: no card; {result.Headline}"
            : $"Card check: card read; {result.Headline}" + (result.Detail is { } d ? "; " + d : ""));
        return result;
    }

    private bool Wifi(string replOutput)
    {
        var word = BoxReply.Line(replOutput, WifiMarker);
        log.Write(word switch
        {
            "ok" => "Card check: WiFi joined.",
            "fail" => "Card check: WiFi did not come up.",
            "none" => "Card check: the box has no WiFi settings.",
            _ => throw BoxReply.Unexpected(),
        });
        return word == "ok";
    }

    /// <summary>
    /// Restarts a paused box into its app and closes the port. Waits for a check still running
    /// (cancel it first). Safe to call twice, after a failure, or with no check; never throws.
    /// </summary>
    public Task EndAsync() => EndAsync(dispose: false);

    /// <summary><see cref="EndAsync()"/>, and any later <see cref="CheckAsync"/> throws <see cref="ObjectDisposedException"/>.</summary>
    public async ValueTask DisposeAsync() => await EndAsync(dispose: true);

    private async Task EndAsync(bool dispose)
    {
        await gate.WaitAsync(CancellationToken.None);
        try
        {
            disposed |= dispose;
            repl = null;
            if (paused)
            {
                paused = false;
                try
                {
                    await session.RestartAsync(CancellationToken.None);
                    log.Write("Card check: the box is starting its app again.");
                }
                catch (Exception e) when (e is ImagerException or IOException or InvalidOperationException
                                              or UnauthorizedAccessException or OperationCanceledException)
                {
                    log.Write($"Card check: could not restart the box: {e.Message}");
                }
            }

            await session.CloseAsync();
        }
        finally
        {
            gate.Release();
        }
    }
}
