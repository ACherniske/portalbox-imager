using System.Text;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>
/// An <see cref="ISerialLink"/> that answers writes from a script and records every write.
/// Bytes and strings map one to one (Latin-1). A read returns at most <see cref="MaxChunk"/>
/// pending bytes and moves <see cref="Time"/> by 1 ms, or, with nothing pending, moves it by the
/// whole wait and returns nothing.
/// </summary>
public sealed class ScriptedSerialLink(ManualTime time, string portName = "COM7") : ISerialLink
{
    private readonly List<(Func<string, bool> Match, string Reply, bool Once)> rules = [];
    private readonly StringBuilder pending = new();

    public ManualTime Time { get; } = time;

    public string PortName { get; } = portName;

    public List<string> Writes { get; } = [];

    public string Written => string.Concat(Writes);

    public int Resets { get; private set; }

    public int MaxChunk { get; set; } = int.MaxValue;

    /// <summary>Thrown by the next read or write once set.</summary>
    public Exception? Fail { get; set; }

    /// <summary>Called on every read with the time so far, before anything is returned.</summary>
    public Action<TimeSpan>? OnRead { get; set; }

    public static byte[] Bytes(string s) => Encoding.Latin1.GetBytes(s);

    /// <summary>When a single write equals <paramref name="written"/>, queue <paramref name="reply"/>.</summary>
    public ScriptedSerialLink On(string written, string reply, bool once = false) =>
        When(w => w == written, reply, once);

    public ScriptedSerialLink When(Func<string, bool> match, string reply, bool once = false)
    {
        rules.Add((match, reply, once));
        return this;
    }

    /// <summary>Queue output as if the box had just printed it.</summary>
    public void Emit(string output) => pending.Append(output);

    public Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Fail is not null)
            throw Fail;
        var text = Encoding.Latin1.GetString(data.Span);
        Writes.Add(text);
        foreach (var rule in rules.ToList())
        {
            if (!rule.Match(text))
                continue;
            pending.Append(rule.Reply);
            if (rule.Once)
                rules.Remove(rule);
            break;
        }

        return Task.CompletedTask;
    }

    public Task<byte[]> ReadAsync(TimeSpan wait, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        OnRead?.Invoke(Time.Elapsed);
        if (Fail is not null)
            throw Fail;
        if (pending.Length == 0)
        {
            Time.Advance(wait);
            return Task.FromResult(Array.Empty<byte>());
        }

        var n = Math.Min(MaxChunk, pending.Length);
        var chunk = pending.ToString(0, n);
        pending.Remove(0, n);
        Time.Advance(TimeSpan.FromMilliseconds(1));
        return Task.FromResult(Bytes(chunk));
    }

    /// <summary>Queued by every reset, as a box prints while it boots.</summary>
    public string? OnReset { get; set; }

    public void PulseReset()
    {
        if (Fail is not null)
            throw Fail;
        Resets++;
        pending.Append(OnReset);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
