namespace PortalBoxImager.ViewModels.Services;

/// <summary>Modal dialogs. Call on the UI thread; each returns when the person has answered.</summary>
public interface IDialogService
{
    /// <summary>A confirmation with a title; true when the person picks <paramref name="confirm"/>.</summary>
    bool Confirm(string title, string text, string confirm, string cancel);

    /// <summary>A question a run step asks; true when the person picks <paramref name="yes"/>.</summary>
    bool Ask(string question, string yes, string no);

    /// <summary>A message with an OK button.</summary>
    void Inform(string title, string text);

    /// <summary>
    /// Asks for a passphrase, shown as a <see cref="PassphraseViewModel"/>; with <paramref name="twice"/>
    /// it is typed twice and must be at least 8 characters. Null when cancelled.
    /// </summary>
    string? Passphrase(string title, string text, bool twice);

    /// <summary>The file the person picks to open, or null. <paramref name="filter"/> is a file dialog filter.</summary>
    string? OpenFile(string title, string filter);

    /// <summary>The path the person picks to save to, starting at <paramref name="fileName"/>, or null.</summary>
    string? SaveFile(string title, string filter, string fileName);

    /// <summary>Shows the editor's window until it asks to close (<see cref="EditorViewModel.CloseRequested"/>).</summary>
    void Edit(EditorViewModel editor);

    /// <summary>Shows the About dialog until the person closes it.</summary>
    void About(AboutViewModel about);
}
