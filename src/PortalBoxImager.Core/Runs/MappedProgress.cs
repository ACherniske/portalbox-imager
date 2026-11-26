namespace PortalBoxImager.Core.Runs;

/// <summary>
/// Passes each report straight on, converted. Unlike <see cref="Progress{T}"/> it does not post to
/// a captured context, so reports reach the run's own progress in order.
/// </summary>
internal sealed class MappedProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
