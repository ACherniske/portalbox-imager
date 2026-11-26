using PortalBoxImager.Core;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Tests.Fakes;
using PortalBoxImager.Tests.Runs;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

public sealed class RunViewModelTests : IDisposable
{
    private readonly RunHarness h = new();
    private readonly List<RunViewModel> runs = [];
    private readonly FakeClipboard clipboard = new();

    public void Dispose()
    {
        foreach (var run in runs)
            run.Dispose();
        h.Dispose();
    }

    private RunViewModel Run(params IRunStep[] steps)
    {
        var run = new RunViewModel(steps, RunHarness.Options(), h.Services, clipboard);
        runs.Add(run);
        return run;
    }

    [Fact]
    public async Task Rows_FollowTheRunner()
    {
        var run = Run(new ScriptedStep("A"), new ScriptedStep("B", (_, _) => throw new ImagerException("No.", "Try.")), new ScriptedStep("C"));
        Assert.Equal([StepStatus.Pending, StepStatus.Pending, StepStatus.Pending], run.Steps.Select(s => s.Status));

        var outcome = await run.RunAsync();

        Assert.Equal(1, outcome.FailedStep);
        Assert.Equal(["A", "B", "C"], run.Steps.Select(s => s.Title));
        Assert.Equal([StepStatus.Done, StepStatus.Failed, StepStatus.Pending], run.Steps.Select(s => s.Status));
        Assert.Equal("B", run.CurrentStep);
    }

    [Fact]
    public async Task Progress_ShowsTheStatusAndPercent_ClearedWhenTheNextStepStarts()
    {
        StepProgress? seenAtB = null;
        RunViewModel? run = null;
        run = Run(
            new ScriptedStep("A", (ctx, _) => { ctx.Progress.Report(new StepProgress("Writing 50%", 50)); return Task.CompletedTask; }),
            new ScriptedStep("B", (_, _) => { seenAtB = new StepProgress(run!.Status, run.Percent); return Task.CompletedTask; }),
            new ScriptedStep("C", (ctx, _) => { ctx.Progress.Report(new StepProgress("Waiting", null)); return Task.CompletedTask; }));

        await run.RunAsync();

        Assert.Equal(new StepProgress("B…", null), seenAtB);
        Assert.Equal("Waiting", run.Status);
        Assert.Null(run.Percent);
    }

    [Fact]
    public async Task Progress_KeepsThePercentOfTheLastReport()
    {
        var run = Run(new ScriptedStep("A", (ctx, _) => { ctx.Progress.Report(new StepProgress("Writing 80%", 80)); return Task.CompletedTask; }));

        await run.RunAsync();

        Assert.Equal("Writing 80%", run.Status);
        Assert.Equal(80, run.Percent);
    }

    [Fact]
    public async Task Details_ShowTheLogLines()
    {
        var run = Run(new ScriptedStep("A", (ctx, _) => { ctx.Log.Write("hello"); return Task.CompletedTask; }));

        await run.RunAsync();

        Assert.Contains(run.Details, l => l.EndsWith(" --- A", StringComparison.Ordinal));
        Assert.Contains(run.Details, l => l.EndsWith(" hello", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CopyLog_PutsEveryLineOnTheClipboard()
    {
        var run = Run(new ScriptedStep("A", (ctx, _) => { ctx.Log.Write("hello"); return Task.CompletedTask; }));
        await run.RunAsync();

        run.CopyLogCommand.Execute(null);

        Assert.Equal(string.Join(Environment.NewLine, run.Details) + Environment.NewLine, clipboard.Text);
        Assert.True(run.Details.Count >= 2);
    }

    [Fact]
    public async Task UiUpdates_ArriveOnTheThreadThatMadeTheViewModel()
    {
        using var ui = new SingleThreadContext();
        var threads = new HashSet<int>();

        await ui.Run(async () =>
        {
            var run = Run(new ScriptedStep("A", (ctx, _) =>
            {
                ctx.Log.Write("from the pool");
                ctx.Progress.Report(new StepProgress("busy", 10));
                return Task.CompletedTask;
            }));
            run.Details.CollectionChanged += (_, _) => threads.Add(Environment.CurrentManagedThreadId);
            run.PropertyChanged += (_, _) => threads.Add(Environment.CurrentManagedThreadId);
            foreach (var row in run.Steps)
                row.PropertyChanged += (_, _) => threads.Add(Environment.CurrentManagedThreadId);
            await run.RunAsync();
            await Task.Yield(); // let anything still posted run first
            return 0;
        }).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal([ui.ThreadId], threads);
    }

    [Fact]
    public async Task Cancel_IsOnlyPossibleWhileRunning()
    {
        var gate = new TaskCompletionSource();
        var run = Run(new ScriptedStep("A", (_, _) => gate.Task));
        Assert.False(run.CancelCommand.CanExecute(null));

        var going = run.RunAsync();

        Assert.True(run.IsRunning);
        Assert.True(run.CancelCommand.CanExecute(null));
        gate.SetResult();
        await going;
        Assert.False(run.IsRunning);
        Assert.False(run.CancelCommand.CanExecute(null));
    }
}
