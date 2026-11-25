using PortalBoxImager.Core.Bundles;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Fakes;
using PortalBoxImager.Tests.Profiles;
using PortalBoxImager.Tests.Releases;

namespace PortalBoxImager.Tests.Runs;

/// <summary>
/// Everything a run needs, faked: GitHub serving v0.2.0, a <see cref="FakeBox"/> on COM7 with
/// esptool and a port finder for it, a manual clock that skips through waits, and a run log in a
/// temp folder.
/// </summary>
public sealed class RunHarness : IDisposable
{
    public static readonly BoxPort Port = new(
        "COM7", "10C4", "EA60", "0123456789ABCDEF0123456789ABCDEF", "Silicon Labs CP210x USB to UART Bridge");

    /// <summary>The v0.2.0 app bundle the fake GitHub serves.</summary>
    public static readonly Bundle Release = Bundle.Read(Fixture.Bytes("v0.2.0", "portalbox.bundle"));

    private readonly string dir = Directory.CreateTempSubdirectory("pbi-run-").FullName;

    public RunHarness()
    {
        Paths = new AppPaths(Path.Combine(dir, "roaming"), Path.Combine(dir, "local"));
        Box = new FakeBox(Time);
        Flasher = new FakeFlasher(Box);
        Ports = new FakePortFinder(Port);
        Log = new RunLog(LogPath);
        Services = new Services(
            new ReleaseCatalog(GitHub.Client, new ReleaseCache(Paths)), Flasher, Box, Ports, Paths, Prompt, Time);
    }

    public ManualTime Time { get; } = new() { AutoAdvance = true };

    public AppPaths Paths { get; }

    public FakeGitHub GitHub { get; } = new();

    public FakeBox Box { get; }

    public FakeFlasher Flasher { get; }

    public FakePortFinder Ports { get; }

    public FakePrompt Prompt { get; } = new();

    public Services Services { get; }

    public SyncProgress<StepProgress> Progress { get; } = new();

    public string LogPath => Path.Combine(dir, "run.log");

    public RunLog Log { get; }

    /// <summary>The whole log file as written so far (opened alongside the run log's own handle).</summary>
    public string LogFile()
    {
        using var s = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    public static RunOptions Options(
        bool erase = true, bool devMode = false, SiteProfile? site = null, HardwareProfile? hardware = null) =>
        new(RunMode.NewBox, FakeGitHub.Repo, "v0.2.0", site ?? Samples.Personal, hardware, Port,
            erase, LoadApp: true, ReplaceSite: false, ReplaceHardware: false, ReinstallFirmware: false, devMode);

    public static RunOptions UpdateOptions(
        bool loadApp = false, bool replaceSite = false, bool replaceHardware = false, bool reinstall = false,
        bool devMode = false, SiteProfile? site = null, HardwareProfile? hardware = null) =>
        new(RunMode.Update, FakeGitHub.Repo, "v0.2.0", site ?? Samples.Personal, hardware, Port,
            Erase: false, loadApp, replaceSite, replaceHardware, reinstall, devMode);

    public RunContext Context(RunOptions options) => new(options, Services, Log, Progress);

    /// <summary>
    /// Makes the box one in service on v0.2.0: every release file, its own pins, settings, server,
    /// WiFi and update settings, a CA certificate, and a config file only it knows about.
    /// </summary>
    public void PutBoxInService()
    {
        foreach (var (path, _) in Release.Hashes)
            Put(path, Release.Content(path).ToArray());
        Put("config/pins.py", "PIN_RELAY = 21\n"u8.ToArray());
        Put("config/settings.py", "LED_COUNT = const(7)\n"u8.ToArray());
        Put("config/api_config.json", "{\"url\":\"https://old.example.edu\"}"u8.ToArray());
        Put("config/wifi_config.json", "{\"ssid\":\"OldNet\"}"u8.ToArray());
        Put("config/ota_config.json", "{\"enabled\":false}"u8.ToArray());
        Put("config/box_notes.json", "{\"room\":\"B12\"}"u8.ToArray());
        Put("ca-cert.pem", "-----BEGIN CERTIFICATE-----\nold\n"u8.ToArray());
    }

    private void Put(string path, byte[] data)
    {
        Box.Files[path] = data;
        for (var slash = path.IndexOf('/'); slash > 0; slash = path.IndexOf('/', slash + 1))
            Box.Dirs.Add(path[..slash]);
    }

    public void Dispose()
    {
        Log.Dispose();
        Directory.Delete(dir, recursive: true);
    }
}
