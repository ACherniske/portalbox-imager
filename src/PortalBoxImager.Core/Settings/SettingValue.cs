namespace PortalBoxImager.Core.Settings;

/// <summary>A value an editor can write into pins.py or settings.py.</summary>
public abstract record SettingValue
{
    private SettingValue()
    {
    }

    /// <summary>An integer, written as a plain literal or inside <c>const(...)</c>.</summary>
    public sealed record Int(long Value) : SettingValue;

    /// <summary>A string, written as a double-quoted Python literal.</summary>
    public sealed record Str(string Value) : SettingValue;
}
