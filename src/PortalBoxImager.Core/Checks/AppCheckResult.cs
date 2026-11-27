namespace PortalBoxImager.Core.Checks;

/// <summary>
/// The app files where a box differs from a release: what Load App would copy (changed or
/// missing), then what it would delete (stale <c>.py</c> beside an <c>.mpy</c>, <c>manifest.json</c>),
/// then app files on the box that the release lacks (Load App leaves those).
/// </summary>
public sealed record AppCheckResult(IReadOnlyList<string> Differ)
{
    /// <summary>"Matches v0.2.0", "1 file differs" or "3 files differ".</summary>
    public string Summary(string tag) => Differ.Count switch
    {
        0 => $"Matches {tag}",
        1 => "1 file differs",
        var n => $"{n} files differ",
    };
}
