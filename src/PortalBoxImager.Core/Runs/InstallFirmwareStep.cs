using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Runs;

/// <summary>
/// Flashes the release's MicroPython, then waits until it answers at the prompt. An erased box
/// formats its filesystem on the first boot, which can take a few seconds: up to 3 tries, 3 s apart.
/// With <paramref name="checkBox"/> (an update, whose files stay), it then reads the box again and
/// requires the new MicroPython to take this release's <c>.mpy</c> files: a wrong or half-written
/// image fails here, before the app is loaded onto it.
/// </summary>
public sealed class InstallFirmwareStep(bool checkBox = false) : IRunStep
{
    private const int Tries = 3;
    private static readonly TimeSpan BetweenTries = TimeSpan.FromSeconds(3);

    public string Title => "Install firmware";

    public async Task RunAsync(RunContext ctx, CancellationToken ct)
    {
        var release = ctx.Release ?? throw new InvalidOperationException("Install firmware runs after Download.");
        await ctx.Session.CloseAsync();
        var port = ctx.Session.Find().PortName;

        // esptool reads the image from a file; it lives only as long as the flash. One fixed name, so
        // a file left by a crash is overwritten by the next run instead of piling up.
        var dir = Path.Combine(ctx.Services.Paths.Local, "runs");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "firmware.bin");
        try
        {
            await File.WriteAllBytesAsync(file, release.Firmware, ct);
            await ctx.Services.Flasher.WriteAsync(port, file, ctx.Log, BoxCalls.Flashing(ctx), ct);
        }
        finally
        {
            Delete(ctx, file);
        }

        ctx.Progress.Report(new StepProgress("Waiting for MicroPython to start", null));
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var repl = await ctx.Session.ReplAsync(ct);
                if (checkBox)
                    await CheckBoxAsync(ctx, repl, release, ct);
                return;
            }
            catch (ImagerException e) when (attempt < Tries && e is NoReplException or BoxDisconnectedException)
            {
                ctx.Log.Write($"MicroPython is not answering yet ({e.Message}); trying again in {BetweenTries.TotalSeconds:0} s.");
                await ctx.Session.CloseAsync();
                await Task.Delay(BetweenTries, ctx.Services.Time, ct);
            }
        }
    }

    /// <summary>
    /// Best effort: esptool killed on cancel, or a virus scanner, can still hold the file, and that
    /// must not turn the flash's own outcome into a failure.
    /// </summary>
    private static void Delete(RunContext ctx, string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ctx.Log.Write($"Could not delete the firmware file {file}: {e.Message}");
        }
    }

    private static async Task CheckBoxAsync(RunContext ctx, RawRepl repl, ReleaseFiles release, CancellationToken ct)
    {
        var box = await BoxCalls.ReadBoxAsync(repl, ct);
        ctx.Box = box;
        if (box.MpyVersion == release.Bundle.Mpy)
            return;
        ctx.Log.Write($"After flashing, the box runs MicroPython for .mpy {box.MpyVersion}; the release needs {release.Bundle.Mpy}.");
        throw new ImagerException("The firmware did not install as expected.", "Press Try again.");
    }
}
