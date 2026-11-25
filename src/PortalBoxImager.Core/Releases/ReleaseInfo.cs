namespace PortalBoxImager.Core.Releases;

/// <summary>A published release that carries both assets a run needs.</summary>
public sealed record ReleaseInfo(string Tag, DateTimeOffset Published, long FirmwareAssetId, long BundleAssetId);
