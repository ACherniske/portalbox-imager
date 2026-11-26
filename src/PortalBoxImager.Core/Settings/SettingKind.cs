namespace PortalBoxImager.Core.Settings;

/// <summary>What kind of value a setting holds, and so what an override may write.</summary>
public enum SettingKind
{
    /// <summary>An integer literal or <c>const(&lt;int expr&gt;)</c>; takes <see cref="SettingValue.Int"/>.</summary>
    Int,

    /// <summary>A quoted string; takes <see cref="SettingValue.Str"/>.</summary>
    Str,

    /// <summary><c>None</c>; takes an int override (an optional pin), written plain.</summary>
    None,

    /// <summary>Any other expression; shown but never rewritten.</summary>
    ReadOnly,
}
