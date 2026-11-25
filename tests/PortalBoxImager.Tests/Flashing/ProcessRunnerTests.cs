using System.Diagnostics;
using PortalBoxImager.Core.Flashing;

namespace PortalBoxImager.Tests.Flashing;

public class ProcessRunnerTests
{
    private static readonly string Cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
    private static readonly string PowerShell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    private static async Task<(int Exit, List<string> Lines)> Run(string exe, params string[] args)
    {
        var lines = new List<string>();
        var exit = await new ProcessRunner().RunAsync(exe, args, lines.Add, CancellationToken.None);
        return (exit, lines);
    }

    [Fact]
    public async Task RunAsync_ReturnsExitCodeAndLinesFromBothStreams()
    {
        var (exit, lines) = await Run(Cmd, "/c", "echo one& (echo two)1>&2& exit /b 3");

        Assert.Equal(3, exit);
        Assert.Equal(["one", "two"], lines.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task RunAsync_SplitsOnCarriageReturnAndNewline_DropsEmptyPieces()
    {
        var (exit, lines) = await Run(PowerShell, "-NoProfile", "-NonInteractive", "-Command",
            "[Console]::Out.Write(\"a 1%`rb 2%`r`n`r`n`nlast\")");

        Assert.Equal(0, exit);
        Assert.Equal(["a 1%", "b 2%", "last"], lines);
    }

    [Fact]
    public async Task RunAsync_Cancel_KillsTheTreeAndThrows()
    {
        using var cts = new CancellationTokenSource();
        var lines = new List<string>();
        var timer = Stopwatch.StartNew();

        var run = new ProcessRunner().RunAsync(Cmd, ["/c", "ping -n 30 127.0.0.1"], l =>
        {
            lock (lines)
                lines.Add(l);
            cts.Cancel();
        }, cts.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(4), $"took {timer.Elapsed}");
        Assert.NotEmpty(lines);
    }

    [Fact]
    public async Task RunAsync_AlreadyCancelled_DoesNotStart()
    {
        // Starting a missing exe would throw Win32Exception, so a cancellation proves nothing started.
        var missing = Path.Combine(AppContext.BaseDirectory, "no-such-tool.exe");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ProcessRunner().RunAsync(missing, [], _ => { }, new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task RunAsync_ReturnsOnlyAfterTheLastLine()
    {
        var (exit, lines) = await Run(Cmd, "/c", "for /L %i in (1,1,2000) do @echo line%i");
        var count = lines.Count;

        Assert.Equal(0, exit);
        Assert.Equal(2000, count);
        Assert.Equal("line2000", lines[^1]);
    }

    [Fact]
    public async Task RunAsync_WaitsForOutputOfChildrenThatOutliveTheParent()
    {
        // Like esptool's PyInstaller launcher: the work (and the last lines) can come from a child.
        // cmd exits at once; ping keeps the inherited pipe and prints its summary about 1 s later.
        var (_, lines) = await Run(Cmd, "/c", "start /b ping -n 2 127.0.0.1");
        var snapshot = lines.ToList();

        Assert.True(snapshot.Count >= 6, string.Join(" | ", snapshot));
    }
}
