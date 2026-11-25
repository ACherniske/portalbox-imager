namespace PortalBoxImager.Core.Runs;

/// <summary>
/// One line of the run checklist. Every step is safe to run again after it failed part way: that
/// is what Try again does.
/// </summary>
public interface IRunStep
{
    string Title { get; }

    Task RunAsync(RunContext ctx, CancellationToken ct);
}
