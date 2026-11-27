using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace PortalBoxImager.Tests.Views;

/// <summary>
/// The main window shows the current page twice: as the page (App.xaml's templates) and as a word
/// in the status bar (MainWindow.xaml's own templates). A page with no status-bar template falls
/// back to App.xaml's and draws the whole page again inside the 30 px status bar. Checked on the
/// XAML text, as this project does not load WPF.
/// </summary>
public sealed class PageTemplateTests
{
    private static string SourcePath(string file, [CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "src", "PortalBoxImager", file));

    private static List<string> TemplateTypes(string file) =>
        [.. XDocument.Load(SourcePath(file)).Descendants()
            .Where(e => e.Name.LocalName == "DataTemplate")
            .Select(e => (string?)e.Attribute("DataType"))
            .OfType<string>()
            .Order(StringComparer.Ordinal)];

    [Fact]
    public void EveryPage_HasAStatusBarTemplate()
    {
        var pages = TemplateTypes("App.xaml");

        Assert.Contains("{x:Type vm:CheckBoxViewModel}", pages);
        Assert.Equal(pages, TemplateTypes("MainWindow.xaml"));
    }
}
