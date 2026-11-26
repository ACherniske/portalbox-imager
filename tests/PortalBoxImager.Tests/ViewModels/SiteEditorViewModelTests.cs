using PortalBoxImager.Core;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Server;
using PortalBoxImager.Core.Wifi;
using PortalBoxImager.Tests.Profiles;
using PortalBoxImager.Tests.Server;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

public sealed class SiteEditorViewModelTests : IDisposable
{
    private static readonly System.Security.Cryptography.X509Certificates.X509Certificate2 Ca = TestCerts.Root("Example Campus CA");

    private static readonly SiteProfile GoodEnterprise =
        Samples.Enterprise with { Wifi = Samples.Enterprise.Wifi with { CaCertPem = Ca.ExportCertificatePem() } };

    private readonly AppHarness h = new();

    private bool closed;

    public void Dispose() => h.Dispose();

    private SiteEditorViewModel Editor(SiteProfile? site = null)
    {
        var vm = new SiteEditorViewModel(site, h.Sites, h.Dialogs, h.Editors);
        vm.CloseRequested += (_, _) => closed = true;
        return vm;
    }

    private SiteEditorViewModel Filled()
    {
        var vm = Editor();
        vm.Name = "Example Makerspace";
        vm.ServerUrl = "https://portal.example.edu";
        vm.Ssid = "ExampleNet";
        vm.Password = "S3cret-pw";
        return vm;
    }

    // --- new and edit

    [Fact]
    public void New_StartsWithUpdatesFromTheFirmwareRepository()
    {
        var vm = Editor();

        Assert.Equal("New Location", vm.Title);
        Assert.Equal(WifiSecurity.Wpa2Personal, vm.Security);
        Assert.True(vm.UpdatesEnabled);
        Assert.Equal("ACherniske/portalbox-firmware", vm.Repository);
        Assert.False(vm.IsEnterprise);
        Assert.False(vm.DeleteCommand.CanExecute(null));
        Assert.Contains("Give the location a name.", vm.Errors);
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public void SecurityChoices_NameEachKindInWords()
    {
        Assert.Equal(
            [
                (WifiSecurity.Wpa2Personal, "WPA2-Personal"),
                (WifiSecurity.Wpa3Personal, "WPA3-Personal"),
                (WifiSecurity.Peap, "WPA2-Enterprise (PEAP)"),
                (WifiSecurity.Ttls, "WPA2-Enterprise (EAP-TTLS)"),
            ],
            SiteEditorViewModel.SecurityChoices.Select(c => (c.Value, c.Label)));
    }

    [Fact]
    public void New_Filled_Save_StoresTheSiteAndCloses()
    {
        var vm = Filled();

        vm.SaveCommand.Execute(null);

        var saved = Assert.Single(h.Sites.List());
        Assert.Equal(saved.Id, vm.SavedId);
        Assert.Equal("Example Makerspace", saved.Name);
        Assert.Equal("https://portal.example.edu", saved.ServerUrl);
        Assert.Equal(new WifiSettings("ExampleNet", WifiSecurity.Wpa2Personal, "S3cret-pw", null, null, null, null), saved.Wifi);
        Assert.Equal((true, "ACherniske/portalbox-firmware", ""), (saved.Ota.Enabled, saved.Ota.Repository, saved.Ota.Token));
        Assert.Empty(saved.Ota.Ignore);
        Assert.True(closed);
    }

    [Fact]
    public void Edit_ShowsTheSite_AndSaveKeepsItsId()
    {
        h.Sites.Save(Samples.Personal);
        var vm = Editor(Samples.Personal);

        Assert.Equal("Edit Example Makerspace", vm.Title);
        Assert.Equal(
            ("Example Makerspace", "https://portal.example.edu", "ExampleNet", "S3cret-pw"),
            (vm.Name, vm.ServerUrl, vm.Ssid, vm.Password));
        Assert.Equal(("ACherniske/portalbox-firmware", "ghp_example"), (vm.Repository, vm.Token));
        Assert.Equal("/config/keep.txt\n/data", vm.IgnoreText);

        vm.Name = "Renamed";
        vm.SaveCommand.Execute(null);

        var saved = Assert.Single(h.Sites.List());
        Assert.Equal((Samples.Personal.Id, "Renamed"), (saved.Id, saved.Name));
        Assert.Equal(["/config/keep.txt", "/data"], saved.Ota.Ignore);
    }

    [Fact]
    public void Edit_Enterprise_ShowsEveryField()
    {
        var vm = Editor(GoodEnterprise);

        Assert.True(vm.IsEnterprise);
        Assert.Equal(WifiSecurity.Ttls, vm.Security);
        Assert.Equal(("jdoe", "anon@example.edu", "aa:bb:cc:dd:ee:ff"), (vm.Username, vm.Identity, vm.Bssid));
        Assert.Equal($"Example Campus CA, valid until {Ca.NotAfter:yyyy-MM-dd}", vm.CaCertText);
        Assert.Empty(vm.Errors);
    }

    [Fact]
    public void Edit_BrokenCaCertificate_SaysSo()
    {
        var vm = Editor(Samples.Enterprise);

        Assert.Equal("Not a PEM certificate", vm.CaCertText);
        Assert.Contains("The CA certificate is not a PEM certificate.", vm.Errors);
    }

    [Fact]
    public void NoCaCertificate_SaysNoneChosen()
    {
        var vm = Filled();
        vm.Security = WifiSecurity.Peap;

        Assert.Equal("No certificate chosen", vm.CaCertText);
    }

    // --- checks as you type

    [Fact]
    public void Errors_FollowEachChange_AndGateSaveAndExport()
    {
        var vm = Filled();
        Assert.Empty(vm.Errors);
        Assert.True(vm.SaveCommand.CanExecute(null));
        Assert.True(vm.ExportCommand.CanExecute(null));

        vm.Password = "short";

        Assert.Equal(["A WPA2-Personal password must be 8 to 63 characters."], vm.Errors);
        Assert.True(vm.HasErrors);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.ExportCommand.CanExecute(null));
    }

