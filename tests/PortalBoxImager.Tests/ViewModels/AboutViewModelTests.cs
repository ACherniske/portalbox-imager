using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Tests.Fakes;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

public sealed class AboutViewModelTests
{
    [Fact]
    public void FormatVersion_WithCommit_ShowsShortCommit()
    {
        Assert.Equal("1.0.0 (3fe9bdc)", AboutViewModel.FormatVersion("1.0.0+3fe9bdc1e2f4a5b6c7d8e9f00112233445566778"));
    }

    [Fact]
    public void FormatVersion_ShortCommit_KeptWhole()
    {
        Assert.Equal("1.0.0 (abc)", AboutViewModel.FormatVersion("1.0.0+abc"));
    }

    [Fact]
    public void FormatVersion_NoCommit_VersionOnly()
    {
        Assert.Equal("1.0.0", AboutViewModel.FormatVersion("1.0.0"));
    }

    [Fact]
    public void Version_IsThisBuild_1_0_0()
    {
        var vm = new AboutViewModel(new FakeShell());

        Assert.StartsWith("1.0.0", vm.Version);
    }

    [Fact]
    public void Esptool_NamesPinnedVersionAndLicense()
    {
        var vm = new AboutViewModel(new FakeShell());

        Assert.Contains("esptool " + EsptoolInstaller.Version, vm.EsptoolNotice);
        Assert.Contains("GPL-2.0-or-later", vm.EsptoolNotice);
        Assert.Equal("https://github.com/espressif/esptool/tree/" + EsptoolInstaller.Version, vm.EsptoolSourceUrl);
    }

    [Fact]
    public void License_IsGpl3()
    {
        var vm = new AboutViewModel(new FakeShell());

        Assert.Contains("GPL-3.0", vm.License);
        Assert.Equal("https://github.com/ACherniske/portalbox-imager", vm.SourceUrl);
    }

    [Theory]
    [InlineData("https://github.com/ACherniske/portalbox-imager")]
    [InlineData("https://github.com/espressif/esptool/tree/v5.6.0")]
    public void Open_KnownLink_OpensIt(string url)
    {
        var shell = new FakeShell();
        var vm = new AboutViewModel(shell);

        vm.OpenCommand.Execute(url);

        Assert.Equal([url], shell.Opened);
    }

    [Fact]
    public void Open_OtherText_OpensNothing()
    {
        var shell = new FakeShell();
        var vm = new AboutViewModel(shell);

        vm.OpenCommand.Execute(@"C:\Windows\System32\cmd.exe");

        Assert.Empty(shell.Opened);
    }
}
