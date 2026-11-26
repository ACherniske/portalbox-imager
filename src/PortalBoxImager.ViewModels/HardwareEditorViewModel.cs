using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Settings;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// The hardware editor: every setting in a release's <c>pins.py</c> and <c>settings.py</c>, with the
/// build's values over the release's. A saved build holds only the values that differ. A saved value
/// the release has no place for is listed under <see cref="Warnings"/> and kept, unless "Reset all".
/// </summary>
public sealed partial class HardwareEditorViewModel : EditorViewModel
{
    public const string FileFilter = "Portal Box hardware (*.pbhw)|*.pbhw";

    private readonly HardwareProfile? original;
    private readonly string id;
    private readonly HardwareStore store;
    private readonly Dictionary<string, SettingValue> skippedPins = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SettingValue> skippedSettings = new(StringComparer.Ordinal);

    /// <param name="build">The build to edit, or null for a new one from the release's defaults.</param>
    /// <param name="tag">The release whose files these are.</param>
    public HardwareEditorViewModel(
        HardwareProfile? build, string tag, string pinsPy, string settingsPy, HardwareStore store, IDialogService dialogs)
        : base(dialogs)
    {
        original = build;
        id = build?.Id ?? Guid.NewGuid().ToString("N");
        this.store = store;
        Release = $"Defaults from {tag}";

        var warnings = new List<string>();
        Pins = Rows(pinsPy, build?.Pins, "Pins", tag, skippedPins, warnings, inPinsFile: true);
        Settings = Rows(settingsPy, build?.Settings, "Settings", tag, skippedSettings, warnings, inPinsFile: false);
        Warnings = warnings;
        Name = build?.Name ?? "";
        foreach (var row in Pins.Concat(Settings))
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SettingRow.Error))
                    Recheck();
                else if (e.PropertyName == nameof(SettingRow.Pin))
                    NotePins();
            };
        Recheck();
        NotePins();
    }

    public override string Title => original is null ? "New Hardware Build" : $"Edit {original.Name}";

    public string Release { get; }

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    public IReadOnlyList<SettingRow> Pins { get; }

    public IReadOnlyList<SettingRow> Settings { get; }

    /// <summary>Saved values this release has no place for.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Warnings { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrors))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(ExportCommand))]
    public partial IReadOnlyList<string> Errors { get; private set; } = [];

    public bool HasErrors => Errors.Count > 0;

    partial void OnNameChanged(string value) => Recheck();

    private void Recheck()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Name))
            errors.Add("Give the build a name.");
        foreach (var row in Pins.Concat(Settings))
        {
            if (row.Error is { } error)
                errors.Add($"{row.Label}: {error}");
        }

        Errors = errors;
    }

    [RelayCommand]
    private void ResetAll()
    {
        foreach (var row in Pins.Concat(Settings))
            row.Reset();
        skippedPins.Clear();
        skippedSettings.Clear();
        Warnings = [];
    }

    private bool CanSave => !HasErrors;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (!Stored("Save Failed", () => store.Save(ToProfile())))
            return;
        SavedId = id;
        Close();
    }

    private bool CanDelete => original is not null;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete() => DeleteAfterAsking(original!.Name, "hardware build", () => store.Delete(id));

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Export()
    {
        var build = ToProfile();
        ExportTo("Export Hardware Build", FileFilter, build.Name, ".pbhw", () => HardwareExport.Write(build));
    }

    private HardwareProfile ToProfile() =>
        new(id, Name.Trim(), Overrides(Pins, skippedPins), Overrides(Settings, skippedSettings));

    private static Dictionary<string, SettingValue> Overrides(IEnumerable<SettingRow> rows, Dictionary<string, SettingValue> skipped)
    {
        var values = new Dictionary<string, SettingValue>(skipped, StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row.Override is { } value)
                values[row.Name] = value;
        }

        return values;
    }

    /// <summary>A row per setting in the file; saved values that fit no row go to <paramref name="skipped"/> with a warning.</summary>
    private static List<SettingRow> Rows(
        string text, IReadOnlyDictionary<string, SettingValue>? saved, string tab, string tag,
        Dictionary<string, SettingValue> skipped, List<string> warnings, bool inPinsFile)
    {
        var settings = SettingsFile.Parse(text).Settings;
        var byName = settings.ToDictionary(s => s.Name, StringComparer.Ordinal);
        foreach (var (name, value) in (saved ?? new Dictionary<string, SettingValue>()).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!byName.TryGetValue(name, out var setting))
                warnings.Add($"{tab}: {tag} has no {SettingDisplay.LabelFor(name)}; its saved value is skipped.");
            else if (!Fits(setting, value))
                warnings.Add($"{tab}: {SettingDisplay.For(setting, inPinsFile).Label} takes a different kind of value now; its saved value is skipped.");
            else
                continue;
            skipped[name] = value;
        }

        return settings
            .Select(s => new SettingRow(s, saved is not null && saved.TryGetValue(s.Name, out var v) && Fits(s, v) ? v : null, inPinsFile))
            .ToList();
    }

    private static bool Fits(Setting setting, SettingValue value) =>
        (setting.Kind, value) is (SettingKind.Int or SettingKind.None, SettingValue.Int) or (SettingKind.Str, SettingValue.Str);

    /// <summary>
    /// Notes on each pin row what else uses its GPIO: other rows ("Also used by SPI SCK.") and the
    /// board's connectors. A shared pin is allowed: the board itself wires some (its RGB LED is on 38).
    /// </summary>
    private void NotePins()
    {
        var pins = Pins.Where(r => r.Pin is not null).ToList();
        foreach (var row in Pins)
        {
            if (row.Pin is not { } gpio)
            {
                row.Note = null;
                continue;
            }

            var notes = new List<string>();
            var others = pins.Where(o => o != row && o.Pin == gpio).Select(o => o.Label).ToList();
            if (others.Count > 0)
                notes.Add($"Also used by {JoinWithAnd(others)}.");
            if (BoardPins.NoteFor(gpio) is { } board)
                notes.Add(board);
            row.Note = notes.Count == 0 ? null : string.Join(' ', notes);
        }
    }

    private static string JoinWithAnd(List<string> items) =>
        items.Count == 1 ? items[0] : $"{string.Join(", ", items[..^1])} and {items[^1]}";
}
