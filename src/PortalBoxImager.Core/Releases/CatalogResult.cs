namespace PortalBoxImager.Core.Releases;

/// <summary>What the Firmware list shows: tags newest first, whether they came from the cache, and a line of explanation when needed.</summary>
public sealed record CatalogResult(IReadOnlyList<string> Tags, bool FromCache, string? Notice);
