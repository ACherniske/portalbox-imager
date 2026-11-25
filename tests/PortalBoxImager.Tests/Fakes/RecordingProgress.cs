namespace PortalBoxImager.Tests.Fakes;

/// <summary>An <see cref="IProgress{T}"/> that records values on the reporting thread (no sync context).</summary>
public sealed class RecordingProgress : IProgress<double>
{
    public List<double> Values { get; } = [];

    public void Report(double value) => Values.Add(value);
}
