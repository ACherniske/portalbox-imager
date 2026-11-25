namespace PortalBoxImager.Core.Runs;

/// <summary>A file read back from the box does not hash to what was sent.</summary>
public sealed class HashMismatchException(string path)
    : ImagerException("A file did not arrive intact on the box.", "Press Try again.")
{
    /// <summary>The device path that differs.</summary>
    public string Path { get; } = path;
}
