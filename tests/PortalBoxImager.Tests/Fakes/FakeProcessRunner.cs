using PortalBoxImager.Core.Flashing;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>
/// Replays one scripted run per call: its lines to <c>onLine</c>, then its exit code, or throws
/// its exception. Records each call's exe and arguments. A call past the script fails the test.
/// </summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Queue<(int Exit, IReadOnlyList<string> Lines, Exception? Throw)> runs = new();

    public List<(string Exe, IReadOnlyList<string> Args)> Calls { get; } = [];

    public FakeProcessRunner Then(int exit, IEnumerable<string> lines)
    {
        runs.Enqueue((exit, lines.ToArray(), null));
        return this;
    }

    public FakeProcessRunner ThenThrow(Exception e)
    {
        runs.Enqueue((0, [], e));
        return this;
    }

    public Task<int> RunAsync(string exe, IReadOnlyList<string> args, Action<string> onLine, CancellationToken ct)
    {
        Calls.Add((exe, args.ToArray()));
        Assert.True(runs.Count > 0, $"Unexpected run #{Calls.Count}: {string.Join(' ', args)}");
        var (exit, lines, toThrow) = runs.Dequeue();
        if (toThrow is not null)
            throw toThrow;

        foreach (var line in lines)
            onLine(line);
        return Task.FromResult(exit);
    }
}
