using PortalBoxImager.Core.Bundles;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Core.Settings;
using PortalBoxImager.Tests.Profiles;

namespace PortalBoxImager.Tests.Runs;

public sealed class NewBoxPlanTests : IDisposable
{
    private const int Download = 0, Install = 2, LoadApp = 3, WriteSettings = 4, CheckStartup = 5;

    private static readonly Bundle Release = Bundle.Read(Fixture.Bytes("v0.2.0", "portalbox.bundle"));

    private readonly RunHarness h = new();
    private RunContext? ctx;
    private StepRunner? runner;

    public void Dispose() => h.Dispose();

    private async Task<RunOutcome> RunNewBox(RunOptions options)
    {
        ctx = h.Context(options);
        runner = new StepRunner(NewBoxPlan.Steps(options));
        return await runner.RunAsync(ctx, CancellationToken.None);
    }

    private async Task<RunOutcome> TryAgain() => await runner!.RunAsync(ctx!, CancellationToken.None);

    private void AssertAppOnBox() =>
        Assert.All(Release.Hashes, f => Assert.Equal(f.Value, GitBlob.Sha(h.Box.Files[f.Key])));

    [Fact]
    public void NewBox_StepTitles_WithAndWithoutErase()
    {
        Assert.Equal(
            ["Download", "Erase", "Install firmware", "Load app", "Write settings", "Check startup"],
            NewBoxPlan.Steps(RunHarness.Options(erase: true)).Select(s => s.Title));
        Assert.Equal(
            ["Download", "Install firmware", "Load app", "Write settings", "Check startup"],
            NewBoxPlan.Steps(RunHarness.Options(erase: false)).Select(s => s.Title));
    }

    [Fact]
    public async Task NewBox_HappyPath_EndsWithAllFilesAndSettings()
    {
        var outcome = await RunNewBox(RunHarness.Options(erase: true, devMode: false));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal((1, 1), (h.Flasher.Erases, h.Flasher.Writes));
        Assert.Equal(h.GitHub.Firmware, h.Flasher.Firmware);
        Assert.False(File.Exists(h.Flasher.FirmwarePath), "the firmware temp file is left behind");
        AssertAppOnBox();
        Assert.Equal(1, h.Box.ClearStateCalls);
        Assert.Equal("{\"url\":\"https://portal.example.edu\"}", h.Box.Text("config/api_config.json"));
        Assert.Equal(Fixture.Text("v0.2.0", "pins.py"), h.Box.Text("config/pins.py"));
        Assert.Equal(Fixture.Text("v0.2.0", "settings.py"), h.Box.Text("config/settings.py"));
        Assert.True(h.Box.Has("config/wifi_config.json") && h.Box.Has("config/ota_config.json"));
        Assert.False(h.Box.Has("config/dev_mode"));
        Assert.False(h.Box.Has("ca-cert.pem"));
        Assert.Equal("001122334455", ctx!.Mac);
        Assert.Equal(StartupResult.NotRegistered, ctx.Startup!.Result);
        Assert.Equal("v0.2.0", ctx.FinalVersion);
        Assert.Equal(0, h.Box.OpenLinks);
        Assert.False(h.Box.AtRepl, "the box is left stopped at the REPL instead of running its app");
    }

    [Fact]
    public async Task NewBox_BoxOnAnotherPortNow_IsFoundThere()
    {
        h.Ports.Port = RunHarness.Port with { PortName = "COM9" };

        var outcome = await RunNewBox(RunHarness.Options());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.All(h.Flasher.Ports, p => Assert.Equal("COM9", p));
    }

    [Fact]
    public async Task NewBox_PortMovesAfterFlashing_IsFoundAgain()
    {
        // A board on native USB comes back under a new COM name after esptool resets it.
        h.Flasher.AfterWrite = () => h.Ports.Port = RunHarness.Port with { PortName = "COM9" };

        var outcome = await RunNewBox(RunHarness.Options());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.NotEmpty(h.Box.OpenedPorts);
        Assert.All(h.Box.OpenedPorts, p => Assert.Equal("COM9", p));
    }

