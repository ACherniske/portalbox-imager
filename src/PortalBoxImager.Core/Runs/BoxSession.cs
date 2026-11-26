using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Runs;

/// <summary>
/// The run's connection to the box: at most one open link, and the REPL on it. The port is found
/// again before every open, since a reset or a replugged cable can move the board to another COM
/// name. esptool needs the port to itself, so steps close the session before flashing.
/// </summary>
public sealed class BoxSession(Services services, RunLog log, BoxPort port)
{
    private ISerialLink? link;
    private RawRepl? repl;

    /// <summary>Where the box was last found.</summary>
    public BoxPort Port { get; private set; } = port;

    /// <summary>Finds the box's port again.</summary>
    /// <exception cref="BoxDisconnectedException">The board is not plugged in.</exception>
    public BoxPort Find()
    {
        var found = services.Ports.Find(Port);
        if (found is null)
        {
            log.Write($"No port found for the box last seen on {Port.PortName}.");
            throw new BoxDisconnectedException();
        }

        if (found.PortName != Port.PortName)
            log.Write($"The box moved from {Port.PortName} to {found.PortName}.");
        Port = found;
        return found;
    }

    /// <summary>The open link, opening one on the box's current port if none is open.</summary>
    public Task<ISerialLink> LinkAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (link is null)
        {
            var name = Find().PortName;
            log.Write($"Opening {name}.");
            link = services.Links.Open(name);
        }

        return Task.FromResult(link);
    }

    /// <summary>
    /// The REPL on the open link. The first call on each link restarts the box and stops it at the
    /// MicroPython prompt; later calls return the same REPL.
    /// </summary>
    public async Task<RawRepl> ReplAsync(CancellationToken ct)
    {
        if (repl is not null)
            return repl;
        var opened = await LinkAsync(ct);
        var fresh = new RawRepl(opened, log, services.Time);
        await fresh.StopAtReplAsync(ct);
        repl = fresh;
        return fresh;
    }

    /// <summary>
    /// Leaves the REPL (if one is in use) and restarts the box through the reset line, so it boots
    /// into its app. Returns the link to watch the boot on; the next <see cref="ReplAsync"/> stops
    /// the box again.
    /// </summary>
    public async Task<ISerialLink> RestartAsync(CancellationToken ct)
    {
        var opened = await LinkAsync(ct);
        if (repl is not null)
        {
            await repl.LeaveRawAsync(ct);
            repl = null;
        }

        log.Write("Restarting the box.");
        LinkCalls.PulseReset(opened);
        return opened;
    }

    /// <summary>Closes the link, if one is open. Safe to call at any time.</summary>
    public async ValueTask CloseAsync()
    {
        var open = link;
        link = null;
        repl = null;
        if (open is null)
            return;
        try
        {
            await open.DisposeAsync();
        }
        catch (Exception e) when (e is IOException or ImagerException or InvalidOperationException or UnauthorizedAccessException)
        {
            // The port is already gone (cable pulled): there is nothing left to close.
            log.Write($"Closing {open.PortName}: {e.Message}");
        }

        log.Write($"Closed {open.PortName}.");
    }
}
