namespace PortalBoxImager.Core.Settings;

/// <summary>How the hardware editor shows a setting; see <see cref="SettingDisplay.For"/>.</summary>
public enum DisplayKind
{
    /// <summary>An <c>ENABLE_</c> setting of 0 or 1: a checkbox.</summary>
    Toggle,

    /// <summary>A string whose comment lists the quoted values it takes: a dropdown.</summary>
    Choice,

    /// <summary>An int named <c>..._MS</c> or <c>..._S</c>: a number with a time unit.</summary>
    Duration,

    /// <summary>
    /// A GPIO in <c>pins.py</c>: an int not named <c>..._ID</c>, <c>..._BAUDRATE</c> or <c>..._FREQ</c>,
    /// or <c>None</c> (an optional pin, "Not used" until given a number).
    /// </summary>
    Pin,

    /// <summary>Any other int.</summary>
    Number,

    /// <summary>Any other string.</summary>
    Text,

    /// <summary><c>None</c> or a value the tool does not understand: shown, not editable.</summary>
    Fixed,
}
