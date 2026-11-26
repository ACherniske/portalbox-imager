using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// One <c>NAME = value</c> line of the hardware editor's grids, shown as <see cref="SettingDisplay"/>
/// says: a checkbox (<see cref="IsOn"/>), a dropdown (<see cref="Choice"/>), a time
/// (<see cref="Amount"/> and <see cref="Unit"/>), or text (<see cref="Value"/>, also a pin's number). Values
/// the tool does not understand are shown but cannot be edited. The editor sets a pin's <see cref="Note"/>.
/// </summary>
public sealed partial class SettingRow : ObservableObject
{
    // Time units, smallest first, in milliseconds.
    private static readonly (string Name, long Ms)[] TimeUnits = [("ms", 1), ("s", 1000), ("min", 60_000), ("h", 3_600_000)];

    private readonly Setting setting;
    private readonly SettingDisplay display;

    /// <param name="saved">The build's value for this setting (of the setting's kind), or null for the default.</param>
    /// <param name="inPinsFile">True for a setting from <c>pins.py</c>, where numbers are GPIOs.</param>
    public SettingRow(Setting setting, SettingValue? saved, bool inPinsFile = false)
    {
        this.setting = setting;
        display = SettingDisplay.For(setting, inPinsFile);
        Units = TimeUnits.Where(u => u.Ms >= display.UnitMs && display.Kind == DisplayKind.Duration).Select(u => u.Name).ToList();
        var options = display.Options.ToList();
        if (saved is SettingValue.Str { Value: var s } && display.Kind == DisplayKind.Choice && !options.Contains(s))
            options.Add(s);
        Options = options;

        Default = display.Kind switch
        {
            DisplayKind.Toggle => IntOf(setting.Default) == 1 ? "On" : "Off",
            DisplayKind.Duration => TimeText(IntOf(setting.Default)),
            DisplayKind.Pin when setting.Default is null => "Not used",
            DisplayKind.Fixed => setting.Kind == SettingKind.None ? "None" : "(set in the file)",
            _ => Text(setting.Default!),
        };
        Show(saved ?? setting.Default);
    }

    public string Name => setting.Name;

    public string Label => display.Label;

    public DisplayKind Kind => display.Kind;

    /// <summary>The comment after the value in the file, or null.</summary>
    public string? Comment => setting.Comment;

    /// <summary>The setting's name in the file, and its comment.</summary>
    public string ToolTip => Comment is null ? Name : $"{Name}: {Comment}";

    public bool IsEditable => display.Kind != DisplayKind.Fixed;

    /// <summary>The release's value, as the row shows it ("On", "30 s", "dotstar").</summary>
    public string Default { get; }

    /// <summary>Text, numbers and pins (empty for a pin that is not used), and the shown value of a fixed row.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError), nameof(Override), nameof(IsChanged), nameof(Pin))]
    public partial string Value { get; set; } = "";

    /// <summary>A pin row's GPIO on the board's header, or null (not a pin, not used, not valid, or a release value off the header).</summary>
    public long? Pin =>
        display.Kind == DisplayKind.Pin && Parse().Value is SettingValue.Int i && BoardPins.IsOnHeader(i.Value) ? i.Value : null;

    /// <summary>What else uses this pin, set by the editor; null when nothing does.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    public partial string? Note { get; set; }

    public bool HasNote => Note is not null;

    /// <summary>A toggle's checkbox.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError), nameof(Override), nameof(IsChanged))]
    public partial bool IsOn { get; set; }

    /// <summary>A choice's dropdown, and what it offers (a saved value the release does not list is added).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError), nameof(Override), nameof(IsChanged))]
    public partial string? Choice { get; set; }

    public IReadOnlyList<string> Options { get; }

    /// <summary>A time's number, in <see cref="Unit"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError), nameof(Override), nameof(IsChanged))]
    public partial string Amount { get; set; } = "";

    /// <summary>A time's unit, one of <see cref="Units"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError), nameof(Override), nameof(IsChanged))]
    public partial string Unit { get; set; } = "";

    /// <summary>The units a time can be entered in, from the file's own unit up.</summary>
    public IReadOnlyList<string> Units { get; }

    public string? Error => Parse().Error;

    public bool HasError => Error is not null;

    /// <summary>The value to save: null when it is the release's own value or not a valid one.</summary>
    public SettingValue? Override => Parse().Value is { } value && value != setting.Default ? value : null;

    /// <summary>True when the row holds a valid value other than the release's (shown in bold).</summary>
    public bool IsChanged => Override is not null;

    public void Reset() => Show(setting.Default);

