using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PortalBoxImager.ViewModels;
using PortalBoxImager.ViewModels.Services;
using PortalBoxImager.Views;

namespace PortalBoxImager.Services;

/// <summary>
/// The app's dialogs, each owned by the window in front (the main window, or an editor over it).
/// Closing a dialog any other way than its confirm button is no or Cancel.
/// </summary>
public sealed class DialogService : IDialogService
{
    public bool Confirm(string title, string text, string confirm, string cancel) => Show(title, text, confirm, cancel);

    public bool Ask(string question, string yes, string no) => Show("Portal Box Imager", question, yes, no);

    public void Inform(string title, string text)
    {
        if (Owner() is { } owner)
            MessageBox.Show(owner, text, title, MessageBoxButton.OK, MessageBoxImage.Information);
        else
            MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public string? Passphrase(string title, string text, bool twice)
    {
        var model = new PassphraseViewModel(title, text, twice);
        var dialog = new PassphraseDialog { Owner = Owner() };
        dialog.DataContext = new PassphraseContent(model, new RelayCommand(() => dialog.DialogResult = true));
        return dialog.ShowDialog() == true ? model.Passphrase : null;
    }

    public string? OpenFile(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        return dialog.ShowDialog(Owner()) == true ? dialog.FileName : null;
    }

    public string? SaveFile(string title, string filter, string fileName)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = filter, FileName = fileName, AddExtension = true, OverwritePrompt = true };
        return dialog.ShowDialog(Owner()) == true ? dialog.FileName : null;
    }

    public void Edit(EditorViewModel editor)
    {
        Window window = editor switch
        {
            SiteEditorViewModel => new SiteEditor(),
            HardwareEditorViewModel => new HardwareEditor(),
            _ => throw new ArgumentException($"No window for {editor.GetType().Name}.", nameof(editor)),
        };
        window.Owner = Owner();
        window.DataContext = editor;
        void Close(object? sender, EventArgs e) => window.Close();
        editor.CloseRequested += Close;
        try
        {
            window.ShowDialog();
        }
        finally
        {
            editor.CloseRequested -= Close;
        }
    }

    public void About(AboutViewModel about) => new AboutDialog { Owner = Owner(), DataContext = about }.ShowDialog();

    private static bool Show(string title, string text, string confirm, string cancel)
    {
        var dialog = new ConfirmDialog { Owner = Owner() };
        dialog.DataContext = new DialogContent(title, text, confirm, cancel, new RelayCommand(() => dialog.DialogResult = true));
        return dialog.ShowDialog() == true;
    }

    /// <summary>The visible window in front: an open editor, else the main window; null before the main window shows.</summary>
    private static Window? Owner()
    {
        var app = Application.Current;
        if (app is null)
            return null;
        var active = app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsVisible);
        return active ?? (app.MainWindow is { IsVisible: true } main ? main : null);
    }
}
