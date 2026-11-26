namespace PortalBoxImager.ViewModels.Services;

/// <summary>Modal dialogs. Call on the UI thread; each returns when the person has answered.</summary>
public interface IDialogService
{
    /// <summary>A confirmation with a title; true when the person picks <paramref name="confirm"/>.</summary>
    bool Confirm(string title, string text, string confirm, string cancel);

    /// <summary>A question a run step asks; true when the person picks <paramref name="yes"/>.</summary>
    bool Ask(string question, string yes, string no);
}
