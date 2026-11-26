using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>Answers every confirmation with <see cref="ConfirmAnswer"/> and records what was shown.</summary>
public sealed class FakeDialogService : IDialogService
{
    public bool ConfirmAnswer { get; set; } = true;

    public List<(string Title, string Text, string Confirm, string Cancel)> Confirms { get; } = [];

    public Queue<bool> AskAnswers { get; } = new();

    public List<(string Question, string Yes, string No)> Asks { get; } = [];

    public bool Confirm(string title, string text, string confirm, string cancel)
    {
        Confirms.Add((title, text, confirm, cancel));
        return ConfirmAnswer;
    }

    public bool Ask(string question, string yes, string no)
    {
        Asks.Add((question, yes, no));
        if (AskAnswers.Count == 0)
            throw new InvalidOperationException("Unexpected question: " + question);
        return AskAnswers.Dequeue();
    }
}
