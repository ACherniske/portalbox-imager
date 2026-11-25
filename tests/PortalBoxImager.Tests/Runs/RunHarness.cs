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

    public RunContext Context(RunOptions options) => new(options, Services, Log, Progress);

    public void Dispose()
    {
        Log.Dispose();
        Directory.Delete(dir, recursive: true);
    }
}
