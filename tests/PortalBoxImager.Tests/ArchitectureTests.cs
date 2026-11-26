using PortalBoxImager.Core;

namespace PortalBoxImager.Tests;

public class ArchitectureTests
{
    static readonly string[] WpfAssemblies =
        ["PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml"];

    [Fact]
    public void Core_DoesNotReferenceWpf()
    {
        var refs = typeof(ImagerException).Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Assert.Empty(refs.Intersect(WpfAssemblies));
    }

    [Fact]
    public void ViewModels_DoNotReferenceWpf()
    {
        var refs = typeof(global::PortalBoxImager.ViewModels.MainViewModel).Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Assert.Empty(refs.Intersect(WpfAssemblies));
    }
}
