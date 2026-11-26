namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// The user's saved sites, one JSON file each under <see cref="AppPaths.Sites"/>. The WiFi password
/// and OTA token go through <see cref="ISecretProtector"/>; an empty secret is stored as empty.
/// </summary>
public sealed class SiteStore(AppPaths paths, ISecretProtector protector)
{
    private const string Suffix = "Protected";

    // Messages call a site a location, as the screens do.
    private const string Kind = "location";

    /// <summary>All saved sites, sorted by name.</summary>
    public IReadOnlyList<SiteProfile> List() =>
        ProfileFiles.ReadAll(paths.Sites, Kind, (o, id) => SiteJson.Read(o, id, Suffix, Unprotect))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();

    public void Save(SiteProfile site) =>
        ProfileFiles.Save(paths.Sites, site.Id, Kind, SiteJson.Write(site, withId: true, Suffix, Protect));

    public void Delete(string id) => ProfileFiles.Delete(paths.Sites, id, Kind);

    private string Protect(string plain) => plain.Length == 0 ? "" : protector.Protect(plain);

    private string Unprotect(string blob) => blob.Length == 0 ? "" : protector.Unprotect(blob);
}
