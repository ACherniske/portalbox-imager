using System.Text;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Logging;

namespace PortalBoxImager.Core.Serial;

/// <summary>
/// Runs Python on the box through MicroPython's raw REPL. Every command and reply is logged as
/// one whole entry (so the run log can mask secrets), with the command's secrets registered first.
/// All waiting happens in <see cref="ISerialLink.ReadAsync"/>; <c>time</c> only measures it.
/// </summary>
public sealed class RawRepl(ISerialLink link, RunLog log, TimeProvider? time = null)
{
    private const byte CtrlA = 0x01, CtrlB = 0x02, CtrlC = 0x03, CtrlD = 0x04;
    private const int ChunkBytes = 256;

    private static readonly TimeSpan CtrlCEvery = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan CtrlCFor = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan AfterCtrlB = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan ProbeWait = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RawBannerWait = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ChunkPause = TimeSpan.FromMilliseconds(10);

    private static readonly byte[] RawBanner = "raw REPL; CTRL-B to exit\r\n>"u8.ToArray();
    private static readonly byte[] Ok = "OK"u8.ToArray();

    // Built from two parts so the echoed command cannot be mistaken for the answer.
    private const string Probe = "print(\"REPL\" + \" OK\")\r";
    private static readonly byte[] ProbeAnswer = "REPL OK"u8.ToArray();

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly List<byte> received = [];
    private bool inRaw;

    // A command ended without its whole reply (cancelled, timed out, box lost): it may still be
    // running, or half its code may sit in the box's input line.
    private bool unsure;

    /// <summary>
    /// The firmware's <c>to_repl</c>: reset the box, then Ctrl-C every 100 ms for 4 s to stop
    /// <c>main.py</c> in its safe-mode wait, Ctrl-B for the normal prompt, and check it answers.
    /// </summary>
    public async Task StopAtReplAsync(CancellationToken ct)
    {
        inRaw = false;
        unsure = false;   // the reset ends whatever was running
        received.Clear();
        log.Write("Restarting the box and stopping it at the MicroPython prompt.");

        LinkCalls.PulseReset(link);
        var start = clock.GetTimestamp();
        while (clock.GetElapsedTime(start) < CtrlCFor)
        {
            await LinkCalls.WriteAsync(link, new[] { CtrlC }, ct);
            await ReadForAsync(CtrlCEvery, ct);
        }

        await LinkCalls.WriteAsync(link, new[] { CtrlB }, ct);
        await ReadForAsync(AfterCtrlB, ct);
        await LinkCalls.WriteAsync(link, Encoding.UTF8.GetBytes(Probe), ct);
        var answered = await ReadUntilAsync(() => IndexOf(ProbeAnswer, 0) >= 0, ProbeWait, ct);

        log.Write("Box output while stopping:\n" + Received(0, received.Count));
        if (!answered)
            throw new NoReplException();
    }

    /// <summary>
    /// Runs <paramref name="cmd"/> and returns what it printed. A Python error on the box raises
    /// <see cref="BoxScriptException"/>; no complete reply within <paramref name="timeout"/> raises
    /// <see cref="BoxNoAnswerException"/>. After any failure but a Python error, the next call first
    /// interrupts the box and enters raw mode again, so it never reads an earlier command's reply.
    /// </summary>
    public async Task<string> ExecAsync(BoxCommand cmd, TimeSpan timeout, CancellationToken ct)
    {
        // A bare Ctrl-D in raw mode is a soft reset, not an empty command.
        ArgumentException.ThrowIfNullOrEmpty(cmd.Code);
        ct.ThrowIfCancellationRequested();
        foreach (var secret in cmd.Secrets)
            log.AddSecret(secret);
        log.Write("REPL <<< " + (cmd.LogText ?? cmd.Code));

        try
        {
            return await RunAsync(cmd, timeout, ct);
        }
        catch (Exception e) when (e is not BoxScriptException)
        {
            inRaw = false;
            unsure = true;
            throw;
        }
    }

