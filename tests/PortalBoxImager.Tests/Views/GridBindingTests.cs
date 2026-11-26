using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace PortalBoxImager.Tests.Views;

/// <summary>
/// Inside a DataGrid every cell binding joins the row's binding group, and a binding left on its
/// default trigger then waits for a row edit to commit, which never comes: an unticked checkbox
/// looked unticked but was never saved. Every editable binding in the hardware editor must
/// update at once. Checked on the XAML text, as this project does not load WPF.
/// </summary>
public sealed class GridBindingTests
{
    private static readonly string[] Editable = ["IsChecked", "SelectedItem", "Text"];

    private static string ViewPath([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "src", "PortalBoxImager", "Views", "HardwareEditor.xaml"));

    [Fact]
    public void HardwareEditor_EveryEditableBinding_UpdatesAtOnce()
    {
        var bindings = XDocument.Load(ViewPath()).Descendants()
            .SelectMany(e => e.Attributes()
                .Where(a => Editable.Contains(a.Name.LocalName) && a.Value.StartsWith("{Binding", StringComparison.Ordinal))
                .Select(a => $"{e.Name.LocalName}.{a.Name.LocalName}={a.Value}"))
            .ToList();

        var late = bindings
            .Where(b => !b.Contains("UpdateSourceTrigger=PropertyChanged", StringComparison.Ordinal)
                        && !b.StartsWith("TextBlock.", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(bindings);
        Assert.Equal([], late);
    }
}
