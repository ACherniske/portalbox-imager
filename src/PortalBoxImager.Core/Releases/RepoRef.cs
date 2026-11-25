using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace PortalBoxImager.Core.Releases;

/// <summary>
/// A GitHub repository, <c>owner/name</c>. Both parts are checked against GitHub's own naming
/// rules, so they are safe to put in a URL path and in a cache folder path.
/// </summary>
public sealed partial record RepoRef
{
    public RepoRef(string owner, string name)
    {
        if (!IsOwner(owner))
            throw new ArgumentException($"\"{owner}\" is not a GitHub owner name.", nameof(owner));
        if (!IsName(name))
            throw new ArgumentException($"\"{name}\" is not a GitHub repository name.", nameof(name));
        Owner = owner;
        Name = name;
    }

    public string Owner { get; }

    public string Name { get; }

    /// <summary>The firmware's home repository, used when no site names another.</summary>
    public static RepoRef Default { get; } = new("ACherniske", "portalbox-firmware");

    /// <summary>Reads <c>owner/name</c>; surrounding spaces are ignored.</summary>
    public static bool TryParse(string? ownerSlashName, [NotNullWhen(true)] out RepoRef? repo)
    {
        repo = null;
        var parts = (ownerSlashName ?? "").Trim().Split('/');
        if (parts.Length != 2 || !IsOwner(parts[0]) || !IsName(parts[1]))
            return false;
        repo = new RepoRef(parts[0], parts[1]);
        return true;
    }

    public override string ToString() => $"{Owner}/{Name}";

    static bool IsOwner(string? s) => s is not null && OwnerPattern().IsMatch(s);

    static bool IsName(string? s) => s is not null && s is not "." and not ".." && NamePattern().IsMatch(s);

    [GeneratedRegex(@"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})\z")]
    private static partial Regex OwnerPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,100}\z")]
    private static partial Regex NamePattern();
}
