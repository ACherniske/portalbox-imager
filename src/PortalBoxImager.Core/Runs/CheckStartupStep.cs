using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Runs;

/// <summary>
/// Restarts the box into its app and waits for its server startup report: 4 minutes when the box
/// may check for updates first (updates on, or an update that keeps the box's own settings; not in
/// dev mode), else 90 s. When an update restarted
/// the box on the way, it is stopped once more to read the version it ended on, then restarted.
/// Any report counts as done; the finish view shows what the server said.
/// </summary>
public sealed class CheckStartupStep : IRunStep
{
    private static readonly TimeSpan Plain = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan WithUpdateCheck = TimeSpan.FromMinutes(4);

    public string Title => "Check startup";

    public async Task RunAsync(RunContext ctx, CancellationToken ct)
    {
        var checksUpdates = UpdatesOn(ctx.Options) && !ctx.KeepDevMode;
        var link = await ctx.Session.RestartAsync(ct);
        ctx.Progress.Report(new StepProgress(
            checksUpdates ? "The box is checking for updates" : "Waiting for the box to start", null));

        var report = await BootWatcher.WatchAsync(
            link, checksUpdates ? WithUpdateCheck : Plain, line => ctx.Log.Write("box: " + line), ct, ctx.Services.Time);
        ctx.Startup = report;
        ctx.Log.Write($"Startup report \"{report.Text}\" after {report.Boots} start(s).");
        // No boot line at all is a missed or garbled line, not an update restart.
        if (report.Boots <= 1)
        {
            ctx.FinalVersion = AppVersion(ctx);
            return;
        }

        ctx.Progress.Report(new StepProgress("Reading the version the box updated to", null));
        var repl = await ctx.Session.ReplAsync(ct);
        var box = await BoxCalls.ReadBoxAsync(repl, ct);
        ctx.FinalVersion = box.Version;
        ctx.Log.Write($"The box ended on {box.Version ?? "no recorded version"}.");
        await ctx.Session.RestartAsync(ct);
    }

    /// <summary>
    /// Whether the box's update settings may have updates on. An update that keeps the site keeps
    /// the box's own update settings, which the chosen site does not describe: assume on.
    /// </summary>
    private static bool UpdatesOn(RunOptions o) =>
        (o.Mode == RunMode.Update && !o.ReplaceSite) || o.Site.Ota.Enabled;

    /// <summary>
    /// The release's tag when every release file on the box (as last read) hashes as published;
    /// otherwise the version <c>/ota/state.json</c> records, which an app load clears.
    /// </summary>
    private static string? AppVersion(RunContext ctx)
    {
        var box = ctx.Box;
        var release = ctx.Release ?? throw new InvalidOperationException("Check startup runs after Download.");
        if (box is null)
            return null;
        var runsRelease = release.Bundle.Hashes.All(
            f => box.Files.TryGetValue(f.Key, out var sha) && string.Equals(sha, f.Value, StringComparison.Ordinal));
        return runsRelease ? ctx.Options.Tag : box.Version;
    }
}
