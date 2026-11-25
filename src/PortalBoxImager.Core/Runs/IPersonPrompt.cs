namespace PortalBoxImager.Core.Runs;

/// <summary>
/// A question a step asks staff in the middle of a run; the UI shows it as a dialog. Steps run on
/// the thread pool, so an implementation must move to the UI thread itself.
/// </summary>
public interface IPersonPrompt
{
    /// <summary>True when staff pick <paramref name="yes"/>.</summary>
    Task<bool> AskAsync(string question, string yes, string no, CancellationToken ct);
}
