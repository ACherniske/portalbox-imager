namespace PortalBoxImager.Tests.Box;

/// <summary>What a CPython run printed and how it exited.</summary>
internal sealed record PyRun(int ExitCode, string Stdout, string Stderr)
{
    /// <summary>The text after <c>@@</c> on each line that starts with it.</summary>
    public IReadOnlyList<string> Marked =>
        Stdout.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("@@", StringComparison.Ordinal))
            .Select(l => l[2..]).ToList();
}
