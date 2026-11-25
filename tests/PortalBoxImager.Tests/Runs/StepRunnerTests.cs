using PortalBoxImager.Core;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Fakes;

namespace PortalBoxImager.Tests.Runs;

public sealed class StepRunnerTests : IDisposable
{
    private readonly RunHarness h = new();

    public void Dispose() => h.Dispose();

    private RunContext Ctx() => h.Context(RunHarness.Options());

    [Fact]
    public async Task Runner_RunsEveryStepInOrder_AllDone()
    {
        var order = new List<string>();
        var steps = new[] { "A", "B", "C" }
            .Select(t => new ScriptedStep(t, (_, _) => { order.Add(t); return Task.CompletedTask; }))
            .ToArray();
        var runner = new StepRunner(steps);
        var events = new List<(int, StepStatus)>();
        runner.StepChanged += (i, s) => events.Add((i, s));

        var outcome = await runner.RunAsync(Ctx(), CancellationToken.None);

        Assert.Equal(new RunOutcome(true, null, null), outcome);
        Assert.Equal(["A", "B", "C"], order);
        Assert.Equal([StepStatus.Done, StepStatus.Done, StepStatus.Done], runner.Status);
        Assert.Equal(
            [(0, StepStatus.Running), (0, StepStatus.Done), (1, StepStatus.Running), (1, StepStatus.Done),
             (2, StepStatus.Running), (2, StepStatus.Done)],
            events);
    }

    [Fact]
    public async Task Runner_StopsAtFailure_ThenResumesFromIt()
    {
        var failure = new ImagerException("Step B broke.", "Press Try again.");
        var fail = true;
        var a = new ScriptedStep("A");
        var b = new ScriptedStep("B", (_, _) => fail ? throw failure : Task.CompletedTask);
        var c = new ScriptedStep("C");
        var runner = new StepRunner([a, b, c]);
        var ctx = Ctx();

        var first = await runner.RunAsync(ctx, CancellationToken.None);

        Assert.Equal(new RunOutcome(false, 1, failure), first);
        Assert.Equal([StepStatus.Done, StepStatus.Failed, StepStatus.Pending], runner.Status);
        Assert.Equal(0, c.Runs);

        fail = false;
        var second = await runner.RunAsync(ctx, CancellationToken.None);

        Assert.True(second.Success);
        Assert.Equal((1, 2, 1), (a.Runs, b.Runs, c.Runs));
        Assert.Equal([StepStatus.Done, StepStatus.Done, StepStatus.Done], runner.Status);
    }

