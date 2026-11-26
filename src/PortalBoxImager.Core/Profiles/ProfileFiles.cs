using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PortalBoxImager.Core.Profiles;

/// <summary>One JSON file per profile, named by id, in one folder; shared by both stores.</summary>
internal static partial class ProfileFiles
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Writes <c>&lt;id&gt;.json.tmp</c>, then moves it over <c>&lt;id&gt;.json</c>.</summary>
    public static void Save(string dir, string id, string kind, JsonObject json)
    {
        var path = PathOf(dir, id);
        try
        {
            Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            File.WriteAllBytes(tmp, Encoding.UTF8.GetBytes(json.ToJsonString(Indented)));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception e) when (IsFileSystem(e))
        {
            throw new ImagerException(
                $"Cannot save the {kind} file {Path.GetFileName(path)}.",
                $"Close any program that has {path} open and check there is free disk space, then try again.",
                e);
        }
    }

    /// <summary>Removes the profile's file; a missing file or folder is not an error.</summary>
    public static void Delete(string dir, string id, string kind)
    {
        var path = PathOf(dir, id);
        try
        {
            if (Directory.Exists(dir))
            {
                File.Delete(path);
            }
        }
        catch (Exception e) when (IsFileSystem(e))
        {
            throw new ImagerException(
                $"Cannot delete the {kind} file {Path.GetFileName(path)}.",
                $"Close any program that has {path} open, then try again.",
                e);
        }
    }

    private static bool IsFileSystem(Exception e) => e is IOException or UnauthorizedAccessException;

    /// <summary>
    /// Reads every <c>*.json</c> in <paramref name="dir"/>, passing each file's id to <paramref name="read"/>;
    /// a bad file fails the whole list, naming the file. The id inside a file must equal its file name
    /// (so an Explorer or OneDrive copy, which the app could never delete, counts as damaged).
    /// </summary>
    public static List<T> ReadAll<T>(string dir, string kind, Func<JsonObject, string, T> read)
    {
        var all = new List<T>();
        if (!Directory.Exists(dir))
        {
            return all;
        }

        foreach (var path in Directory.EnumerateFiles(dir, "*.json"))
        {
            try
            {
                var o = JsonRead.Object(JsonNode.Parse(File.ReadAllBytes(path)));
                var id = Path.GetFileNameWithoutExtension(path);
                if (!IdPattern().IsMatch(id) || !string.Equals(JsonRead.Str(o, "id"), id, StringComparison.Ordinal))
                    throw new FormatException($"id inside the file does not match its name {id}");
                all.Add(read(o, id));
            }
            catch (Exception e) when (IsFileSystem(e))
            {
                throw new ImagerException(
                    $"Cannot read the saved {kind} file {Path.GetFileName(path)}.",
                    $"Close any program that has {path} open, then try again.",
                    e);
            }
            catch (Exception e) when (JsonRead.IsDamage(e) || e is CryptographicException)
            {
                throw new ImagerException(
                    $"The saved {kind} file {Path.GetFileName(path)} is damaged or was saved by another Windows account.",
                    $"Delete {path}, then create or import the {kind} again.",
                    e);
            }
        }

        return all;
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex IdPattern();

    private static string PathOf(string dir, string id) =>
        IdPattern().IsMatch(id)
            ? Path.Combine(dir, id + ".json")
            : throw new ArgumentException($"Not a profile id: '{id}'.", nameof(id));
}
