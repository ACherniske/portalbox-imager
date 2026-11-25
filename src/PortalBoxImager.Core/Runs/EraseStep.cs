namespace PortalBoxImager.Core.Runs;

/// <summary>Wipes the whole flash, filesystem included, with esptool.</summary>
public sealed class EraseStep : IRunStep
{
    public string Title => "Erase";

    public async Task RunAsync(RunContext ctx, CancellationToken ct)
    {
        await ctx.Session.CloseAsync();
        var port = ctx.Session.Find().PortName;
        await ctx.Services.Flasher.EraseAsync(port, ctx.Log, BoxCalls.Flashing(ctx), ct);
    }
}
