namespace PortalBoxImager.Core.Releases;

/// <summary>
/// One release file as GitHub published it: its asset id, its size in bytes, and its SHA-256 as
/// lowercase hex when GitHub gives a <c>sha256:</c> digest (older assets have none).
/// </summary>
public sealed record ReleaseAsset(long Id, long Size, string? Sha256);