    [Fact]
    public void Errors_Changing_RaisesCanExecuteChangedForSaveAndExport()
    {
        var vm = Filled();
        var raised = new List<string>();
        vm.SaveCommand.CanExecuteChanged += (_, _) => raised.Add("save");
        vm.ExportCommand.CanExecuteChanged += (_, _) => raised.Add("export");

        vm.Password = "short";

        Assert.Equal(["save", "export"], raised);
    }

    [Fact]
    public void Errors_ChangeOfSecurity_Rechecks()
    {
        var vm = Filled();

        vm.Security = WifiSecurity.Peap;

        Assert.True(vm.IsEnterprise);
        Assert.Equal(["Enter the WiFi username.", "Choose the network's CA certificate."], vm.Errors);
    }

    [Fact]
    public void EmptyAddress_Warns_ButSaves()
    {
        var vm = Filled();

        vm.ServerUrl = "";

        Assert.Equal("Empty means built-in test cards only.", vm.UrlWarning);
        Assert.Empty(vm.Errors);
        Assert.True(vm.SaveCommand.CanExecute(null));

        vm.ServerUrl = "https://portal.example.edu";
        Assert.Null(vm.UrlWarning);
    }

    [Fact]
    public void Save_SwitchedToPersonal_DropsTheEnterpriseFields()
    {
        var vm = Editor(GoodEnterprise);

        vm.Security = WifiSecurity.Wpa2Personal;
        vm.Password = "long-enough";
        vm.SaveCommand.Execute(null);

        var wifi = Assert.Single(h.Sites.List()).Wifi;
        Assert.Equal((null, null, null), (wifi.Username, wifi.Identity, wifi.CaCertPem));
    }

    [Fact]
    public void Save_BlankIdentityAndBssid_StoredAsNone()
    {
        var vm = Editor(GoodEnterprise);

        vm.Identity = " ";
        vm.Bssid = "";
        vm.SaveCommand.Execute(null);

        var wifi = Assert.Single(h.Sites.List()).Wifi;
        Assert.Equal((null, null), (wifi.Identity, wifi.Bssid));
        Assert.Equal("jdoe", wifi.Username);
    }