    [Fact]
    public async Task NewBox_StopsTheBoxOnce_ThenRestartsItOnce()
    {
        // Each stop at the REPL costs about 6 s of Ctrl-C and probing.
        var outcome = await RunNewBox(RunHarness.Options());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(2, h.Box.ResetTimes.Count);
    }

    [Fact]
    public async Task NewBox_WithoutErase_ReplacesTheBoxsOwnPinsAndSettings()
    {
        h.Box.Dirs.Add("config");
        h.Box.Files["config/pins.py"] = "PIN_RELAY = 99\n"u8.ToArray();
        h.Box.Files["config/settings.py"] = "LED_COUNT = const(1)\n"u8.ToArray();

        var outcome = await RunNewBox(RunHarness.Options(erase: false));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(Fixture.Text("v0.2.0", "pins.py"), h.Box.Text("config/pins.py"));
        Assert.Equal(Fixture.Text("v0.2.0", "settings.py"), h.Box.Text("config/settings.py"));
    }

    [Fact]
    public async Task NewBox_PersonalWifi_WritesNoCaCert_EvenWhenTheSiteKeepsOne()
    {
        var site = Samples.Personal with { Wifi = Samples.Personal.Wifi with { CaCertPem = "-----BEGIN CERTIFICATE-----\n" } };

        var outcome = await RunNewBox(RunHarness.Options(site: site));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.False(h.Box.Has("ca-cert.pem"));
    }

    [Fact]
    public async Task WriteSettings_MalformedMac_Fails()
    {
        h.Box.Mac = "00:11:22:33:44:55";

        var outcome = await RunNewBox(RunHarness.Options());

        Assert.Equal(WriteSettings, outcome.FailedStep);
        Assert.Equal("The box did not answer as expected.", outcome.Error!.Message);
        Assert.Null(ctx!.Mac);
    }

