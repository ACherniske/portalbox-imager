namespace PortalBoxImager.Core.Runs;

/// <summary>
/// Stops the box at the prompt and reads it before an update changes anything. It refuses a box
/// the imager did not set up (no <c>recovery.py</c>) and one whose MicroPython cannot import this
/// release's <c>.mpy</c> files unless the firmware is reinstalled and the app loaded too (the old
/// app's files would not import on the new MicroPython). A box in dev mode stays in
/// it unless staff, asked, say to turn it off.
/// </summary>
public sealed class ReachBoxStep : IRunStep
{
    public string Title => "Reach the box";

    public async Task RunAsync(RunContext ctx, CancellationToken ct)
    {
        var o = ctx.Options;
        var release = ctx.Release ?? throw new InvalidOperationException("Reach the box runs after Download.");
        var repl = await ctx.Session.ReplAsync(ct);
        var box = await BoxCalls.ReadBoxAsync(repl, ct);
        ctx.Box = box;
        ctx.Log.Write($"The box runs MicroPython for .mpy {box.MpyVersion}, app {box.Version ?? "unknown"}, {box.Files.Count} files.");

        if (!box.HasRecovery)
            throw new ImagerException("This box was set up some other way.", "Use Set up a new box instead.");
        if (box.MpyVersion != release.Bundle.Mpy)
        {
            ctx.Log.Write($"{o.Tag} needs MicroPython for .mpy {release.Bundle.Mpy}.");
            if (!o.ReinstallFirmware)
            {
                throw new ImagerException(
                    $"This box's firmware is too old for {o.Tag}.",
                    o.LoadApp
                        ? "Press Start over, tick Reinstall the firmware too, then press Update this box."
                        : "Press Start over, tick Reinstall the firmware and Load the app, then press Update this box.");
            }

            // The app files on the box were built for the old MicroPython, which the new one cannot import.
            if (!o.LoadApp)
                throw new ImagerException("The app on this box will not run on the new firmware.", "Press Start over, tick Load the app too, then press Update this box.");
        }

        if (box.DevMode && !o.DevMode)
        {
            ctx.KeepDevMode = await ctx.Services.Prompt.AskAsync("This box is in dev mode.", "Keep dev mode", "Turn it off", ct);
            ctx.Log.Write(ctx.KeepDevMode ? "Staff kept dev mode." : "Staff turned dev mode off.");
        }
    }
}
