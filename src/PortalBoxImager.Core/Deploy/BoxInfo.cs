using System.Text.Json;

namespace PortalBoxImager.Core.Deploy;

/// <summary>
/// What a box reported about itself: every file with its git blob SHA, MicroPython's
/// <c>sys.implementation._mpy</c>, and the installed app version (null when none).
/// </summary>
public sealed record BoxInfo(IReadOnlyDictionary<string, string> Files, int MpyRaw, string? Version)
{
    /// <summary>The marker that starts the listing line in the REPL output.</summary>
    public const string Marker = "@@";

    /// <summary>The .mpy version the box can load, e.g. "6.3": low byte is the version,
    /// bits 8-9 the sub-version; the bits above are the architecture.</summary>
    public string MpyVersion => $"{MpyRaw & 0xFF}.{(MpyRaw >> 8) & 3}";

    public bool HasRecovery => Has("recovery.py");

    public bool DevMode => Has("config/dev_mode");

    public bool Has(string path) => Files.ContainsKey(path);

    /// <summary>
    /// Reads the first line that starts with <see cref="Marker"/>, followed by
    /// <c>{"files":{path:sha,...},"mpy":int,"version":string|null}</c>. Anything else is refused.
    /// </summary>
    public static BoxInfo Parse(string replOutput)
    {
        var line = replOutput.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .FirstOrDefault(l => l.StartsWith(Marker, StringComparison.Ordinal))
            ?? throw Unexpected();

        try
        {
            using var doc = JsonDocument.Parse(line[Marker.Length..]);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("files", out var filesJson) || filesJson.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("mpy", out var mpyJson)
                || mpyJson.ValueKind != JsonValueKind.Number || !mpyJson.TryGetInt32(out var mpy)
                || !root.TryGetProperty("version", out var versionJson)
                || versionJson.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                throw Unexpected();

            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var f in filesJson.EnumerateObject())
            {
                if (f.Value.ValueKind != JsonValueKind.String)
                    throw Unexpected();
                files[f.Name] = f.Value.GetString()!;
            }
            return new BoxInfo(files.AsReadOnly(), mpy, versionJson.GetString());
        }
        catch (JsonException e)
        {
            throw Unexpected(e);
        }
    }

    static ImagerException Unexpected(Exception? inner = null) =>
        new("The box did not answer as expected.", "Press Try again.", inner);
}