    [Fact]
    public async Task NewBox_DevMode_WritesDevFlag()
    {
        var outcome = await RunNewBox(RunHarness.Options(devMode: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.True(h.Box.Has("config/dev_mode"));
    }

    [Fact]
    public async Task NewBox_HardwareOverride_AppearsInSettingsPy()
    {
        var hardware = new HardwareProfile(
            "hw-12", "12 LEDs", new Dictionary<string, SettingValue>(),
            new Dictionary<string, SettingValue> { ["LED_COUNT"] = new SettingValue.Int(12) });

        var outcome = await RunNewBox(RunHarness.Options(hardware: hardware));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Contains("LED_COUNT = const(12)", h.Box.Text("config/settings.py"));
        Assert.DoesNotContain("LED_COUNT = const(10)", h.Box.Text("config/settings.py"));
    }

    [Fact]
    public async Task NewBox_Peap_WritesCaCert()
    {
        var site = Samples.Enterprise with { Wifi = Samples.Enterprise.Wifi with { Security = WifiSecurity.Peap } };

        var outcome = await RunNewBox(RunHarness.Options(site: site));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(Samples.Enterprise.Wifi.CaCertPem, h.Box.Text("ca-cert.pem"));
    }

    [Fact]
    public async Task NewBox_CorruptedWrite_FailsLoadApp_WithHashMismatch_ThenTryAgainSucceeds()
    {
        h.Box.CorruptOnce = "core/api.mpy";

        var first = await RunNewBox(RunHarness.Options());

        Assert.Equal(LoadApp, first.FailedStep);
        var error = Assert.IsType<HashMismatchException>(first.Error);
        Assert.Equal("A file did not arrive intact on the box.", error.Message);
        Assert.Equal("Press Try again.", error.NextAction);
        Assert.Contains("core/api.mpy", h.LogFile());
        Assert.Equal(0, h.Box.ClearStateCalls);

        var second = await TryAgain();

        Assert.True(second.Success, second.Error?.ToString());
        AssertAppOnBox();
        Assert.Equal(1, h.Flasher.Writes);
    }

    [Fact]
    public async Task NewBox_CorruptedSettingsFile_FailsWriteSettings()
    {
        h.Box.CorruptOnce = "config/api_config.json";

        var outcome = await RunNewBox(RunHarness.Options());

        Assert.Equal(WriteSettings, outcome.FailedStep);
        Assert.IsType<HashMismatchException>(outcome.Error);
    }

    [Fact]
    public async Task Resume_AfterDisconnect_RerunsLoadAppOnly()
    {
        h.Box.DisconnectOnChunk = 5;

        var first = await RunNewBox(RunHarness.Options());

        Assert.Equal(LoadApp, first.FailedStep);
        Assert.IsType<BoxDisconnectedException>(first.Error);

        var started = new List<int>();
        runner!.StepChanged += (i, s) =>
        {
            if (s == StepStatus.Running)
                started.Add(i);
        };
        var second = await TryAgain();

        Assert.True(second.Success, second.Error?.ToString());
        Assert.Equal([LoadApp, WriteSettings, CheckStartup], started);
        Assert.Equal((1, 1), (h.Flasher.Erases, h.Flasher.Writes));
        AssertAppOnBox();
    }

    [Fact]
    public async Task NewBox_WithoutErase_DeletesReplacedPyAndOldManifest_KeepsAnchors()
    {
        h.Box.Dirs.Add("core");
        h.Box.Files["core/api.py"] = "old api"u8.ToArray();
        h.Box.Files["manifest.json"] = "{}"u8.ToArray();

        var outcome = await RunNewBox(RunHarness.Options(erase: false));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.False(h.Box.Has("core/api.py"));
        Assert.False(h.Box.Has("manifest.json"));
        Assert.True(h.Box.Has("main.py") && h.Box.Has("recovery.py"));
        Assert.Equal(0, h.Flasher.Erases);
    }

    [Fact]
    public async Task NewBox_LogHasNoSecrets()
    {
        var outcome = await RunNewBox(RunHarness.Options(site: Samples.Personal));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        var log = h.LogFile();
        Assert.DoesNotContain(Samples.Personal.Wifi.Password, log);
        Assert.DoesNotContain(Samples.Personal.Ota.Token, log);
        Assert.Contains("ExampleNet", log);
    }

    [Fact]
    public async Task NewBox_LogNamesFileChunks_WithoutTheirContents()
    {
        // M11: a whole app load must not put the app's base64 in the log.
        var outcome = await RunNewBox(RunHarness.Options());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        var log = h.LogFile();
        var api = Release.Content("core/api.mpy");
        Assert.DoesNotContain(Convert.ToBase64String(api.Span[..60]), log);
        Assert.Contains($"write /core/api.mpy bytes 0-1536 of {api.Length}", log);
        Assert.True(log.Length < Release.Data.Length / 2, $"log is {log.Length} chars for an {Release.Data.Length}-byte bundle");
    }

    [Theory]
    [InlineData(true, false, 240)]
    [InlineData(true, true, 90)]
    [InlineData(false, false, 90)]
    public async Task CheckStartup_TimeoutIs240sWithUpdatesOn_90sOtherwise(bool updatesOn, bool devMode, int seconds)
    {
        h.Box.StartupText = null;
        var site = Samples.Personal with { Ota = Samples.Personal.Ota with { Enabled = updatesOn } };

        var outcome = await RunNewBox(RunHarness.Options(site: site, devMode: devMode));

        Assert.Equal(CheckStartup, outcome.FailedStep);
        Assert.IsType<NoStartupReportException>(outcome.Error);
        var waited = h.Time.Elapsed - h.Box.ResetTimes[^1];
        Assert.InRange(waited, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(seconds + 1));
    }

    [Fact]
    public async Task CheckStartup_ShowsTheWait()
    {
        await RunNewBox(RunHarness.Options());

        Assert.Contains(h.Progress.Reports, p => p.Status == "The box is checking for updates");
    }

    [Fact]
    public async Task CheckStartup_AfterAnUpdateRestart_ReadsTheVersionTheBoxEndedOn()
    {
        h.Box.BootsPerStart = 2;
        h.Box.VersionAfterUpdate = "v0.3.0";

        var outcome = await RunNewBox(RunHarness.Options());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(2, ctx!.Startup!.Boots);
        Assert.Equal("v0.3.0", ctx.FinalVersion);
        Assert.Contains("_walk('/', _out)", h.Box.Commands[^1]);
        Assert.False(h.Box.AtRepl, "the box is left stopped at the REPL instead of running its app");
    }

    [Fact]
    public async Task CheckStartup_ReportWithoutABootLine_CountsAsOneStart()
    {
        // A garbled or missed [BOOT] line is not an update restart: the box runs what was loaded.
        h.Box.BootsPerStart = 0;

        var outcome = await RunNewBox(RunHarness.Options());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(0, ctx!.Startup!.Boots);
        Assert.Equal("v0.2.0", ctx.FinalVersion);
        Assert.DoesNotContain("_walk('/', _out)", h.Box.Commands[^1]);
    }

    [Fact]
    public async Task InstallFirmware_HandsEsptoolOneFixedFile_ThenDeletesIt()
    {
        var file = Path.Combine(h.Paths.Local, "runs", "firmware.bin");
        byte[]? flashed = null;
        h.Flasher.AfterWrite = () => flashed = File.ReadAllBytes(file);

        var outcome = await RunNewBox(RunHarness.Options());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(h.GitHub.Firmware, flashed);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(file)!));
    }

