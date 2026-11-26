using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Bundles;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.Core.Runs;

/// <summary>
/// Writes the box's settings. <paramref name="hardware"/>: <c>/config/pins.py</c> and
/// <c>/config/settings.py</c>, the release's text with the hardware profile's overrides; without it
/// only those missing on the box. <paramref name="site"/>: the enterprise CA certificate (an earlier
/// site's is removed when this one has none), the server
/// URL, and the update and WiFi settings through the firmware's own code. Then the files written
/// are read back and checked, dev mode is set as the run ends it, and the MAC is read.
/// </summary>
public sealed partial class WriteSettingsStep(bool site, bool hardware) : IRunStep
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public string Title => "Write settings";

    public async Task RunAsync(RunContext ctx, CancellationToken ct)
    {
        var o = ctx.Options;
        var release = ctx.Release ?? throw new InvalidOperationException("Write settings runs after Download.");
        var repl = await ctx.Session.ReplAsync(ct);
        var box = await BoxCalls.ReadBoxAsync(repl, ct);

        var files = new List<(string Path, ReadOnlyMemory<byte> Data)>();
        void Add(string path, string text) => files.Add((path, Utf8.GetBytes(text)));

        foreach (var (path, text, overrides) in new[]
                 {
                     ("config/pins.py", release.PinsPy, o.Hardware?.Pins),
                     ("config/settings.py", release.SettingsPy, o.Hardware?.Settings),
                 })
        {
            if (hardware || !box.Has(path))
                Add(path, WithOverrides(ctx, path, text, overrides));
        }

        if (site)
        {
            var wifi = o.Site.Wifi;
            if (wifi.Security is WifiSecurity.Peap or WifiSecurity.Ttls)
            {
                if (string.IsNullOrEmpty(wifi.CaCertPem))
                    ctx.Log.Write("The location has no CA certificate; the box joins without checking the WiFi server.");
                else
                    Add("ca-cert.pem", wifi.CaCertPem);
            }

            Add("config/api_config.json", JsonSerializer.Serialize(new Dictionary<string, string> { ["url"] = o.Site.ServerUrl }));
        }

        await BoxCalls.WriteFilesAsync(repl, ctx, files, "Writing settings", ct);
        if (site)
        {
            // The firmware loads whatever /ca-cert.pem holds: an earlier site's certificate would
            // make the box check this network's server against it.
            if (box.Has("ca-cert.pem") && !files.Exists(f => f.Path == "ca-cert.pem"))
            {
                await BoxCalls.ExecAsync(repl, BoxScripts.Remove("ca-cert.pem"), ct);
                ctx.Log.Write("Removed the earlier location's CA certificate.");
            }

            await BoxCalls.ExecAsync(repl, BoxScripts.WriteOta(o.Site.Ota), ct);
            await BoxCalls.ExecAsync(repl, BoxScripts.WriteWifi(o.Site.Wifi), ct);
        }

        if (files.Count > 0)
        {
            box = await BoxCalls.ReadBoxAsync(repl, ct);
            BoxCalls.Verify(ctx, box, files.Select(f => KeyValuePair.Create(f.Path, GitBlob.Sha(f.Data.Span))));
        }

        await BoxCalls.ExecAsync(repl, BoxScripts.SetDevFlag(ctx.KeepDevMode), ct);
        ctx.Log.Write(ctx.KeepDevMode ? "The box stays in dev mode." : "The box leaves dev mode.");

        ctx.Mac = ParseMac(await BoxCalls.ExecAsync(repl, BoxScripts.Mac(), ct));
        ctx.Log.Write($"MAC {ctx.Mac}.");
    }

    private static string WithOverrides(
        RunContext ctx, string path, string text, IReadOnlyDictionary<string, SettingValue>? overrides)
    {
        if (overrides is null || overrides.Count == 0)
            return text;
        var applied = SettingsFile.Parse(text).Apply(overrides);
        if (applied.Skipped.Count > 0)
            ctx.Log.Write($"/{path}: not in this release or of another type, left as released: {string.Join(", ", applied.Skipped)}.");
        return applied.Text;
    }

    private static string ParseMac(string output)
    {
        var line = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("@@", StringComparison.Ordinal));
        if (line is null || !MacPattern().IsMatch(line[2..]))
            throw new ImagerException("The box did not answer as expected.", "Press Try again.");
        return line[2..];
    }

    [GeneratedRegex(@"\A[0-9a-f]{12}\z")]
    private static partial Regex MacPattern();
}
