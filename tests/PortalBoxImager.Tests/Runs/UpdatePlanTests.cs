using System.Text.RegularExpressions;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Bundles;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Runs;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Core.Settings;
using PortalBoxImager.Tests.Profiles;

namespace PortalBoxImager.Tests.Runs;

public sealed class UpdatePlanTests : IDisposable
{
    private const int ReachBox = 1;

    /// <summary><c>sys.implementation._mpy</c> of MicroPython built for .mpy 6.2 (one older than v0.2.0's 6.3).</summary>
    private const int OldMpyRaw = 0x2A06;

    private const string DevQuestion = "This box is in dev mode.";

    private static readonly Bundle Release = RunHarness.Release;

    private readonly RunHarness h = new();
    private RunContext? ctx;
    private StepRunner? runner;

    public UpdatePlanTests() => h.PutBoxInService();

    public void Dispose() => h.Dispose();

    private async Task<RunOutcome> RunUpdate(RunOptions options)
    {
        ctx = h.Context(options);
        runner = new StepRunner(UpdatePlan.Steps(options));
        return await runner.RunAsync(ctx, CancellationToken.None);
    }

    private async Task<RunOutcome> TryAgain() => await runner!.RunAsync(ctx!, CancellationToken.None);

    private Dictionary<string, byte[]> Snapshot(Func<string, bool> which) =>
        h.Box.Files.Where(f => which(f.Key)).ToDictionary(f => f.Key, f => f.Value.ToArray());

    private void AssertSame(Dictionary<string, byte[]> before)
    {
        foreach (var (path, data) in before)
            Assert.True(h.Box.Has(path) && h.Box.Files[path].SequenceEqual(data), $"{path} changed");
    }

    private void AssertAppOnBox() =>
        Assert.All(Release.Hashes, f => Assert.Equal(f.Value, GitBlob.Sha(h.Box.Files[f.Key])));

    private int FileWrites() => h.Box.Commands.Count(c => c.Contains("\"wb\")", StringComparison.Ordinal));

    [Fact]
    public void Update_StepTitles_FollowTheTicks()
    {
        Assert.Equal(
            ["Download", "Reach the box", "Install firmware", "Load app", "Write settings", "Check startup"],
            UpdatePlan.Steps(RunHarness.UpdateOptions(loadApp: true, replaceSite: true, replaceHardware: true, reinstall: true))
                .Select(s => s.Title));
        Assert.Equal(
            ["Download", "Reach the box", "Write settings", "Check startup"],
            UpdatePlan.Steps(RunHarness.UpdateOptions()).Select(s => s.Title));
        Assert.Equal(
            ["Download", "Reach the box", "Load app", "Write settings", "Check startup"],
            UpdatePlan.Steps(RunHarness.UpdateOptions(loadApp: true)).Select(s => s.Title));
    }