    [Fact]
    public async Task InstallFirmware_FileStillInUse_IsLoggedNotAFailure()
    {
        // esptool killed on cancel, or a virus scanner, can still hold the file: the flash result counts.
        var file = Path.Combine(h.Paths.Local, "runs", "firmware.bin");
        FileStream? held = null;
        h.Flasher.AfterWrite = () => held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            var outcome = await RunNewBox(RunHarness.Options());

            Assert.True(outcome.Success, outcome.Error?.ToString());
            Assert.Contains("Could not delete the firmware file", h.LogFile());
        }
        finally
        {
            held?.Dispose();
        }
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public async Task InstallFirmware_WaitsUpToThreeTriesWhileAnErasedBoxFormats(int refusals, bool succeeds)
    {
        h.Box.RefuseReplAfterFlash = refusals;

        var outcome = await RunNewBox(RunHarness.Options());

        // A refused try is RawRepl's 4 s of Ctrl-C, 0.3 s after Ctrl-B and 2 s waiting for the
        // probe; the step then waits 3 s before resetting the box again.
        var gap = h.Box.ResetTimes[1] - h.Box.ResetTimes[0];
        Assert.InRange(gap, TimeSpan.FromSeconds(9.3), TimeSpan.FromSeconds(9.5));
        if (succeeds)
        {
            Assert.True(outcome.Success, outcome.Error?.ToString());
        }
        else
        {
            Assert.Equal(Install, outcome.FailedStep);
            Assert.IsType<NoReplException>(outcome.Error);
        }
    }

    [Fact]
    public async Task NewBox_ReportsProgressForDownloadFirmwareAndFiles()
    {
        var outcome = await RunNewBox(RunHarness.Options());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        var reports = h.Progress.Reports;
        Assert.Contains(reports, p => p.Status == "Downloading the release" && p.Percent == 100);
        Assert.Contains(reports, p => p.Status == "Writing the firmware" && p.Percent == 100);
        var copying = reports.Where(p => p.Status == "Copying files").Select(p => p.Percent!.Value).ToList();
        Assert.Equal(100, copying[^1]);
        Assert.Equal(copying.Order(), copying);
    }

    [Fact]
    public async Task Download_Fails_StopsBeforeTouchingTheBox()
    {
        h.GitHub.Offline = true;

        var outcome = await RunNewBox(RunHarness.Options());

        Assert.Equal(Download, outcome.FailedStep);
        Assert.Equal(0, h.Flasher.Erases);
        Assert.Equal(0, h.Box.Opens);
    }
}
