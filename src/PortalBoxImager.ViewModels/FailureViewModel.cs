using CommunityToolkit.Mvvm.Input;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// A run that stopped: which step, what happened in one sentence, and what to do. Try again goes on
/// from that step with the same run; it cannot start twice at once.
/// </summary>
public sealed partial class FailureViewModel(
    string heading, string message, string nextAction, Func<Task> tryAgain, Action startOver, Action openLog)
{
    /// <summary>""&lt;step&gt; failed", or "&lt;step&gt; stopped" after Cancel.lt;step"&lt;step&gt; failed", or "&lt;step&gt; stopped" after Cancel.gt; Failed", or ""&lt;step&gt; failed", or "&lt;step&gt; stopped" after Cancel.lt;step"&lt;step&gt; failed", or "&lt;step&gt; stopped" after Cancel.gt; Stopped" after Cancel.</summary>
    public string Heading { get; } = heading;

    public string Message { get; } = message;

    public string NextAction { get; } = nextAction;

    [RelayCommand]
    private Task TryAgain() => tryAgain();

    [RelayCommand]
    private void StartOver() => startOver();

    [RelayCommand]
    private void OpenLog() => openLog();
}