    [Fact]
    public async Task Runner_UnexpectedException_IsWrapped()
    {
        var bug = new InvalidOperationException("index out of range somewhere");
        var runner = new StepRunner([new ScriptedStep("A", (_, _) => throw bug)]);

        var outcome = await runner.RunAsync(Ctx(), CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(0, outcome.FailedStep);
        Assert.Equal("Something unexpected went wrong.", outcome.Error!.Message);
        Assert.Equal("Press Try again; Open log has the details.", outcome.Error.NextAction);
        Assert.Same(bug, outcome.Error.InnerException);
        Assert.Contains("index out of range somewhere", h.LogFile());
        Assert.Equal([StepStatus.Failed], runner.Status);
    }

    [Fact]
    public async Task Runner_Cancelled_IsNotAFailure_StepBackToPending()
    {
        using var cts = new CancellationTokenSource();
        var b = new ScriptedStep("B", async (_, ct) =>
        {
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
        });
        var runner = new StepRunner([new ScriptedStep("A"), b, new ScriptedStep("C")]);

        var outcome = await runner.RunAsync(Ctx(), cts.Token);

        Assert.Equal(new RunOutcome(false, null, null), outcome);
        Assert.Equal([StepStatus.Done, StepStatus.Pending, StepStatus.Pending], runner.Status);
    }

    [Fact]
    public async Task Runner_StepThatBlocks_DoesNotBlockTheCallersThread()
    {
        // M8: serial and WMI calls block their thread (reset pulse, port search, link polling), so a
        // step must never run on the UI thread, while status events must arrive on it.
        using var ui = new SingleThreadContext();
        var uiFree = new ManualResetEventSlim();
        var stepThread = 0;
        var step = new ScriptedStep("Blocks", (_, _) =>
        {
            stepThread = Environment.CurrentManagedThreadId;
            ui.Post(_ => uiFree.Set(), null);
            Assert.True(uiFree.Wait(TimeSpan.FromSeconds(5)), "the step held the caller's thread");
            return Task.CompletedTask;
        });
        var runner = new StepRunner([step]);
        var eventThreads = new List<int>();
        runner.StepChanged += (_, _) => eventThreads.Add(Environment.CurrentManagedThreadId);
        var ctx = Ctx();

        var outcome = await ui.Run(() => runner.RunAsync(ctx, CancellationToken.None));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.NotEqual(ui.ThreadId, stepThread);
        Assert.Equal([ui.ThreadId, ui.ThreadId], eventThreads);
    }

    [Fact]
    public async Task Runner_ClosesTheBoxLink_WhenTheRunStops()
    {
        // esptool, another program, or the next Try again (which re-finds the port) needs it free.
        var step = new ScriptedStep("Opens", async (ctx, ct) => await ctx.Session.LinkAsync(ct));
        var failing = new ScriptedStep("Opens then fails", async (ctx, ct) =>
        {
            await ctx.Session.LinkAsync(ct);
            throw new ImagerException("Broke.", "Press Try again.");
        });

        await new StepRunner([step]).RunAsync(Ctx(), CancellationToken.None);
        Assert.Equal(0, h.Box.OpenLinks);

        await new StepRunner([failing]).RunAsync(Ctx(), CancellationToken.None);
        Assert.Equal(0, h.Box.OpenLinks);

        using var cts = new CancellationTokenSource();
        var cancelled = new ScriptedStep("Opens then is cancelled", async (ctx, ct) =>
        {
            await ctx.Session.LinkAsync(ct);
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
        });
        await new StepRunner([cancelled]).RunAsync(Ctx(), cts.Token);
        Assert.Equal(0, h.Box.OpenLinks);
        Assert.Equal(3, h.Box.Opens);
    }

    [Fact]
    public async Task Runner_FailureAfterCancel_CountsAsCancelled()
    {
        // Cancel can surface as whatever the interrupted call throws (a serial write aborted when its
        // port closes): once staff pressed Cancel, the step is not a failure.
        using var cts = new CancellationTokenSource();
        var b = new ScriptedStep("B", async (_, _) =>
        {
            await cts.CancelAsync();
            throw new BoxDisconnectedException(new IOException("port closed"));
        });
        var runner = new StepRunner([new ScriptedStep("A"), b]);

        var outcome = await runner.RunAsync(Ctx(), cts.Token);

        Assert.Equal(new RunOutcome(false, null, null), outcome);
        Assert.Equal([StepStatus.Done, StepStatus.Pending], runner.Status);
    }

    [Fact]
    public async Task Runner_ClosesTheBoxLink_OffTheCallersThread()
    {
        // M8: closing a port whose cable was pulled can block, so it must not run on the UI thread.
        using var ui = new SingleThreadContext();
        var runner = new StepRunner([new ScriptedStep("Opens", async (ctx, ct) => await ctx.Session.LinkAsync(ct))]);
        var ctx = Ctx();

        var outcome = await ui.Run(() => runner.RunAsync(ctx, CancellationToken.None));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        var closed = Assert.Single(h.Box.CloseThreads);
        Assert.NotEqual(ui.ThreadId, closed);
    }

    [Fact]
    public async Task Runner_RunAgainWhileRunning_Throws()
    {
        // A double-clicked Try again must not start a second loop over the same box.
        var release = new TaskCompletionSource();
        var runner = new StepRunner([new ScriptedStep("Waits", (_, _) => release.Task)]);
        var ctx = Ctx();

        var first = runner.RunAsync(ctx, CancellationToken.None);
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => runner.RunAsync(ctx, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        }
        finally
        {
            release.SetResult();
        }


        Assert.True((await first).Success);
        Assert.True((await runner.RunAsync(ctx, CancellationToken.None)).Success);
    }
}