    private async Task<string> RunAsync(BoxCommand cmd, TimeSpan timeout, CancellationToken ct)
    {
        if (!inRaw)
            await EnterRawAsync(ct);

        var start = clock.GetTimestamp();
        received.Clear();
        var code = Encoding.UTF8.GetBytes(cmd.Code);
        for (var at = 0; at < code.Length; at += ChunkBytes)
        {
            if (at > 0)
                await ReadForAsync(ChunkPause, ct);
            await LinkCalls.WriteAsync(link, code.AsMemory(at, Math.Min(ChunkBytes, code.Length - at)), ct);
        }

        await LinkCalls.WriteAsync(link, new[] { CtrlD }, ct);

        (int Ok, int End1, int End2)? reply = null;
        var complete = await ReadUntilAsync(() => (reply = ParseReply()) is not null, timeout - clock.GetElapsedTime(start), ct);
        if (!complete || reply is not { } r)
        {
            log.Write("Box went quiet after:\n" + Received(0, received.Count));
            throw new BoxNoAnswerException();
        }

        var stdout = Received(r.Ok + Ok.Length, r.End1);
        var stderr = Received(r.End1 + 1, r.End2);
        if (stdout.Length > 0)
            log.Write("REPL >>> " + stdout);
        if (stderr.Length > 0)
        {
            log.Write("REPL error: " + stderr);
            throw new BoxScriptException(stderr);
        }

        return stdout;
    }

    /// <summary>Back to the normal <c>&gt;&gt;&gt;</c> prompt.</summary>
    public async Task LeaveRawAsync(CancellationToken ct)
    {
        await LinkCalls.WriteAsync(link, new[] { CtrlB }, ct);
        inRaw = false;
    }

    private async Task EnterRawAsync(CancellationToken ct)
    {
        // Ctrl-C stops a command still running (and clears a half-sent line); Ctrl-A then resets the
        // raw REPL. Everything the box sent before handling Ctrl-A arrives before its banner, so an
        // old reply can never be read as the next command's.
        if (unsure)
            await LinkCalls.WriteAsync(link, new[] { CtrlC, CtrlC }, ct);
        received.Clear();
        await LinkCalls.WriteAsync(link, new[] { CtrlA }, ct);
        if (!await ReadUntilAsync(() => IndexOf(RawBanner, 0) >= 0, RawBannerWait, ct))
        {
            log.Write("Box did not enter raw REPL; it sent:\n" + Received(0, received.Count));
            throw new NoReplException();
        }

        inRaw = true;
        unsure = false;
    }

    /// <summary>Positions of <c>OK</c> and the two Ctrl-D that end stdout and stderr, once all have arrived.</summary>
    private (int Ok, int End1, int End2)? ParseReply()
    {
        var ok = IndexOf(Ok, 0);
        if (ok < 0)
            return null;
        var end1 = received.IndexOf(CtrlD, ok + Ok.Length);
        if (end1 < 0)
            return null;
        var end2 = received.IndexOf(CtrlD, end1 + 1);
        return end2 < 0 ? null : (ok, end1, end2);
    }

    private async Task ReadForAsync(TimeSpan span, CancellationToken ct)
    {
        var start = clock.GetTimestamp();
        TimeSpan left;
        while ((left = span - clock.GetElapsedTime(start)) > TimeSpan.Zero)
            received.AddRange(await LinkCalls.ReadAsync(link, left, ct));
    }

    private async Task<bool> ReadUntilAsync(Func<bool> done, TimeSpan span, CancellationToken ct)
    {
        var start = clock.GetTimestamp();
        while (!done())
        {
            var left = span - clock.GetElapsedTime(start);
            if (left <= TimeSpan.Zero)
                return false;
            received.AddRange(await LinkCalls.ReadAsync(link, left, ct));
        }

        return true;
    }

    private int IndexOf(byte[] needle, int from)
    {
        for (var i = from; i <= received.Count - needle.Length; i++)
        {
            var j = 0;
            while (j < needle.Length && received[i + j] == needle[j])
                j++;
            if (j == needle.Length)
                return i;
        }

        return -1;
    }

    private string Received(int from, int to) =>
        Encoding.UTF8.GetString(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(received)[from..to]);
}
