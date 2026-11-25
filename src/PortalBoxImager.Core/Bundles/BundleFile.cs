namespace PortalBoxImager.Core.Bundles;

/// <summary>One file in a bundle: device path, byte size and git blob SHA.</summary>
public sealed record BundleFile(string Path, int Size, string Sha);
