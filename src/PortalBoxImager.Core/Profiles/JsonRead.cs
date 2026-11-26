using System.Text.Json;
using System.Text.Json.Nodes;

namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// Strict field readers for profile JSON. Anything missing or of the wrong JSON type throws
/// <see cref="FormatException"/>; callers turn that into the failure staff see.
/// </summary>
internal static class JsonRead
{
    public static JsonObject Object(JsonNode? node) =>
        node as JsonObject ?? throw new FormatException("expected a JSON object");

    public static JsonObject Object(JsonObject o, string key) => Object(o[key]);

    public static string Str(JsonObject o, string key) => Str(o[key]);

    public static string Str(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.String
            ? v.GetValue<string>()
            : throw new FormatException("expected a JSON string");

    /// <summary>A string, or null when the key is missing or holds <c>null</c>.</summary>
    public static string? OptStr(JsonObject o, string key) => o[key] is null ? null : Str(o[key]);

    public static bool Bool(JsonObject o, string key) => o[key]?.GetValueKind() switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new FormatException($"{key}: expected true or false"),
    };

    public static long Long(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out long n)
            ? n
            : throw new FormatException("expected a whole number");

    public static long Long(JsonObject o, string key) => Long(o[key]);

    public static IReadOnlyList<string> StrList(JsonObject o, string key) =>
        o[key] is JsonArray a ? a.Select(Str).ToArray() : throw new FormatException($"{key}: expected a list");

    public static void Format1(JsonObject o)
    {
        if (Long(o, "format") != 1)
        {
            throw new FormatException("unknown format");
        }
    }

    /// <summary>True for the exceptions that mean "this file's content is bad".</summary>
    public static bool IsDamage(Exception e) =>
        e is JsonException or FormatException or InvalidOperationException or ArgumentException or KeyNotFoundException;
}
