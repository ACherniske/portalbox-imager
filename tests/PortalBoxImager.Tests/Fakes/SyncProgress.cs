namespace PortalBoxImager.Tests.Fakes;

/// <summary>An <see cref="IProgress{T}"/> that records each report at once, on the reporting thread.</summary>
public sealed class SyncProgress<T> : IProgress<T>
{
    private readonly object gate = new();
    private readonly List<T> reports = [];

    public IReadOnlyList<T> Reports
    {
        get
        {
            lock (gate)
                return reports.ToArray();
        }
    }

    public void Report(T value)
    {
        lock (gate)
            reports.Add(value);
    }
}