    [Fact]
    public void Save_IgnoreList_OnePathPerLine()
    {
        var vm = Filled();

        vm.IgnoreText = "/a\n\n  /b \r\n";
        vm.SaveCommand.Execute(null);

        Assert.Equal(["/a", "/b"], Assert.Single(h.Sites.List()).Ota.Ignore);
    }

    // --- Test

    [Fact]
    public async Task Test_ShowsTheAnswerInWords()
    {
        var vm = Filled();
        h.ServerAnswer = (ServerCheckResult.WrongRoot, ServerCheck.WrongRootDetail);

        await vm.TestCommand.ExecuteAsync(null);

        Assert.Equal(["https://portal.example.edu"], h.ServerChecks);
        Assert.Equal(ServerCheck.WrongRootDetail, vm.TestResult);
        Assert.False(vm.TestPassed);
    }

    [Fact]
    public async Task Test_Ok_Passes()
    {
        var vm = Filled();

        await vm.TestCommand.ExecuteAsync(null);

        Assert.Equal(ServerCheck.OkDetail, vm.TestResult);
        Assert.True(vm.TestPassed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://portal.example.edu")]
    public void Test_NotAnHttpsAddress_Disabled(string url)
    {
        var vm = Filled();

        vm.ServerUrl = url;

        Assert.False(vm.TestCommand.CanExecute(null));
    }

    [Fact]
    public async Task Test_AddressChanged_ClearsTheAnswer()
    {
        var vm = Filled();
        await vm.TestCommand.ExecuteAsync(null);

        vm.ServerUrl = "https://other.example.edu";

        Assert.Null(vm.TestResult);
        Assert.Null(vm.TestPassed);
    }

    [Fact]
    public async Task Test_AddressChangedWhileTesting_IgnoresTheOldAnswer()
    {
        var answer = new TaskCompletionSource<(ServerCheckResult, string)>();
        var vm = new SiteEditorViewModel(null, h.Sites, h.Dialogs, h.Editors with { CheckServer = (_, _) => answer.Task })
        {
            ServerUrl = "https://portal.example.edu",
        };

        var test = vm.TestCommand.ExecuteAsync(null);
        Assert.Equal("Testing…", vm.TestResult);
        vm.ServerUrl = "https://other.example.edu";
        answer.SetResult((ServerCheckResult.WrongRoot, ServerCheck.WrongRootDetail));
        await test.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Null(vm.TestResult);
        Assert.Null(vm.TestPassed);
    }

    // --- Use this PC's WiFi

    [Fact]
    public async Task UsePcWifi_FillsNameAndSecurity_NotThePassword()
    {
        var vm = Filled();
        h.PcWifi.Reading = new PcWifiReading("CampusNet", WifiSecurity.Wpa3Personal, null);

        await vm.UsePcWifiCommand.ExecuteAsync(null);

        Assert.Equal(("CampusNet", WifiSecurity.Wpa3Personal, "S3cret-pw"), (vm.Ssid, vm.Security, vm.Password));
        Assert.Equal("Filled in from this PC. Enter the password yourself.", vm.WifiNote);
    }

    [Fact]
    public async Task UsePcWifi_Enterprise_AsksForTheRest()
    {
        var vm = Filled();
        h.PcWifi.Reading = new PcWifiReading("CampusNet", WifiSecurity.Peap, null);

        await vm.UsePcWifiCommand.ExecuteAsync(null);

        Assert.Equal(WifiSecurity.Peap, vm.Security);
        Assert.Equal("Filled in from this PC. Enter the username, password and CA certificate yourself.", vm.WifiNote);
    }

    [Fact]
    public async Task UsePcWifi_NoMatchingSecurity_KeepsTheChoiceAndShowsTheNote()
    {
        var vm = Filled();
        h.PcWifi.Reading = new PcWifiReading("OpenNet", null, "This PC's network is open.");

        await vm.UsePcWifiCommand.ExecuteAsync(null);

        Assert.Equal(("OpenNet", WifiSecurity.Wpa2Personal), (vm.Ssid, vm.Security));
        Assert.Equal("This PC's network is open.", vm.WifiNote);
    }

    [Fact]
    public async Task UsePcWifi_Fails_SaysWhy_AndChangesNothing()
    {
        var vm = Filled();
        h.PcWifi.Error = new ImagerException("This PC isn't connected to WiFi.", "Connect it, or type the network name.");

        await vm.UsePcWifiCommand.ExecuteAsync(null);

        Assert.Equal("ExampleNet", vm.Ssid);
        Assert.Equal("This PC isn't connected to WiFi. Connect it, or type the network name.", vm.WifiNote);
    }

    // --- CA certificate

    [Fact]
    public void ChooseCaCert_ReadsTheFile()
    {
        var vm = Filled();
        vm.Security = WifiSecurity.Peap;
        var path = Path.Combine(h.Files, "campus.cer");
        File.WriteAllBytes(path, Ca.RawData);
        h.Dialogs.OpenFileAnswers.Enqueue(path);

        vm.ChooseCaCertCommand.Execute(null);

        Assert.Equal(Ca.ExportCertificatePem() + "\n", vm.CaCertPem);
        Assert.Equal($"Example Campus CA, valid until {Ca.NotAfter:yyyy-MM-dd}", vm.CaCertText);
        Assert.DoesNotContain("Choose the network's CA certificate.", vm.Errors);
        Assert.Equal(
            ("Choose CA Certificate", "Certificates (*.pem;*.crt;*.cer)|*.pem;*.crt;*.cer|All files (*.*)|*.*"),
            Assert.Single(h.Dialogs.OpenFiles));
    }

    [Fact]
    public void ChooseCaCert_Cancelled_KeepsTheOne()
    {
        var vm = Editor(GoodEnterprise);
        h.Dialogs.OpenFileAnswers.Enqueue(null);

        vm.ChooseCaCertCommand.Execute(null);

        Assert.Equal(GoodEnterprise.Wifi.CaCertPem, vm.CaCertPem);
        Assert.Null(vm.WifiNote);
    }

    [Fact]
    public void ChooseCaCert_NotACertificate_SaysWhy_AndKeepsTheOne()
    {
        var vm = Editor(GoodEnterprise);
        var path = Path.Combine(h.Files, "notes.txt");
        File.WriteAllText(path, "hello");
        h.Dialogs.OpenFileAnswers.Enqueue(path);

        vm.ChooseCaCertCommand.Execute(null);

        Assert.Equal(GoodEnterprise.Wifi.CaCertPem, vm.CaCertPem);
        Assert.Equal(
            "This file is not a certificate. Choose the CA certificate file (.pem, .crt or .cer) from the people who run the WiFi.",
            vm.WifiNote);
    }

    // --- export

    [Fact]
    public void Export_CancelledAtPassphrase_NoFileWritten()
    {
        var vm = Filled();
        h.Dialogs.PassphraseAnswers.Enqueue(null);

        vm.ExportCommand.Execute(null);

        var asked = Assert.Single(h.Dialogs.Passphrases);
        Assert.Equal("Export Location", asked.Title);
        Assert.Equal(
            "Choose a passphrase of at least 8 characters. The file holds the WiFi password and update token; whoever imports it needs this passphrase.",
            asked.Text);
        Assert.True(asked.Twice);
        Assert.Empty(h.Dialogs.SaveFiles);
        Assert.Empty(Directory.EnumerateFiles(h.Files));
        Assert.False(closed);
    }

    [Fact]
    public void Export_CancelledAtTheFileChooser_NoFileWritten()
    {
        var vm = Filled();
        h.Dialogs.PassphraseAnswers.Enqueue("correct horse");
        h.Dialogs.SaveFileAnswers.Enqueue(null);

        vm.ExportCommand.Execute(null);

        Assert.Empty(Directory.EnumerateFiles(h.Files));
        Assert.Null(vm.Notice);
    }

    [Fact]
    public void Export_WritesAFileThePassphraseOpens()
    {
        var vm = Filled();
        vm.Name = "Lab: North/South";
        var path = Path.Combine(h.Files, "lab.pbloc");
        h.Dialogs.PassphraseAnswers.Enqueue("correct horse");
        h.Dialogs.SaveFileAnswers.Enqueue(path);

        vm.ExportCommand.Execute(null);

        Assert.Equal(("Export Location", "Portal Box location (*.pbloc)|*.pbloc", "Lab_ North_South.pbloc"), Assert.Single(h.Dialogs.SaveFiles));
        var read = SiteExport.Read(File.ReadAllBytes(path), "correct horse");
        Assert.Equal(("Lab: North/South", "S3cret-pw"), (read.Name, read.Wifi.Password));
        Assert.Equal($"Exported to {path}", vm.Notice);
        Assert.Empty(h.Sites.List());
        Assert.False(closed);
    }

    [Fact]
    public void Export_CannotWrite_SaysWhy()
    {
        var vm = Filled();
        h.Dialogs.PassphraseAnswers.Enqueue("correct horse");
        h.Dialogs.SaveFileAnswers.Enqueue(Path.Combine(h.Files, "missing-folder", "x.pbsite"));

        vm.ExportCommand.Execute(null);

        var shown = Assert.Single(h.Dialogs.Informs);
        Assert.Equal("Export Failed", shown.Title);
        Assert.StartsWith("The file could not be written: ", shown.Text, StringComparison.Ordinal);
    }

    // --- delete and cancel

    [Fact]
    public void Delete_Confirmed_RemovesTheSiteAndCloses()
    {
        h.Sites.Save(Samples.Personal);
        var vm = Editor(Samples.Personal);

        vm.DeleteCommand.Execute(null);

        Assert.Empty(h.Sites.List());
        Assert.True(vm.Deleted);
        Assert.True(closed);
        var shown = Assert.Single(h.Dialogs.Confirms);
        Assert.Equal(
            ("Delete Example Makerspace?", "This removes the location from this PC. Boxes already set up keep their settings.", "Delete", "Cancel"),
            shown);
    }

    // A file another program holds (OneDrive, antivirus) is told, not a crash; the editor stays open.
    [Fact]
    public void Save_FileInUse_ShowsWhy_AndStaysOpen()
    {
        h.Sites.Save(Samples.Personal);
        var vm = Editor(Samples.Personal);
        using var held = Lock(SiteFile);

        vm.SaveCommand.Execute(null);

        Assert.Equal(
            ("Save Failed", $"Cannot save the location file {Samples.Personal.Id}.json. Close any program that has {SiteFile} open and check there is free disk space, then try again."),
            Assert.Single(h.Dialogs.Informs));
        Assert.Equal((null, false), (vm.SavedId, closed));
    }

    [Fact]
    public void Delete_FileInUse_ShowsWhy_AndStaysOpen()
    {
        h.Sites.Save(Samples.Personal);
        var vm = Editor(Samples.Personal);
        using var held = Lock(SiteFile);

        vm.DeleteCommand.Execute(null);

        Assert.Equal(
            ("Delete Failed", $"Cannot delete the location file {Samples.Personal.Id}.json. Close any program that has {SiteFile} open, then try again."),
            Assert.Single(h.Dialogs.Informs));
        Assert.Equal((false, false), (vm.Deleted, closed));
    }

    private string SiteFile => Path.Combine(h.Run.Paths.Sites, Samples.Personal.Id + ".json");

    private static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    [Fact]
    public void Delete_Cancelled_KeepsIt()
    {
        h.Sites.Save(Samples.Personal);
        var vm = Editor(Samples.Personal);
        h.Dialogs.ConfirmAnswer = false;

        vm.DeleteCommand.Execute(null);

        Assert.Single(h.Sites.List());
        Assert.False(vm.Deleted);
        Assert.False(closed);
    }

    [Fact]
    public void Cancel_ClosesWithoutSaving()
    {
        var vm = Filled();

        vm.CancelCommand.Execute(null);

        Assert.True(closed);
        Assert.Null(vm.SavedId);
        Assert.Empty(h.Sites.List());
    }
}
