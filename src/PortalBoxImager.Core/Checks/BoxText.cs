namespace PortalBoxImager.Core.Checks;

/// <summary>Reads what <see cref="Box.BoxScripts.ReadText"/> printed: the file's bytes, unchanged.</summary>
public static class BoxText
{
    public const string Marker = "@@TEXT ";

    /// <summary>
    /// <c>@@TEXT -</c> is a missing file (null). <c>@@TEXT +</c> starts a file; each following
    /// <c>@@TEXT &lt;base64&gt;</c> line is the next piece of it.
    /// </summary>
    /// <exception cref="ImagerException">No marker line, or a piece that is not base64.</exception>
    public static byte[]? Parse(string replOutput)
    {
        var lines = replOutput.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.StartsWith(Marker, StringComparison.Ordinal))
            .Select(l => l[Marker.Length..])
            .ToList();
        if (lines.Count == 0 || lines[0] is not ("+" or "-"))
            throw BoxReply.Unexpected();
        if (lines[0] == "-")
            return null;

        try
        {
            return [.. lines.Skip(1).SelectMany(Convert.FromBase64String)];
        }
        catch (FormatException e)
        {
            throw BoxReply.Unexpected(e);
        }
    }
}
