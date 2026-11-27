using System.Text.RegularExpressions;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Deploy;
using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Runs;

/// <summary>What several steps do on the box's REPL: run a command, read the box, write and check files.</summary>
internal static partial class BoxCalls
{
    /// <summary>Generous for one command; the slowest (WiFi save, which encrypts) takes about a second.</summary>
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Hashing every file on the box reads the whole filesystem.</summary>
    public static readonly TimeSpan ReadBoxTimeout = TimeSpan.FromSeconds(60);

    public static Task<string> ExecAsync(RawRepl repl, BoxCommand cmd, CancellationToken ct) =>
        repl.ExecAsync(cmd, CommandTimeout, ct);

    public static async Task<BoxInfo> ReadBoxAsync(RawRepl repl, CancellationToken ct) =>
        BoxInfo.Parse(await repl.ExecAsync(BoxScripts.ReadBox(), ReadBoxTimeout, ct));

    /// <summary>The box's WiFi MAC as the server stores it (12 lowercase hex).</summary>
    /// <exception cref="ImagerException">The box printed something else.</exception>
    public static async Task<string> ReadMacAsync(RawRepl repl, CancellationToken ct)
    {
        var output = await ExecAsync(repl, BoxScripts.Mac(), ct);
        var line = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("@@", StringComparison.Ordinal));
        if (line is null || !MacPattern().IsMatch(line[2..]))
            throw new ImagerException("The box did not answer as expected.", "Press Try Again.");
        return line[2..];
    }

    [GeneratedRegex(@"\A[0-9a-f]{12}\z")]
    private static partial Regex MacPattern();

    /// <summary>
    /// Creates the folders, then writes each file (to a <c>.part</c> file renamed into place),
    /// reporting <paramref name="status"/> with the share of bytes written. No files still reports 100.
    /// </summary>
    public static async Task WriteFilesAsync(
        RawRepl repl, RunContext ctx, IReadOnlyList<(string Path, ReadOnlyMemory<byte> Data)> files, string status,
        CancellationToken ct)
    {
        if (files.Count == 0)
        {
            ctx.Progress.Report(new StepProgress(status, 100));
            return;
        }

        ctx.Progress.Report(new StepProgress(status, 0));
        await ExecAsync(repl, BoxScripts.MakeDirs(files.Select(f => f.Path)), ct);
        var total = Math.Max(1, files.Sum(f => (long)f.Data.Length));
        long done = 0;
        foreach (var (path, data) in files)
        {
            foreach (var chunk in BoxScripts.WriteFile(path, data))
                await ExecAsync(repl, chunk, ct);
            done += data.Length;
            ctx.Progress.Report(new StepProgress(status, 100.0 * done / total));
        }

        ctx.Progress.Report(new StepProgress(status, 100));
    }

    /// <summary>Throws <see cref="HashMismatchException"/> for the first expected file the box does not hold as sent.</summary>
    public static void Verify(RunContext ctx, BoxInfo box, IEnumerable<KeyValuePair<string, string>> expected)
    {
        foreach (var (path, sha) in expected)
        {
            if (box.Files.TryGetValue(path, out var actual) && string.Equals(actual, sha, StringComparison.Ordinal))
                continue;
            ctx.Log.Write($"{path} on the box: {actual ?? "missing"}, expected {sha}.");
            throw new HashMismatchException(path);
        }
    }

    /// <summary>esptool's progress as the step's.</summary>
    public static IProgress<FlashProgress> Flashing(RunContext ctx) =>
        new MappedProgress<FlashProgress>(p => ctx.Progress.Report(new StepProgress(p.Stage, p.Percent)));
}
