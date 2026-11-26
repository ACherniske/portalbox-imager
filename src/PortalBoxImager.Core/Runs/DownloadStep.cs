namespace PortalBoxImager.Core.Runs;

/// <summary>Gets the release's four files, from the cache or GitHub (with the site's update token, if any).</summary>
public sealed class DownloadStep : IRunStep
{
    private const string Status = "Downloading the release";

    public string Title => "Download";

    public async Task RunAsync(RunContext ctx, CancellationToken ct)
    {
        var o = ctx.Options;
        var token = string.IsNullOrEmpty(o.Site.Ota.Token) ? null : o.Site.Ota.Token;
        if (token is not null)
            ctx.Log.AddSecret(token);
        ctx.Log.Write($"Getting {o.Tag} of {o.Repo}.");
        ctx.Progress.Report(new StepProgress(Status, 0));

        var release = await ctx.Services.Catalog.GetAsync(
            o.Repo, o.Tag, token, new MappedProgress<double>(p => ctx.Progress.Report(new StepProgress(Status, p * 100))), ct);

        ctx.Log.Write($"Release {release.Tag}: firmware {release.Firmware.Length} bytes, app {release.Bundle.Files.Count} files (mpy {release.Bundle.Mpy}).");
        ctx.Release = release;
    }
}
