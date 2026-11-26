using System.Windows;
using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.ViewModels.Services;
using PortalBoxImager.Views;

namespace PortalBoxImager.Services;

/// <summary>Shows <see cref="ConfirmDialog"/> over the main window. Closing it any other way than the confirm button is no.</summary>
public sealed class DialogService : IDialogService
{
    public bool Confirm(string title, string text, string confirm, string cancel) => Show(title, text, confirm, cancel);

    public bool Ask(string question, string yes, string no) => Show("Portal Box Imager", question, yes, no);

    private static bool Show(string title, string text, string confirm, string cancel)
    {
        var dialog = new ConfirmDialog();
        var owner = Application.Current?.MainWindow;
        if (owner is { IsVisible: true })
            dialog.Owner = owner;
        dialog.DataContext = new DialogContent(title, text, confirm, cancel, new RelayCommand(() => dialog.DialogResult = true));
        return dialog.ShowDialog() == true;
    }
}
