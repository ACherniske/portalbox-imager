namespace PortalBoxImager.Core.Releases;

/// <summary>Why a GitHub request failed, for callers that react differently (the catalog falls back to the cache on <see cref="Offline"/>).</summary>
public enum GitHubFailure
{
    NotFound,
    RateLimited,
    Offline,
    Other,
}
