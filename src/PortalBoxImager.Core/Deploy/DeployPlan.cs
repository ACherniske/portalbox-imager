namespace PortalBoxImager.Core.Deploy;

/// <summary>
/// What to do to a box: device paths (no leading <c>/</c>) to copy and to delete, each sorted
/// <see cref="StringComparer.Ordinal"/>.
/// </summary>
public sealed record DeployPlan(IReadOnlyList<string> Copies, IReadOnlyList<string> Deletes);
