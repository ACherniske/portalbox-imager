using System.Windows.Threading;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.Services;

/// <summary>A run step's question as a dialog: steps run on the thread pool, so it moves to the UI thread first.</summary>
public sealed class PersonPrompt(IDialogService dialogs, Dispatcher dispatcher) : IPersonPrompt
{
    public async Task<bool> AskAsync(string question, string yes, string no, CancellationToken ct) =>
        await dispatcher.InvokeAsync(() => dialogs.Ask(question, yes, no), DispatcherPriority.Normal, ct);
}
