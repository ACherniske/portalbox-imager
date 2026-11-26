using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.Core;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// A site or hardware editor window. When it closes, <see cref="SavedId"/> names what was saved, or
/// <see cref="Deleted"/> says it was deleted; neither means nothing changed.
/// </summary>
public abstract partial class EditorViewModel(IDialogService dialogs) : ObservableObject
{
    /// <summary>The editor asks its window to close.</summary>
    public event EventHandler? CloseRequested;

    public abstract string Title { get; }

    /// <summary>The id saved when the editor closed with Save, or null.</summary>
    public string? SavedId { get; protected set; }

    public bool Deleted { get; private set; }

    /// <summary>What the last export did, or null.</summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    protected IDialogService Dialogs { get; } = dialogs;

    [RelayCommand]
    private void Cancel() => Close();

    protected void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Asks first; on yes runs <paramref name="delete"/> and closes, or stays open when it fails.</summary>
    protected void DeleteAfterAsking(string name, string what, Action delete)
    {
        if (!Dialogs.Confirm(
                $"Delete {name}?",
                $"This removes the {what} from this PC. Boxes already set up keep their settings.",
                "Delete",
                "Cancel"))
            return;
        if (!Stored("Delete Failed", delete))
            return;
        Deleted = true;
        Close();
    }

    /// <summary>Runs a store change; a file that cannot be written is shown under <paramref name="title"/>, and false returned.</summary>
    protected bool Stored(string title, Action change)
    {
        try
        {
            change();
            return true;
        }
        catch (ImagerException e)
        {
            Dialogs.Inform(title, $"{e.Message} {e.NextAction}");
            return false;
        }
    }

    /// <summary>Asks where to save, then writes <paramref name="content"/> there; a failure is shown, not thrown.</summary>
    protected void ExportTo(string title, string filter, string name, string extension, Func<byte[]> content)
    {
        var path = Dialogs.SaveFile(title, filter, FileNameFor(name, extension));
        if (path is null)
            return;
        try
        {
            File.WriteAllBytes(path, content());
            Notice = $"Exported to {path}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Dialogs.Inform("Export Failed", $"The file could not be written: {e.Message}");
        }
    }

    /// <summary><paramref name="name"/> with characters a file name cannot hold made <c>_</c>, plus the extension.</summary>
    private static string FileNameFor(string name, string extension)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return (safe.Length > 0 ? safe : "export") + extension;
    }
}
