using System.Net.Http;
using System.Windows;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Core.Server;
using PortalBoxImager.Core.Wifi;
using PortalBoxImager.Services;
using PortalBoxImager.ViewModels;
using RunServices = PortalBoxImager.Core.Runs.Services;

namespace PortalBoxImager;

/// <summary>
/// Composition root: builds the services and view models by hand and shows the main window.
/// The only code-behind in the app besides <c>InitializeComponent</c>.
/// </summary>
public partial class App : Application
{
    private static readonly HttpClient Http = new();
    private MainViewModel? main;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var paths = AppPaths.Default;
            var esptool = await EsptoolInstaller.EnsureAsync(paths);
            var dialogs = new DialogService();
            var processes = new ProcessRunner();
            var services = new RunServices(
                new ReleaseCatalog(new GitHubClient(Http), new ReleaseCache(paths)),
                new EsptoolFlasher(processes, esptool),
                new SerialPortLinkFactory(),
                new PortFinder(),
                paths,
                new PersonPrompt(dialogs, Dispatcher),
                TimeProvider.System);
            main = new MainViewModel(
                new SiteStore(paths, new DpapiProtector()), new HardwareStore(paths), services,
                dialogs, new WpfClipboard(), new Shell(),
                new EditorServices(ServerCheck.CheckAsync, new NetshWifi(processes)));
            var window = new MainWindow { DataContext = main };
            MainWindow = window;
            window.Show();
            await main.LoadAsync();
        }
        catch (ImagerException ex)
        {
            MessageBox.Show($"{ex.Message}\n\n{ex.NextAction}", "Portal Box Imager", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        main?.Dispose();
        base.OnExit(e);
    }
}
