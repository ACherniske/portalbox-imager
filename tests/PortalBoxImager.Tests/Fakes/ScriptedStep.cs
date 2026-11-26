using PortalBoxImager.Core.Runs;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>A step whose body the test supplies; counts how often it ran.</summary>
public sealed class ScriptedStep(string title, Func<RunContext, CancellationToken, Task> body) : IRunStep
{
    public ScriptedStep(string title) : this(title, (_, _) => Task.CompletedTask) { }

    public string Title { get; } = title;

    public int Runs { get; private set; }

    public Task RunAsync(RunContext ctx, CancellationToken ct)
    {
        Runs++;
        return body(ctx, ct);
    }
}
