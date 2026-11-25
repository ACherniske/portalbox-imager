using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Runs;

/// <summary>
/// Flashes the release's MicroPython, then waits until it answers at the prompt. An erased box
/// formats its filesystem on the first boot, which can take a few seconds: up to 3 tries, 3 s apart.
/// </summary>
public sealed class InstallFirmwareStep : IRunStep
{
    private const int Tries = 3;
    private static readonly TimeSpan BetweenTries = TimeSpan.FromSeconds(3);

    public string Title => "Install firmware";

    public async Task RunAsync(RunContext ctx, CancellationToken ct)
    {
        var release = ctx.Release ?? throw new InvalidOperationException("Install firmware runs after Download.");
        await ctx.Session.CloseAsync();
        var port = ctx.Session.Find().PortName;

        // esptool reads the image from a file; it lives only as long as the flash.
        var dir = Path.Combine(ctx.Services.Paths.Local, "runs");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"firmware-{Guid.NewGuid():N}.bin");
        try
        {
            await File.WriteAllBytesAsync(file, release.Firmware, ct);
            await ctx.Services.Flasher.WriteAsync(port, file, ctx.Log, BoxCalls.Flashing(ctx), ct);
        }
        finally
        {
            File.Delete(file);
        }

        ctx.Progress.Report(new StepProgress("Waiting for MicroPython to start", null));
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ctx.Session.ReplAsync(ct);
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
}