    [Fact]
    public async Task Update_AppOnly_KeepsConfigAndCaCertByteForByte()
    {
        h.Box.Files["core/api.mpy"] = "an older api"u8.ToArray();
        var kept = Snapshot(p => p.StartsWith("config/", StringComparison.Ordinal) || p == "ca-cert.pem");

        var outcome = await RunUpdate(RunHarness.UpdateOptions(loadApp: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        AssertSame(kept);
        AssertAppOnBox();
        Assert.Equal((0, 0), (h.Flasher.Erases, h.Flasher.Writes));
        Assert.False(h.Box.Has("config/dev_mode"));
        Assert.Empty(h.Prompt.Questions);
        Assert.Equal(1, h.Box.ClearStateCalls);
        Assert.Equal("001122334455", ctx!.Mac);
        Assert.Equal("v0.2.0", ctx.FinalVersion);
    }

    [Fact]
    public async Task Update_CopiesOnlyChangedFiles()
    {
        h.Box.Files["core/api.mpy"] = "an older api"u8.ToArray();
        h.Box.Files["certs/github_roots.pem"] = "old roots"u8.ToArray();

        var outcome = await RunUpdate(RunHarness.UpdateOptions(loadApp: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(2, FileWrites());
        AssertAppOnBox();
    }

    [Fact]
    public async Task Update_DeletesShadowedPy_AndManifest()
    {
        h.Box.Files["core/api.py"] = "old api"u8.ToArray();
        h.Box.Files["manifest.json"] = "{}"u8.ToArray();

        var outcome = await RunUpdate(RunHarness.UpdateOptions(loadApp: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.False(h.Box.Has("core/api.py"));
        Assert.False(h.Box.Has("manifest.json"));
        Assert.True(h.Box.Has("main.py") && h.Box.Has("recovery.py"));
        Assert.True(h.Box.Has("config/box_notes.json"));
    }

    [Fact]
    public async Task Update_ReplaceSite_LeavesHardwareFiles()
    {
        var hardwareFiles = Snapshot(p => p is "config/pins.py" or "config/settings.py" or "config/box_notes.json");
        var app = Snapshot(Release.Hashes.ContainsKey);

        var outcome = await RunUpdate(RunHarness.UpdateOptions(replaceSite: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        AssertSame(hardwareFiles);
        AssertSame(app);
        Assert.Equal("{\"url\":\"https://portal.example.edu\"}", h.Box.Text("config/api_config.json"));
        Assert.Contains("ota.create_config(", h.Box.Text("config/ota_config.json"));
        Assert.Contains("WiFiConfig()", h.Box.Text("config/wifi_config.json"));
        Assert.Equal(0, h.Box.ClearStateCalls);
    }

    [Fact]
    public async Task Update_ReplaceHardware_ReplacesPinsAndSettings_LeavesSiteFiles()
    {
        var siteFiles = Snapshot(p => p is "config/api_config.json" or "config/wifi_config.json" or "config/ota_config.json"
            or "ca-cert.pem");
        var hardware = new HardwareProfile(
            "hw-12", "12 LEDs", new Dictionary<string, SettingValue>(),
            new Dictionary<string, SettingValue> { ["LED_COUNT"] = new SettingValue.Int(12) });

        var outcome = await RunUpdate(RunHarness.UpdateOptions(replaceHardware: true, hardware: hardware));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        AssertSame(siteFiles);
        Assert.Equal(Fixture.Text("v0.2.0", "pins.py"), h.Box.Text("config/pins.py"));
        Assert.Contains("LED_COUNT = const(12)", h.Box.Text("config/settings.py"));
    }

    [Fact]
    public async Task Update_MissingSettingsPy_WrittenEvenWithoutHardwareTick()
    {
        h.Box.Files.Remove("config/settings.py");
        var pins = Snapshot(p => p == "config/pins.py");

        var outcome = await RunUpdate(RunHarness.UpdateOptions());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(Fixture.Text("v0.2.0", "settings.py"), h.Box.Text("config/settings.py"));
        AssertSame(pins);
    }

    [Fact]
    public async Task Update_NoRecovery_SaysUseNewBox()
    {
        h.Box.Files.Remove("recovery.py");

        var outcome = await RunUpdate(RunHarness.UpdateOptions(loadApp: true, reinstall: true));

        Assert.Equal(ReachBox, outcome.FailedStep);
        Assert.Equal("This box was set up some other way.", outcome.Error!.Message);
        Assert.Equal("Use Set up a new box instead.", outcome.Error.NextAction);
        Assert.Equal(0, h.Flasher.Writes);
        Assert.Equal(0, FileWrites());
    }

    [Fact]
    public async Task Update_MpyMismatch_AsksForReinstall()
    {
        h.Box.MpyRaw = OldMpyRaw;

        var outcome = await RunUpdate(RunHarness.UpdateOptions(loadApp: true));

        Assert.Equal(ReachBox, outcome.FailedStep);
        Assert.Equal("This box's firmware is too old for v0.2.0.", outcome.Error!.Message);
        Assert.Equal("Press Start over, tick Reinstall the firmware too, then press Update this box.", outcome.Error.NextAction);
        Assert.Equal(0, FileWrites());
    }

    [Fact]
    public async Task Update_MpyMismatch_WithReinstall_FlashesThenLoadsTheApp()
    {
        h.Box.MpyRaw = OldMpyRaw;
        h.Box.MpyRawAfterFlash = 11014;
        h.Box.Files["core/api.mpy"] = "an older api"u8.ToArray();

        var outcome = await RunUpdate(RunHarness.UpdateOptions(loadApp: true, reinstall: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(1, h.Flasher.Writes);
        Assert.Equal(h.GitHub.Firmware, h.Flasher.Firmware);
        AssertAppOnBox();
    }

    [Fact]
    public async Task Update_MpyMismatch_ReinstallWithoutLoadApp_AsksForLoadApp()
    {
        // The new MicroPython cannot import the app files built for the old one: reinstalling without
        // loading the app would leave a box out of service.
        h.Box.MpyRaw = OldMpyRaw;
        h.Box.MpyRawAfterFlash = 11014;

        var outcome = await RunUpdate(RunHarness.UpdateOptions(reinstall: true));

        Assert.Equal(ReachBox, outcome.FailedStep);
        Assert.Equal("The app on this box will not run on the new firmware.", outcome.Error!.Message);
        Assert.Equal("Press Start over, tick Load the app too, then press Update this box.", outcome.Error.NextAction);
        Assert.Equal(0, h.Flasher.Writes);
        Assert.Equal(0, FileWrites());
    }

    [Fact]
    public async Task Update_MpyMismatch_NothingTicked_AsksForBothTicks()
    {
        h.Box.MpyRaw = OldMpyRaw;

        var outcome = await RunUpdate(RunHarness.UpdateOptions());

        Assert.Equal(ReachBox, outcome.FailedStep);
        Assert.Equal("This box's firmware is too old for v0.2.0.", outcome.Error!.Message);
        Assert.Equal("Press Start over, tick Reinstall the firmware and Load the app, then press Update this box.", outcome.Error.NextAction);
    }

    [Theory]
    [InlineData(false, false, false, 240)] // site kept: the box's own update settings may be on
    [InlineData(false, true, false, 240)]
    [InlineData(false, false, true, 90)]   // kept in dev mode: no update check
    [InlineData(true, false, false, 90)]   // site replaced: the chosen site says updates off
    [InlineData(true, true, false, 240)]
    public async Task Update_CheckStartupWait_FollowsTheBoxsUpdateSettings(
        bool replaceSite, bool siteUpdatesOn, bool devMode, int seconds)
    {
        h.Box.StartupText = null;
        var site = Samples.Personal with { Ota = Samples.Personal.Ota with { Enabled = siteUpdatesOn } };

        var outcome = await RunUpdate(RunHarness.UpdateOptions(loadApp: true, replaceSite: replaceSite, site: site, devMode: devMode));

        Assert.Equal(4, outcome.FailedStep);
        Assert.IsType<NoStartupReportException>(outcome.Error);
        var waited = h.Time.Elapsed - h.Box.ResetTimes[^1];
        Assert.InRange(waited, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(seconds + 1));
    }

    [Theory]
    [InlineData(true)]  // enterprise WiFi without a certificate
    [InlineData(false)] // personal WiFi never uses one
    public async Task Update_ReplaceSite_WithoutCaCert_RemovesTheOldOne(bool enterprise)
    {
        // The firmware loads whatever /ca-cert.pem holds: the old site's certificate would make the
        // box check the new network's server against it and fail to join.
        var site = enterprise ? Samples.Enterprise with { Wifi = Samples.Enterprise.Wifi with { CaCertPem = null } } : Samples.Personal;

        var outcome = await RunUpdate(RunHarness.UpdateOptions(replaceSite: true, site: site));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.False(h.Box.Has("ca-cert.pem"));
    }

    [Fact]
    public async Task Update_ReplaceSite_Enterprise_KeepsThePasswordOutOfTheLog()
    {
        // Spec §Logs: the WiFi password is a secret; the username and identity are not.
        var outcome = await RunUpdate(RunHarness.UpdateOptions(replaceSite: true, site: Samples.Enterprise));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(Samples.Enterprise.Wifi.CaCertPem, h.Box.Text("ca-cert.pem"));
        var log = h.LogFile();
        Assert.DoesNotContain(Samples.Enterprise.Wifi.Password, log);
        Assert.DoesNotContain(PyLiteral.Str(Samples.Enterprise.Wifi.Password), log);
        Assert.Contains("\"jdoe\", \"***\"", log);
    }

    [Fact]
    public async Task Update_Reinstall_NeverErases_KeepsTheBoxsFiles()
    {
        var everything = Snapshot(_ => true);

        var outcome = await RunUpdate(RunHarness.UpdateOptions(reinstall: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal((0, 1), (h.Flasher.Erases, h.Flasher.Writes));
        AssertSame(everything);
    }

    [Fact]
    public async Task Update_Reinstall_BoxStillOnOldMpy_FailsInstallFirmware()
    {
        // The flash "succeeded" but the box still runs MicroPython for the older .mpy: a wrong or
        // half-written image. Loading the app now would leave a box that cannot import it.
        h.Box.MpyRaw = OldMpyRaw;

        var outcome = await RunUpdate(RunHarness.UpdateOptions(loadApp: true, reinstall: true));

        Assert.Equal(2, outcome.FailedStep);
        Assert.Equal("The firmware did not install as expected.", outcome.Error!.Message);
        Assert.Equal("Press Try again.", outcome.Error.NextAction);
        Assert.Contains("6.2", h.LogFile());
        Assert.Equal(0, FileWrites());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Update_DevBox_Unticked_AsksBeforeRemovingFlag(bool keep)
    {
        h.Box.Files["config/dev_mode"] = [];
        h.Prompt.Answers.Enqueue(keep);

        var outcome = await RunUpdate(RunHarness.UpdateOptions());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal([DevQuestion], h.Prompt.Questions);
        Assert.Equal(keep, h.Box.Has("config/dev_mode"));
    }

    [Fact]
    public async Task Update_DevModeTicked_NonDevBox_AddsFlag_NoPrompt()
    {
        var outcome = await RunUpdate(RunHarness.UpdateOptions(devMode: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Empty(h.Prompt.Questions);
        Assert.True(h.Box.Has("config/dev_mode"));
    }

    [Fact]
    public async Task Update_DevModeTicked_DevBox_KeepsFlag_NoPrompt()
    {
        h.Box.Files["config/dev_mode"] = [];

        var outcome = await RunUpdate(RunHarness.UpdateOptions(devMode: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Empty(h.Prompt.Questions);
        Assert.True(h.Box.Has("config/dev_mode"));
    }

    [Fact]
    public async Task Update_TryAgain_KeepsTheDevModeAnswer_WithoutAskingAgain()
    {
        h.Box.Files["config/dev_mode"] = [];
        h.Box.Files["core/api.mpy"] = "an older api"u8.ToArray();
        h.Box.CorruptOnce = "core/api.mpy";
        h.Prompt.Answers.Enqueue(true);

        var first = await RunUpdate(RunHarness.UpdateOptions(loadApp: true));
        Assert.False(first.Success);
        var second = await TryAgain();

        Assert.True(second.Success, second.Error?.ToString());
        Assert.Equal([DevQuestion], h.Prompt.Questions);
        Assert.True(h.Box.Has("config/dev_mode"));
    }

    [Fact]
    public async Task Update_StopsTheBoxOnce_ThenRestartsItOnce()
    {
        var outcome = await RunUpdate(RunHarness.UpdateOptions(loadApp: true, replaceSite: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(2, h.Box.ResetTimes.Count);
    }

    [Theory]
    [InlineData("same", null, "v0.2.0")]         // the box runs v0.2.0's files: that is its version
    [InlineData("older", "v0.1.0", "v0.1.0")]    // older files: what the box records
    [InlineData("older", null, null)]            // older files, nothing recorded: unknown
    [InlineData("missing", null, null)]          // a release file missing (an older app had fewer): not v0.2.0
    public async Task Update_WithoutLoadApp_ReportsTheAppTheBoxRuns(string app, string? recorded, string? expected)
    {
        if (app == "older")
            h.Box.Files["core/api.mpy"] = "an older api"u8.ToArray();
        if (app == "missing")
            h.Box.Files.Remove("core/api_mock.mpy");
        h.Box.Version = recorded;

        var outcome = await RunUpdate(RunHarness.UpdateOptions(replaceSite: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal(expected, ctx!.FinalVersion);
    }

    [Fact]
    public async Task Update_Reinstall_ReportsTheAppTheBoxRuns()
    {
        h.Box.Files["core/api.mpy"] = "an older api"u8.ToArray();
        h.Box.Version = "v0.1.0";

        var outcome = await RunUpdate(RunHarness.UpdateOptions(reinstall: true));

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Equal("v0.1.0", ctx!.FinalVersion);
    }

    [Fact]
    public async Task Update_LogSaysWhatTheBoxHas()
    {
        h.Box.Version = "v0.1.0";

        var outcome = await RunUpdate(RunHarness.UpdateOptions());

        Assert.True(outcome.Success, outcome.Error?.ToString());
        Assert.Matches(new Regex(@"The box runs MicroPython for \.mpy 6\.3, app v0\.1\.0, \d+ files\."), h.LogFile());
    }
}
