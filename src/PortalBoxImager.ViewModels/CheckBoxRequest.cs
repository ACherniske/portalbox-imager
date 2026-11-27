using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// What a Check Box compares with: the release <see cref="Tag"/> (null: none chosen) from
/// <see cref="Repo"/> (with <see cref="Token"/>, if the repository needs one), and the saved
/// locations and hardware builds.
/// </summary>
public sealed record CheckBoxRequest(
    BoxPort Port,
    string? Tag,
    RepoRef Repo,
    string? Token,
    IReadOnlyList<SiteProfile> Sites,
    IReadOnlyList<HardwareProfile> Builds);
