using PortalBoxImager.Core.Runs;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>A person who answers each question with the next queued answer; no answer queued fails the test.</summary>
public sealed class FakePrompt : IPersonPrompt
{
    public Queue<bool> Answers { get; } = new();

    public List<string> Questions { get; } = [];

    public Task<bool> AskAsync(string question, string yes, string no, CancellationToken ct)
    {
        Questions.Add(question);
        if (Answers.Count == 0)
            throw new InvalidOperationException("Unexpected question: " + question);
        return Task.FromResult(Answers.Dequeue());
    }
}
