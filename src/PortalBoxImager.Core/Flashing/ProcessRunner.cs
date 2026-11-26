using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;

namespace PortalBoxImager.Core.Flashing;

/// <summary>
/// <see cref="IProcessRunner"/> over <see cref="Process"/>, with no window. Reads stdout and stderr
/// as raw text so <c>\r</c>-only progress updates arrive as their own lines. If the line handler
/// throws, output is still drained (so the program never blocks on a full pipe) but no further lines
/// are passed on; the handler's exception is rethrown once the program has finished.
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
        // esptool is Python: without these it holds redirected output back in blocks, and writes it
        // in the ANSI code page (localized Windows error text would arrive garbled).
        start.Environment["PYTHONUNBUFFERED"] = "1";
        start.Environment["PYTHONIOENCODING"] = "utf-8";

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException($"{exe} did not start.");

        var gate = new object();
        Exception? handlerFailed = null;
        void Emit(string line)
        {
            lock (gate)
            {
                if (handlerFailed is not null)
                    return;
                try
                {
                    onLine(line);
                }
                catch (Exception e)
                {
                    handlerFailed = e;
                }
            }
        }

        var pumps = Task.WhenAll(Pump(process.StandardOutput, Emit), Pump(process.StandardError, Emit));
        try
        {
            await process.WaitForExitAsync(ct);
            // A child that outlived the program may still hold the pipes; cancelling stops waiting for it.
            await pumps.WaitAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            KillTree(process);
            await Task.WhenAny(pumps, Task.Delay(DrainAfterKill, CancellationToken.None));
            throw;
        }

        if (handlerFailed is not null)
            ExceptionDispatchInfo.Throw(handlerFailed);
        return process.ExitCode;
    }

    private static void KillTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException or NotSupportedException)
        {
            // It exited on its own just now, or Windows would not end part of the tree: either way the
            // cancel stands, and it must not turn into a failure.
        }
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
