using System.Diagnostics;
using System.Text;

namespace PortalBoxImager.Core.Flashing;

/// <summary>
/// <see cref="IProcessRunner"/> over <see cref="Process"/>, with no window. Reads stdout and stderr
/// as raw text so <c>\r</c>-only progress updates arrive as their own lines.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    /// <summary>How long to wait for output to end after killing a cancelled process tree.</summary>
    private static readonly TimeSpan DrainAfterKill = TimeSpan.FromSeconds(5);

    public async Task<int> RunAsync(string exe, IReadOnlyList<string> args, Action<string> onLine, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        // esptool is Python: without this it holds redirected output back in blocks.
        start.Environment["PYTHONUNBUFFERED"] = "1";

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException($"{exe} did not start.");

        var gate = new object();
        void Emit(string line)
        {
            lock (gate)
                onLine(line);
        }

        var pumps = Task.WhenAll(Pump(process.StandardOutput, Emit), Pump(process.StandardError, Emit));
        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It exited on its own just now.
            }

            await Task.WhenAny(pumps, Task.Delay(DrainAfterKill, CancellationToken.None));
            throw;
        }

        await pumps;
        return process.ExitCode;
    }

    private static async Task Pump(StreamReader reader, Action<string> emit)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        int read;
        while ((read = await reader.ReadAsync(buffer)) > 0)
        {
            foreach (var c in buffer.AsSpan(0, read))
            {
                if (c is '\r' or '\n')
                {
                    if (line.Length > 0)
                        emit(line.ToString());
                    line.Clear();
                }
                else
                {
                    line.Append(c);
                }
            }
        }

        if (line.Length > 0)
            emit(line.ToString());
    }
}
