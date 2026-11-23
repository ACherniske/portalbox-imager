using System.Text.Json;

namespace PortalBoxImager.Core.Bundles;

/// <summary>One file in a bundle: device path, byte size and git blob SHA.</summary>
public sealed record BundleFile(string Path, int Size, string Sha);

/// <summary>A bundle that is damaged, or written in a format this build does not know.</summary>
public sealed class BundleException(string detail, Exception? inner = null)
    : ImagerException(
        "The downloaded app bundle is damaged or from a newer tool.",
        "Try again; if it keeps failing, update Portal Box Imager.",
        inner)
{
    /// <summary>What exactly was wrong, for the log.</summary>
    public string Detail { get; } = detail;
}

/// <summary>
/// A release's <c>portalbox.bundle</c>: one JSON header line, then each file's bytes back to back
/// in header order. Read the way the firmware's <c>read_bundle</c> reads it; anything that does
/// not match exactly is refused.
/// </summary>
public sealed class Bundle
{
    /// <summary>The only bundle format this build understands.</summary>
    public const int SupportedFormat = 1;

    readonly Dictionary<string, ReadOnlyMemory<byte>> _content;

    Bundle(int format, string mpy, string version, List<BundleFile> files,
        Dictionary<string, ReadOnlyMemory<byte>> content)
    {
        Format = format;
        Mpy = mpy;
        Version = version;
        Files = files.AsReadOnly();
        Hashes = files.ToDictionary(f => f.Path, f => f.Sha);
        _content = content;
    }

    public int Format { get; }

    /// <summary>The .mpy version the app was compiled for, e.g. "6.3".</summary>
    public string Mpy { get; }

    public string Version { get; }

    /// <summary>Files in header order.</summary>
    public IReadOnlyList<BundleFile> Files { get; }

    /// <summary>Device path → git blob SHA.</summary>
    public IReadOnlyDictionary<string, string> Hashes { get; }

    /// <summary>The bytes of one file. Throws <see cref="KeyNotFoundException"/> for a path not in the bundle.</summary>
    public ReadOnlyMemory<byte> Content(string path) => _content[path];

    public static Bundle Read(ReadOnlyMemory<byte> data)
    {
        var newline = data.Span.IndexOf((byte)'\n');
        if (newline < 0)
            throw new BundleException("no header line");
        var body = data[(newline + 1)..];

        int format;
        string mpy, version;
        var files = new List<BundleFile>();
        try
        {
            using var doc = JsonDocument.Parse(data[..newline]);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new BundleException("header is not an object");
            format = Int(root, "format");
            if (format != SupportedFormat)
                throw new BundleException($"bundle format {format}, this build reads {SupportedFormat}");
            mpy = Str(root, "mpy");
            version = Str(root, "version");
            if (!root.TryGetProperty("files", out var list) || list.ValueKind != JsonValueKind.Array)
                throw new BundleException("header has no files list");
            foreach (var entry in list.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Array || entry.GetArrayLength() != 3
                    || entry[0].ValueKind != JsonValueKind.String
                    || !entry[1].TryGetInt32(out var size) || size < 0
                    || entry[2].ValueKind != JsonValueKind.String)
                    throw new BundleException("bad files entry " + entry.GetRawText());
                files.Add(new BundleFile(entry[0].GetString()!, size, entry[2].GetString()!));
            }
        }
        catch (JsonException e)
        {
            throw new BundleException("header is not valid JSON", e);
        }
        catch (InvalidOperationException e)
        {
            throw new BundleException("header has a value of the wrong type", e);
        }

        var content = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        var at = 0;
        foreach (var f in files)
        {
            if (body.Length - at < f.Size)
                throw new BundleException("bad bundle entry " + f.Path);
            var chunk = body.Slice(at, f.Size);
            if (!string.Equals(GitBlob.Sha(chunk.Span), f.Sha, StringComparison.Ordinal))
                throw new BundleException("bad bundle entry " + f.Path);
            if (!content.TryAdd(f.Path, chunk))
                throw new BundleException("duplicate path " + f.Path);
            at += f.Size;
        }
        if (at != body.Length)
            throw new BundleException($"bundle has {body.Length - at} extra bytes");

        return new Bundle(format, mpy, version, files, content);
    }

    static int Int(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.TryGetInt32(out var i)
            ? i
            : throw new BundleException($"header has no integer \"{name}\"");

    static string Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()!
            : throw new BundleException($"header has no string \"{name}\"");
}
