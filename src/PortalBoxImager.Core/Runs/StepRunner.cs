namespace PortalBoxImager.Core.Runs;

/// <summary>
/// Runs a run's steps in order and keeps each one's status. Each step body runs on the thread
/// pool (serial and WMI calls block their thread); status events and the outcome come back on
/// the caller's synchronization context, so a view model can await <see cref="RunAsync"/> from the
/// UI thread and bind to <see cref="StepChanged"/> directly.
/// </summary>
public sealed class StepRunner
{
    private readonly StepStatus[] status;
    private bool running;

    public StepRunner(IReadOnlyList<IRunStep> steps)
    {
        Steps = steps;
        status = new StepStatus[steps.Count];
    }

    public IReadOnlyList<IRunStep> Steps { get; }

    public IReadOnlyList<StepStatus> Status => status.ToArray();

    /// <summary>A step's index and its new status.</summary>
    public event Action<int, StepStatus>? StepChanged;

    /// <summary>
    /// Runs from the first step not yet done, so calling it again after a failure is Try again.
    /// A failure stops the run at that step; any exception that is not an
    /// <see cref="ImagerException"/> becomes "Something unexpected went wrong." Cancelling is not a
    /// failure, whatever the interrupted call throws: the step goes back to Pending. However the run
    /// ends, the box's port is closed (on the thread pool: closing a pulled cable's port can block).
    /// Calling it while a run is still going throws <see cref="InvalidOperationException"/>.
    /// </summary>
    public async Task<RunOutcome> RunAsync(RunContext ctx, CancellationToken ct)
    {
        if (running)
            throw new InvalidOperationException("The run is already going.");
        running = true;
        try
        {
            for (var i = FirstNotDone(); i < status.Length; i++)
            {
                var step = Steps[i];
                Set(i, StepStatus.Running);
                ctx.Log.Write($"--- {step.Title}");
                try
                {
                    await Task.Run(() => step.RunAsync(ctx, ct), ct);
                }
                catch (Exception) when (ct.IsCancellationRequested)
                {
                    ctx.Log.Write($"--- {step.Title}: cancelled");
                    Set(i, StepStatus.Pending);
                    return new RunOutcome(false, null, null);
                }
                catch (Exception e)
                {
                    var error = e as ImagerException
                        ?? new ImagerException("Something unexpected went wrong.", "Press Try again; Open log has the details.", e);
                    ctx.Log.Write($"--- {step.Title} failed: {error.Message}\n{e}");
                    Set(i, StepStatus.Failed);
                    return new RunOutcome(false, i, error);
                }

                Set(i, StepStatus.Done);
            }

            return new RunOutcome(true, null, null);
        }
        finally
        {
            await Task.Run(() => ctx.Session.CloseAsync().AsTask());
            running = false;
        }
    }

    private int FirstNotDone()
    {
        var i = 0;
        while (i < status.Length && status[i] == StepStatus.Done)
            i++;
        return i;
    }

    private void Set(int i, StepStatus s)
    {
        status[i] = s;
        StepChanged?.Invoke(i, s);
    }
}
