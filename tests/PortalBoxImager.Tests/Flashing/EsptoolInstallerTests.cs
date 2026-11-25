using System.Security.Cryptography;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Flashing;

public sealed class EsptoolInstallerTests : IDisposable
{
    private const string ExeSha256 = "7a4fc0b651197d8034dab52db1468ebf5c009d8e754306e59c7de0aa47767914";
    private const string LicenseSha256 = "498d32907f132c2cd7d3ae269f304aed87156293f63e724b83d9f62ed787d55a";

    private readonly string dir = Directory.CreateTempSubdirectory("pbi-tools-").FullName;
    private readonly AppPaths paths;

    public EsptoolInstallerTests() => paths = new AppPaths(Path.Combine(dir, "roaming"), Path.Combine(dir, "local"));

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private string Folder => Path.Combine(dir, "local", "tools", "esptool-v5.6.0");

    private static string Sha(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public async Task Installer_ExtractsExeAndLicense()
    {
        var exe = await EsptoolInstaller.EnsureAsync(paths);

        Assert.Equal(Path.Combine(Folder, "esptool.exe"), exe);
        Assert.Equal(ExeSha256, Sha(exe));
        Assert.Equal(LicenseSha256, Sha(Path.Combine(Folder, "LICENSE")));
    }

    [Fact]
    public async Task Installer_ReplacesTamperedExe()
    {
        var exe = await EsptoolInstaller.EnsureAsync(paths);
        File.WriteAllBytes(exe, [1, 2, 3]);

        Assert.Equal(exe, await EsptoolInstaller.EnsureAsync(paths));

        Assert.Equal(ExeSha256, Sha(exe));
    }

    [Fact]
    public async Task Installer_RestoresTamperedOrMissingLicense()
    {
        await EsptoolInstaller.EnsureAsync(paths);
        var license = Path.Combine(Folder, "LICENSE");

        File.WriteAllText(license, "not the GPL");
        await EsptoolInstaller.EnsureAsync(paths);
        Assert.Equal(LicenseSha256, Sha(license));

        File.Delete(license);
        await EsptoolInstaller.EnsureAsync(paths);
        Assert.Equal(LicenseSha256, Sha(license));
    }

    [Fact]
    public async Task Installer_LeavesGoodFilesAlone()
    {
        var exe = await EsptoolInstaller.EnsureAsync(paths);
        var license = Path.Combine(Folder, "LICENSE");
        var old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(exe, old);
        File.SetLastWriteTimeUtc(license, old);

        await EsptoolInstaller.EnsureAsync(paths);

        Assert.Equal(old, File.GetLastWriteTimeUtc(exe));
        Assert.Equal(old, File.GetLastWriteTimeUtc(license));
    }

    [Fact]
    public async Task Installer_LeavesNoTempFiles()
    {
        await EsptoolInstaller.EnsureAsync(paths);
        File.WriteAllBytes(Path.Combine(Folder, "esptool.exe"), [1]);
        await EsptoolInstaller.EnsureAsync(paths);

        Assert.Equal(["LICENSE", "esptool.exe"], Directory.GetFiles(Folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Installer_DiskError_SaysWhere()
    {
        Directory.CreateDirectory(Path.Combine(dir, "local"));
        File.WriteAllText(Path.Combine(dir, "local", "tools"), "a file where the folder should be");

        var e = await Assert.ThrowsAsync<ImagerException>(() => EsptoolInstaller.EnsureAsync(paths));

        Assert.Equal($"Could not set up the installer in {Folder}.", e.Message);
        Assert.Equal("Check that the disk has space and the folder is not read-only, then restart Portal Box Imager.", e.NextAction);
        Assert.IsAssignableFrom<IOException>(e.InnerException);
    }
}
