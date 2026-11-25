using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Profiles;

public class AppPathsTests
{
    [Fact]
    public void Default_IsUnderAppDataAndLocalAppData()
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        Assert.Equal(new AppPaths(Path.Combine(roaming, "PortalBoxImager"), Path.Combine(local, "PortalBoxImager")), AppPaths.Default);
    }

    [Fact]
    public void Subpaths()
    {
        var p = new AppPaths(@"C:\r", @"C:\l");

        Assert.Equal(@"C:\r\sites", p.Sites);
        Assert.Equal(@"C:\r\hardware", p.Hardware);
        Assert.Equal(@"C:\l\releases", p.Releases);
        Assert.Equal(@"C:\l\logs", p.Logs);
        Assert.Equal(@"C:\l\tools", p.Tools);
    }
}
