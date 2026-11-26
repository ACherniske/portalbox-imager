using System.Security.Cryptography;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Core.Flashing;

/// <summary>
/// Puts the esptool.exe embedded in this assembly, and its GPL license, under
/// <c>tools\esptool-v5.6.0\</c>. A file that is missing or whose SHA-256 differs from the pinned
/// value is rewritten; good files are left alone.
/// </summary>
public static class EsptoolInstaller
{
    public const string Version = "v5.6.0";

    /// <summary>Must match <c>EsptoolExeSha256</c> in the Core project file.</summary>
    public const string ExeSha256 = "7a4fc0b651197d8034dab52db1468ebf5c009d8e754306e59c7de0aa47767914";

    /// <summary>Must match <c>EsptoolLicenseSha256</c> in the Core project file.</summary>
    public const string LicenseSha256 = "498d32907f132c2cd7d3ae269f304aed87156293f63e724b83d9f62ed787d55a";

    /// <summary>Returns the full path of the checked esptool.exe.</summary>
    public static async Task<string> EnsureAsync(AppPaths paths)
    {
        var folder = Path.Combine(paths.Tools, "esptool-" + Version);
        try
        {
            Directory.CreateDirectory(folder);
            await EnsureFileAsync(Path.Combine(folder, "LICENSE"), "esptool.LICENSE", LicenseSha256);
            return await EnsureFileAsync(Path.Combine(folder, "esptool.exe"), "esptool.exe", ExeSha256);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ImagerException(
                $"Could not set up the installer in {folder}.",
                "Check that the disk has space and the folder is not read-only, then restart Portal Box Imager.",
                e);
        }
    }

    private static async Task<string> EnsureFileAsync(string path, string resource, string sha256)
    {
        if (File.Exists(path) && await HashAsync(path) == sha256)
            return path;

        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var source = typeof(EsptoolInstaller).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"Resource {resource} is not embedded; see tools/fetch-esptool.ps1."))
            await using (var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                await source.CopyToAsync(target);
            File.Move(temp, path, overwrite: true);
            return path;
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static async Task<string> HashAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream));
    }
}
