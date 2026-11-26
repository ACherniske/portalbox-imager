using PortalBoxImager.ViewModels;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>
/// Answers each dialog from a queue (or <see cref="ConfirmAnswer"/> for confirmations) and records
/// what was shown. An editor runs <see cref="OnEdit"/>, which plays the person at the editor window.
/// </summary>
public sealed class FakeDialogService : IDialogService
{
    public bool ConfirmAnswer { get; set; } = true;

    /// <summary>Answers for the next confirmations, before <see cref="ConfirmAnswer"/> applies.</summary>
    public Queue<bool> ConfirmAnswers { get; } = new();

    public List<(string Title, string Text, string Confirm, string Cancel)> Confirms { get; } = [];

    public Queue<bool> AskAnswers { get; } = new();

    public List<(string Question, string Yes, string No)> Asks { get; } = [];

    public List<(string Title, string Text)> Informs { get; } = [];

    /// <summary>Passphrases to give; null is Cancel.</summary>
    public Queue<string?> PassphraseAnswers { get; } = new();

    public List<(string Title, string Text, bool Twice)> Passphrases { get; } = [];

    /// <summary>Paths to pick in the open dialog; null is Cancel.</summary>
    public Queue<string?> OpenFileAnswers { get; } = new();

    public List<(string Title, string Filter)> OpenFiles { get; } = [];

    /// <summary>Paths to pick in the save dialog; null is Cancel.</summary>
    public Queue<string?> SaveFileAnswers { get; } = new();

    public List<(string Title, string Filter, string FileName)> SaveFiles { get; } = [];

    public List<EditorViewModel> Edits { get; } = [];

    public List<AboutViewModel> Abouts { get; } = [];

    /// <summary>What the person does in an editor window before it closes.</summary>
    public Action<EditorViewModel>? OnEdit { get; set; }

    public bool Confirm(string title, string text, string confirm, string cancel)
    {
        Confirms.Add((title, text, confirm, cancel));
        return ConfirmAnswers.Count > 0 ? ConfirmAnswers.Dequeue() : ConfirmAnswer;
    }

    public bool Ask(string question, string yes, string no)
    {
        Asks.Add((question, yes, no));
        if (AskAnswers.Count == 0)
            throw new InvalidOperationException("Unexpected question: " + question);
        return AskAnswers.Dequeue();
    }

    public void Inform(string title, string text) => Informs.Add((title, text));

    public string? Passphrase(string title, string text, bool twice)
    {
        Passphrases.Add((title, text, twice));
        return Next(PassphraseAnswers, "passphrase: " + title);
    }

    public string? OpenFile(string title, string filter)
    {
        OpenFiles.Add((title, filter));
        return Next(OpenFileAnswers, "open file: " + title);
    }

    public string? SaveFile(string title, string filter, string fileName)
    {
        SaveFiles.Add((title, filter, fileName));
        return Next(SaveFileAnswers, "save file: " + title);
    }

    public void Edit(EditorViewModel editor)
    {
        Edits.Add(editor);
        OnEdit?.Invoke(editor);
    }

    public void About(AboutViewModel about) => Abouts.Add(about);

    private static string? Next(Queue<string?> answers, string what) =>
        answers.Count > 0 ? answers.Dequeue() : throw new InvalidOperationException("Unexpected dialog: " + what);
}
