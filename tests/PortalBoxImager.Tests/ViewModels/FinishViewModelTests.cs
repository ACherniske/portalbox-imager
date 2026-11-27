using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Fakes;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

public class FinishViewModelTests
{
    // A finish page whose Card Check is never pressed.
    private static CardCheckViewModel NoCardCheck() =>
        new(() => throw new InvalidOperationException("no card check in this test"), new FakeClipboard());

    [Theory]
    [InlineData(StartupResult.Ok, "ok", "The server knows this box.")]
    [InlineData(StartupResult.NotRegistered, "not registered", "Not registered: expected for a new box.")]
    [InlineData(StartupResult.OutOfService, "out of service", "The server has this box marked out of service.")]
    [InlineData(StartupResult.Error, "error timeout", "The server could not be reached: error timeout.")]
    public void StartupMeaning_InPlainWords(StartupResult result, string text, string expected)
    {
        var vm = new FinishViewModel("aabbccddeeff", new StartupReport(result, text, 1), "v0.2.0", NoCardCheck(), new FakeClipboard(), () => { }, () => { });

        Assert.Equal(expected, vm.StartupMeaning);
    }

    [Fact]
    public void Shows_TheMacVersionAndPortalSteps()
    {
        var vm = new FinishViewModel("aabbccddeeff", new StartupReport(StartupResult.Ok, "ok", 1), "v0.3.0", NoCardCheck(), new FakeClipboard(), () => { }, () => { });

        Assert.Equal("aabbccddeeff", vm.Mac);
        Assert.Equal("Running v0.3.0", vm.VersionLine);
        Assert.Equal(
            [
                "Add the equipment in the Maker Portal with this MAC.",
                "Mark it in service.",
                "Authorize the people who may use it.",
            ],
            vm.PortalSteps);
    }

    [Fact]
    public void Commands_CallBack()
    {
        var (another, log) = (0, 0);
        var vm = new FinishViewModel("aabbccddeeff", null, null, NoCardCheck(), new FakeClipboard(), () => another++, () => log++);

        vm.SetUpAnotherCommand.Execute(null);
        vm.OpenLogCommand.Execute(null);

        Assert.Equal((1, 1), (another, log));
        Assert.Equal("", vm.StartupMeaning);
        Assert.Equal("", vm.VersionLine);
    }
}
