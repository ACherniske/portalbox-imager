using PortalBoxImager.Core.Bundles;
using PortalBoxImager.Core.Deploy;

namespace PortalBoxImager.Core.Checks;

/// <summary>Compares a box's app with a release's, by the same rules Load App uses.</summary>
public static class AppCheck
{
    private static readonly Dictionary<string, string> NoExtras = [];

    /// <summary>
    /// The box matches when Load App would change nothing (<see cref="DeployRules.Plan"/> has no
    /// copies and no deletes) and the box has no app files the release lacks, such as a module
    /// left from an older release. The box's own files (<c>config/</c>, <c>ca-cert.pem</c>) never count.
    /// </summary>
    public static AppCheckResult Compare(BoxInfo box, Bundle bundle)
    {
        var plan = DeployRules.Plan(bundle.Hashes, box.Files, NoExtras);
        var listed = new HashSet<string>([.. plan.Copies, .. plan.Deletes], StringComparer.Ordinal);
        var extra = box.Files.Keys
            .Where(p => !bundle.Hashes.ContainsKey(p) && !listed.Contains(p) && !IsBoxOwn(p))
            .Order(StringComparer.Ordinal);
        return new AppCheckResult([.. plan.Copies, .. plan.Deletes, .. extra]);
    }

    private static bool IsBoxOwn(string path) =>
        path.StartsWith("config/", StringComparison.Ordinal) || path == "ca-cert.pem";
}
