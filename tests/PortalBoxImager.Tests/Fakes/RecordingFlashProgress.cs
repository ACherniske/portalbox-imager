using PortalBoxImager.Core.Flashing;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>An <see cref="IProgress{T}"/> of <see cref="FlashProgress"/> that records values on the reporting thread.</summary>
public sealed class RecordingFlashProgress : IProgress<FlashProgress>
{
    public List<FlashProgress> Values { get; } = [];

    public void Report(FlashProgress value) => Values.Add(value);
}
