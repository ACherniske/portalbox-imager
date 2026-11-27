namespace PortalBoxImager.Core.Checks;

/// <summary>Finding a marked line in what a box script printed.</summary>
internal static class BoxReply
{
    /// <summary>The rest of the first line that starts with <paramref name="marker"/>.</summary>
    /// <exception cref="ImagerException">No such line.</exception>
    public static string Line(string replOutput, string marker) =>
        replOutput.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .FirstOrDefault(l => l.StartsWith(marker, StringComparison.Ordinal))?[marker.Length..]
        ?? throw Unexpected();

    public static ImagerException Unexpected(Exception? inner = null) =>
        new("The box did not answer as expected.", "Press Try Again.", inner);
}
