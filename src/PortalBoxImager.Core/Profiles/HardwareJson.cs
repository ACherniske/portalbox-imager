using System.Text.Json;
using System.Text.Json.Nodes;
using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.Core.Profiles;

/// <summary>A hardware build as JSON; each value is a JSON integer or string.</summary>
internal static class HardwareJson
{
    public static JsonObject Write(HardwareProfile hardware, bool withId)
    {
        var o = new JsonObject { ["format"] = 1 };
        if (withId)
        {
            o["id"] = hardware.Id;
        }

        o["name"] = hardware.Name;
        o["pins"] = Values(hardware.Pins);
        o["settings"] = Values(hardware.Settings);
        return o;
    }

    public static HardwareProfile Read(JsonObject o, string id)
    {
        JsonRead.Format1(o);
        return new HardwareProfile(
            id,
            JsonRead.Str(o, "name"),
            Values(JsonRead.Object(o, "pins")),
            Values(JsonRead.Object(o, "settings")));
    }

    private static JsonObject Values(IReadOnlyDictionary<string, SettingValue> values)
    {
        var o = new JsonObject();
        foreach (var (name, value) in values)
        {
            o[name] = value switch
            {
                SettingValue.Int i => JsonValue.Create(i.Value),
                SettingValue.Str s => JsonValue.Create(s.Value),
                _ => throw new ArgumentException($"Unknown setting value for {name}.", nameof(values)),
            };
        }

        return o;
    }

    private static Dictionary<string, SettingValue> Values(JsonObject o)
    {
        var values = new Dictionary<string, SettingValue>();
        foreach (var (name, node) in o)
        {
            values[name] = node?.GetValueKind() == JsonValueKind.String
                ? new SettingValue.Str(JsonRead.Str(node))
                : new SettingValue.Int(JsonRead.Long(node));
        }

        return values;
    }
}
