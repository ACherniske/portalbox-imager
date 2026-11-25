using System.Windows;

namespace PortalBoxImager;

/// <summary>
/// Composition root: builds the services and view models by hand and shows the main window.
/// The only code-behind in the app besides <c>InitializeComponent</c>.
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
