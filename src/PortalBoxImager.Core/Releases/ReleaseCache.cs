using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PortalBoxImager.Core.Bundles;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Core.Releases;

/// <summary>
/// Downloaded releases under <c>%LOCALAPPDATA%\PortalBoxImager\releases\{owner}\{repo}\{tag}\</c>.
/// The <c>complete</c> file is written last and records when the release was published and the
/// SHA-256 of each file, so a half-written or later-damaged folder is treated as not cached.
/// The tag is percent-escaped for the folder name, so tags with <c>/</c> or <c>:</c> stay one folder.
/// </summary>
public sealed class ReleaseCache(AppPaths paths)
{
    private const string Complete = "complete";
    private const string Pins = "pins.py";
    private const string Settings = "settings.py";
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The cached files of one release, or null when they are missing, unfinished or damaged.</summary>
    public ReleaseFiles? TryGet(RepoRef repo, string tag)
    {
        var dir = TagDir(repo, tag);
        if (ReadMarker(dir) is not { } marker)
            return null;
        try
        {
            var firmware = ReadChecked(dir, ReleaseAssets.Firmware, marker.Hashes);
            var bundle = ReadChecked(dir, ReleaseAssets.Bundle, marker.Hashes);
            var pins = ReadChecked(dir, Pins, marker.Hashes);
            var settings = ReadChecked(dir, Settings, marker.Hashes);
            if (firmware is null || bundle is null || pins is null || settings is null)
                return null;
            return new ReleaseFiles(tag, firmware, Bundle.Read(bundle), Utf8.GetString(pins), Utf8.GetString(settings));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or BundleException)
        {
            return null;
        }
    }

    /// <summary>Tags of this repository's completely cached releases, newest published first.</summary>
    public IReadOnlyList<string> Tags(RepoRef repo)
    {
        var repoDir = RepoDir(repo);
        if (!Directory.Exists(repoDir))
            return [];
        return
        [
            .. Directory.EnumerateDirectories(repoDir)
                .Select(dir => (Tag: Uri.UnescapeDataString(Path.GetFileName(dir)), Marker: ReadMarker(dir)))
                .Where(x => x.Marker is not null)
                .OrderByDescending(x => x.Marker!.Published)
                .ThenBy(x => x.Tag, StringComparer.Ordinal)
                .Select(x => x.Tag),
        ];
    }

    /// <summary>Stores a release's files under <see cref="ReleaseFiles.Tag"/>, replacing any earlier copy.</summary>
    public void Put(RepoRef repo, ReleaseFiles files, DateTimeOffset published)
    {
        var dir = TagDir(repo, files.Tag);
        Directory.CreateDirectory(dir);
        var marker = Path.Combine(dir, Complete);
        File.Delete(marker);

        var contents = new (string Name, byte[] Bytes)[]
        {
            (ReleaseAssets.Firmware, files.Firmware),
            (ReleaseAssets.Bundle, files.Bundle.Data.ToArray()),
            (Pins, Utf8.GetBytes(files.PinsPy)),
            (Settings, Utf8.GetBytes(files.SettingsPy)),
        };
        var hashes = new JsonObject();
        foreach (var (name, bytes) in contents)
        {
            File.WriteAllBytes(Path.Combine(dir, name), bytes);
            hashes[name] = Convert.ToHexStringLower(SHA256.HashData(bytes));
        }

        var json = new JsonObject
        {
            ["published"] = published.ToString("O", CultureInfo.InvariantCulture),
            ["sha256"] = hashes,
        };
        var temp = marker + ".tmp";
        File.WriteAllText(temp, json.ToJsonString(), Utf8);
        File.Move(temp, marker, overwrite: true);
    }

    private string RepoDir(RepoRef repo) => Path.Combine(paths.Releases, repo.Owner, repo.Name);

    private string TagDir(RepoRef repo, string tag)
    {
        // EscapeDataString leaves only letters, digits and - . _ ~, so the result is one safe folder name
        // unless it is empty or all dots.
        var folder = Uri.EscapeDataString(tag);
        if (folder.Length == 0 || folder.All(c => c == '.'))
            throw new ArgumentException($"\"{tag}\" cannot be used as a release folder.", nameof(tag));
        return Path.Combine(RepoDir(repo), folder);
    }

    private static byte[]? ReadChecked(string dir, string name, IReadOnlyDictionary<string, string> hashes)
    {
        var path = Path.Combine(dir, name);
        if (!File.Exists(path) || !hashes.TryGetValue(name, out var expected))
            return null;
        var bytes = File.ReadAllBytes(path);
        return string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), expected, StringComparison.Ordinal)
            ? bytes
            : null;
    }

    private static Marker? ReadMarker(string dir)
    {
        try
        {
            var o = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, Complete)))?.AsObject();
            if (o?["published"]?.GetValue<string>() is not { } text
                || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var published)
                || o["sha256"] is not JsonObject sums)
                return null;
            var hashes = sums.ToDictionary(
                p => p.Key,
                p => p.Value?.GetValue<string>() ?? throw new FormatException("null hash"),
                StringComparer.Ordinal);
            return new Marker(published, hashes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
                                       or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private sealed record Marker(DateTimeOffset Published, IReadOnlyDictionary<string, string> Hashes);
}