    private void Show(SettingValue? value)
    {
        switch (display.Kind)
        {
            case DisplayKind.Toggle:
                IsOn = IntOf(value) != 0;
                break;
            case DisplayKind.Choice:
                Choice = ((SettingValue.Str)value!).Value;
                break;
            case DisplayKind.Duration:
                var (amount, unit) = LargestUnit(IntOf(value));
                Unit = unit;
                Amount = amount.ToString(CultureInfo.InvariantCulture);
                break;
            case DisplayKind.Fixed:
                Value = Default;
                break;
            case DisplayKind.Pin:
                Value = value is null ? "" : Text(value);
                break;
            default:
                Value = Text(value!);
                break;
        }
    }

    /// <summary>
    /// The row's value, or why it is not a valid one. A pin or time showing the release's own value
    /// is that value, even when it would fail the check (a fork's <c>const(-1)</c> or a baud rate
    /// named like a pin): the release chose it, so it never blocks Save.
    /// </summary>
    private (SettingValue? Value, string? Error) Parse()
    {
        if (ShowsDefault())
            return (setting.Default, null);
        switch (display.Kind)
        {
            case DisplayKind.Toggle:
                return (new SettingValue.Int(IsOn ? 1 : 0), null);
            case DisplayKind.Choice:
                return (Choice is null ? null : new SettingValue.Str(Choice), null);
            case DisplayKind.Text:
                return (new SettingValue.Str(Value), null);
            case DisplayKind.Number:
                return ParseInt(Value) is { } n ? (new SettingValue.Int(n), null) : (null, "Enter a whole number.");
            case DisplayKind.Pin:
                var pin = Value.Trim();
                if (pin.Length == 0 && setting.Kind == SettingKind.None)
                    return (null, null);
                if (!long.TryParse(pin, NumberStyles.None, CultureInfo.InvariantCulture, out var gpio))
                    return (null, "Enter a pin number.");
                return BoardPins.IsOnHeader(gpio)
                    ? (new SettingValue.Int(gpio), null)
                    : (null, $"Not a DevKitC-1 pin; use {BoardPins.Range}.");
            case DisplayKind.Duration:
                var unitMs = TimeUnits.FirstOrDefault(u => u.Name == Unit).Ms;
                if (unitMs == 0
                    || !decimal.TryParse(Amount.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
                    || amount > long.MaxValue / unitMs)
                    return (null, "Enter a number.");
                var inFileUnit = amount * unitMs / display.UnitMs;
                if (inFileUnit != decimal.Truncate(inFileUnit))
                    return (null, $"Too fine: 1 {TimeUnits.First(u => u.Ms == display.UnitMs).Name} is the smallest step.");
                return (new SettingValue.Int((long)inFileUnit), null);
            default:
                return (null, null);
        }
    }

    private bool ShowsDefault()
    {
        switch (display.Kind)
        {
            case DisplayKind.Pin:
                return Value.Trim() == (setting.Default is null ? "" : Text(setting.Default));
            case DisplayKind.Duration:
                var (amount, unit) = LargestUnit(IntOf(setting.Default));
                return Unit == unit && Amount.Trim() == amount.ToString(CultureInfo.InvariantCulture);
            default:
                return false;
        }
    }

    /// <summary>The largest unit (no smaller than the file's) that shows <paramref name="inFileUnit"/> as a whole number.</summary>
    private (long Amount, string Unit) LargestUnit(long inFileUnit)
    {
        var ms = inFileUnit * display.UnitMs;
        foreach (var (name, unitMs) in TimeUnits.Reverse())
        {
            if (unitMs >= display.UnitMs && ms != 0 && ms % unitMs == 0)
                return (ms / unitMs, name);
        }

        return (inFileUnit, TimeUnits.First(u => u.Ms == display.UnitMs).Name);
    }

    private string TimeText(long inFileUnit)
    {
        var (amount, unit) = LargestUnit(inFileUnit);
        return $"{amount.ToString(CultureInfo.InvariantCulture)} {unit}";
    }

    private static long? ParseInt(string text)
    {
        text = text.Trim();
        var negative = text.StartsWith('-');
        var digits = negative ? text[1..] : text;
        long number;
        var ok = digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? long.TryParse(digits[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number)
            : long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        return ok ? (negative ? -number : number) : null;
    }

    private static long IntOf(SettingValue? value) => value is SettingValue.Int i ? i.Value : 0;

    private static string Text(SettingValue value) => value switch
    {
        SettingValue.Int i => i.Value.ToString(CultureInfo.InvariantCulture),
        SettingValue.Str s => s.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };
}
