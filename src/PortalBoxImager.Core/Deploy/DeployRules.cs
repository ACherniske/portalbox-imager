namespace PortalBoxImager.Core.Deploy;

/// <summary>
/// Decides which files to copy to and delete from a box. The same rules as the firmware's
/// <c>scripts/deploy.py</c> <c>deploy_actions</c>, so the imager and the developer script
/// leave a box in the same state.
/// </summary>
public static class DeployRules
{
    /// <summary>Files that stay <c>.py</c> on the box and are never deleted for a <c>.mpy</c>
    /// (the firmware's <c>build.ANCHORS</c>).</summary>
    public static readonly string[] Anchors = ["boot.py", "main.py", "recovery.py"];

    /// <summary>
    /// Copies each bundle file that is missing or differs; <c>config/</c> extras only when
    /// missing (a box's own settings are never overwritten); other extras when they differ.
    /// Deletes each <c>X.py</c> on the box whose <c>X.mpy</c> is in the bundle (MicroPython would
    /// import the stale <c>.py</c> first), never an anchor or anything in <c>config/</c>, and
    /// <c>manifest.json</c>.
    /// </summary>
    /// <param name="bundle">Device path → git blob SHA of the release.</param>
    /// <param name="box">Device path → git blob SHA of every file on the box.</param>
    /// <param name="extras">Device path → git blob SHA of files the imager adds beside the bundle.</param>
    public static DeployPlan Plan(
        IReadOnlyDictionary<string, string> bundle,
        IReadOnlyDictionary<string, string> box,
        IReadOnlyDictionary<string, string> extras)
    {
        var copies = new List<string>();
        foreach (var (path, sha) in bundle)
            if (!Same(box, path, sha))
                copies.Add(path);
        foreach (var (path, sha) in extras)
        {
            if (path.StartsWith("config/", StringComparison.Ordinal))
            {
                if (!box.ContainsKey(path))
                    copies.Add(path);
            }
            else if (!Same(box, path, sha))
            {
                copies.Add(path);
            }
        }

        var deletes = new List<string>();
        foreach (var path in bundle.Keys)
        {
            if (!path.EndsWith(".mpy", StringComparison.Ordinal))
                continue;
            var py = path[..^4] + ".py";
            if (box.ContainsKey(py) && !Anchors.Contains(py, StringComparer.Ordinal)
                && !py.StartsWith("config/", StringComparison.Ordinal))
                deletes.Add(py);
        }
        if (box.ContainsKey("manifest.json"))
            deletes.Add("manifest.json");

        copies.Sort(StringComparer.Ordinal);
        deletes.Sort(StringComparer.Ordinal);
        return new DeployPlan(copies.AsReadOnly(), deletes.AsReadOnly());
    }

    static bool Same(IReadOnlyDictionary<string, string> box, string path, string sha) =>
        box.TryGetValue(path, out var boxSha) && string.Equals(boxSha, sha, StringComparison.Ordinal);
}
