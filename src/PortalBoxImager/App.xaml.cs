using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Core.Logging;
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
        DispatcherUnhandledException += OnUnhandledException;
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
            window.Closing += async (_, args) =>
            {
                // Asks during a run, then waits for the step to stop before the window goes.
                var may = main.CloseAsync();
                if (may.IsCompleted)
                {
                    args.Cancel = !may.Result;
                    return;
                }

                args.Cancel = true;
                if (await may)
                    window.Close();
            };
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

    /// <summary>
    /// The last resort for an error no screen caught: logged, told in a sentence, and the app goes on
    /// (a run in progress is not lost). Before the main window is up there is nothing to go on with.
    /// </summary>
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        var log = CrashLog.Write(AppPaths.Default.Logs, e.Exception, TimeProvider.System.GetLocalNow());
        var text = e.Exception is ImagerException known
            ? $"{known.Message}\n\n{known.NextAction}"
            : "Portal Box Imager hit a problem it did not expect.\n\nIf it stops working, close it and open it again.";
        if (log is not null)
            text += $"\n\nDetails: {log}";
        MessageBox.Show(text, "Portal Box Imager", MessageBoxButton.OK, MessageBoxImage.Error);
        if (MainWindow is not { IsLoaded: true })
            Shutdown(1);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        main?.Dispose();
        base.OnExit(e);
    }
}
