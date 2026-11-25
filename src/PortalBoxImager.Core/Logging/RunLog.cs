using System.Text;
using PortalBoxImager.Core.Box;

namespace PortalBoxImager.Core.Logging;

/// <summary>
/// One run's log: a file, the lines in memory, and an event for the details pane. Each
/// registered secret, raw and as it appears inside a <see cref="PyLiteral.Str"/> literal,
/// becomes <c>***</c> before a line reaches any of the three. Thread-safe.
/// </summary>
public sealed class RunLog : IDisposable
{
    private const string Mask = "***";

    private readonly object gate = new();
    private readonly StreamWriter file;
    private readonly TimeProvider time;
    private readonly List<string> lines = [];
    private readonly List<string> secrets = [];

    /// <summary>Opens (or appends to) <paramref name="filePath"/>, creating its folder.</summary>
    public RunLog(string filePath, TimeProvider? time = null)
    {
        this.time = time ?? TimeProvider.System;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        var stream = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.Read);
        file = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
    }

    /// <summary>Raised after each line is stored, on the writing thread.</summary>
    public event Action<string>? LineWritten;

    /// <summary>A copy of the lines so far, each <c>HH:mm:ss.fff text</c>.</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (gate)
                return lines.ToArray();
        }
    }

    /// <summary>Masks <paramref name="s"/> in every later line. Empty or null is ignored.</summary>
    public void AddSecret(string s)
    {
        if (string.IsNullOrEmpty(s))
            return;

        lock (gate)
        {
            Add(s);
            try
            {
                var literal = PyLiteral.Str(s);
                Add(literal[1..^1]);
            }
            catch (ArgumentException)
            {
                // A lone surrogate never reaches the box, so only the raw form can appear.
            }

            // Longest first, so a secret inside another never leaves the rest of the longer one.
            secrets.Sort((a, b) => b.Length.CompareTo(a.Length));
        }
    }

    /// <summary>Masks secrets in <paramref name="text"/>, then stores each of its lines with a timestamp.</summary>
    public void Write(string text)
    {
        string[] stamped;
        lock (gate)
        {
            foreach (var secret in secrets)
                text = text.Replace(secret, Mask, StringComparison.Ordinal);

            var stamp = time.GetLocalNow().ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
            stamped = text.Split('\n')
                .Select(l => $"{stamp} {l.TrimEnd('\r')}")
                .ToArray();
            foreach (var line in stamped)
            {
                file.WriteLine(line);
                lines.Add(line);
            }
        }

        foreach (var line in stamped)
            LineWritten?.Invoke(line);
    }

    public void Dispose() => file.Dispose();

    private void Add(string s)
    {
        if (!secrets.Contains(s, StringComparer.Ordinal))
            secrets.Add(s);
    }
}
