using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Deploy;

namespace PortalBoxImager.Core.Runs;

/// <summary>
/// Copies the app the way the firmware's <c>deploy.py</c> does: every bundle file that is missing
/// or differs, then reads the box back and requires every bundle file to hash as published, and
/// only then deletes the <c>.py</c> files the new <c>.mpy</c> replace and the old manifest (copy
/// first, delete last: a run cut short leaves an app that still imports), and clears the update
/// state so the box's first update check adopts this version.
/// </summary>
public sealed class LoadAppStep : IRunStep
{
    private static readonly IReadOnlyDictionary<string, string> NoExtras = new Dictionary<string, string>();

    public string Title => "Load app";

    public async Task RunAsync(RunContext ctx, CancellationToken ct)
    {
        var bundle = (ctx.Release ?? throw new InvalidOperationException("Load app runs after Download.")).Bundle;
        var repl = await ctx.Session.ReplAsync(ct);

        var box = await BoxCalls.ReadBoxAsync(repl, ct);
        var plan = DeployRules.Plan(bundle.Hashes, box.Files, NoExtras);
        ctx.Log.Write($"App {bundle.Version}: {plan.Copies.Count} of {bundle.Files.Count} files to copy, {plan.Deletes.Count} to delete.");
        await BoxCalls.WriteFilesAsync(repl, ctx, [.. plan.Copies.Select(p => (p, bundle.Content(p)))], "Copying files", ct);

        box = await BoxCalls.ReadBoxAsync(repl, ct);
        BoxCalls.Verify(ctx, box, bundle.Hashes);

        foreach (var path in plan.Deletes)
            await BoxCalls.ExecAsync(repl, BoxScripts.Remove(path), ct);
        await BoxCalls.ExecAsync(repl, BoxScripts.ClearState(), ct);

        var files = box.Files.Where(f => !plan.Deletes.Contains(f.Key, StringComparer.Ordinal))
            .ToDictionary(StringComparer.Ordinal);
        ctx.Box = box with { Files = files.AsReadOnly() };
    }
}
