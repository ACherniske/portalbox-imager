using PortalBoxImager.Core;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Profiles;

/// <summary>A profile file another program holds open must give staff a message, never a raw IOException.</summary>
public sealed class ProfileFileErrorTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("pbi-locked-").FullName;
    private readonly AppPaths paths;
    private readonly SiteStore sites;
    private readonly HardwareStore hardware;

    public ProfileFileErrorTests()
    {
        paths = new AppPaths(Path.Combine(dir, "roaming"), Path.Combine(dir, "local"));
        sites = new SiteStore(paths, new FakeProtector());
        hardware = new HardwareStore(paths);
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    private string SiteFile => Path.Combine(paths.Sites, Samples.Personal.Id + ".json");

    private string HardwareFile => Path.Combine(paths.Hardware, Samples.Hardware.Id + ".json");

    [Fact]
    public void Sites_List_FileInUse_SaysWhichFile()
    {
        sites.Save(Samples.Personal);
        using var held = Lock(SiteFile);

        var e = Assert.Throws<ImagerException>(() => sites.List());

        Assert.Equal($"Cannot read the saved location file {Samples.Personal.Id}.json.", e.Message);
        Assert.Equal($"Close any program that has {SiteFile} open, then try again.", e.NextAction);
        Assert.IsType<IOException>(e.InnerException, exactMatch: false);
    }

    [Fact]
    public void Sites_Save_FileInUse_SaysWhichFile()
    {
        sites.Save(Samples.Personal);
        using var held = Lock(SiteFile);

        var e = Assert.Throws<ImagerException>(() => sites.Save(Samples.Personal with { Name = "Renamed" }));

        Assert.Equal($"Cannot save the location file {Samples.Personal.Id}.json.", e.Message);
        Assert.Equal($"Close any program that has {SiteFile} open and check there is free disk space, then try again.", e.NextAction);
    }

    [Fact]
    public void Sites_Delete_FileInUse_SaysWhichFile()
    {
        sites.Save(Samples.Personal);
        using var held = Lock(SiteFile);

        var e = Assert.Throws<ImagerException>(() => sites.Delete(Samples.Personal.Id));

        Assert.Equal($"Cannot delete the location file {Samples.Personal.Id}.json.", e.Message);
        Assert.Equal($"Close any program that has {SiteFile} open, then try again.", e.NextAction);
    }

    [Fact]
    public void Hardware_AllThree_FileInUse_SayHardware()
    {
        hardware.Save(Samples.Hardware);
        using var held = Lock(HardwareFile);

        Assert.Equal($"Cannot read the saved hardware file {Samples.Hardware.Id}.json.",
            Assert.Throws<ImagerException>(() => hardware.List()).Message);
        Assert.Equal($"Cannot save the hardware file {Samples.Hardware.Id}.json.",
            Assert.Throws<ImagerException>(() => hardware.Save(Samples.Hardware)).Message);
        Assert.Equal($"Cannot delete the hardware file {Samples.Hardware.Id}.json.",
            Assert.Throws<ImagerException>(() => hardware.Delete(Samples.Hardware.Id)).Message);
    }

    [Fact]
    public void Save_FailedMove_LeavesOldFileReadable()
    {
        sites.Save(Samples.Personal);
        using (Lock(SiteFile))
            Assert.Throws<ImagerException>(() => sites.Save(Samples.Personal with { Name = "Renamed" }));

        Assert.Equal("Example Makerspace", sites.List().Single().Name);
    }
}
