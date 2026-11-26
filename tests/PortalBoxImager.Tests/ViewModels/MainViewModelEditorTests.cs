using System.Text;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Settings;
using PortalBoxImager.Tests.Profiles;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

/// <summary>The New…, Edit… and Import… buttons beside the Site and Hardware lists.</summary>
public sealed class MainViewModelEditorTests : IDisposable
{
    private readonly AppHarness h = new();

    public void Dispose() => h.Dispose();

    private static void FillAndSave(EditorViewModel editor)
    {
        var site = Assert.IsType<SiteEditorViewModel>(editor);
        site.Name = "Second Space";
        site.ServerUrl = "https://second.example.edu";
        site.Ssid = "SecondNet";
        site.Password = "S3cret-pw";
        site.Repository = "o/r";
        site.SaveCommand.Execute(null);
    }

    private string ExportedSite(string passphrase)
    {
        var path = Path.Combine(h.Files, "lab.pbloc");
        File.WriteAllBytes(path, SiteExport.Write(Samples.Personal with { Name = "Imported Space" }, passphrase));
        return path;
    }

    // --- sites

    [Fact]
    public async Task NewSite_Saved_IsListedAndSelected()
    {
        var vm = await h.LoadedAsync();
        h.Dialogs.OnEdit = FillAndSave;

        vm.NewSiteCommand.Execute(null);

        var editor = Assert.IsType<SiteEditorViewModel>(Assert.Single(h.Dialogs.Edits));
        Assert.Equal("New Location", editor.Title);
        Assert.Equal(["Example Makerspace", "Second Space"], vm.Sites.Select(s => s.Name));
        Assert.Equal("Second Space", vm.SelectedSite?.Name);
    }

    [Fact]
    public async Task NewSite_Cancelled_KeepsTheChoice()
    {
        var vm = await h.LoadedAsync();
        var before = vm.SelectedSite;
        h.Dialogs.OnEdit = e => e.CancelCommand.Execute(null);

        vm.NewSiteCommand.Execute(null);

        Assert.Single(vm.Sites);
        Assert.Same(before, vm.SelectedSite);
    }

    [Fact]
    public async Task EditSite_NeedsASite()
    {
        var vm = await h.LoadedAsync(saveSite: false);

        Assert.False(vm.EditSiteCommand.CanExecute(null));
        Assert.True(vm.NewSiteCommand.CanExecute(null));
    }

    [Fact]
    public async Task EditSite_OpensTheChosenSite_AndShowsTheChange()
    {
        var vm = await h.LoadedAsync();
        h.Dialogs.OnEdit = e =>
        {
            var site = (SiteEditorViewModel)e;
            site.Name = "Renamed";
            site.SaveCommand.Execute(null);
        };

        vm.EditSiteCommand.Execute(null);

        Assert.Equal("Edit Example Makerspace", Assert.Single(h.Dialogs.Edits).Title);
        Assert.Equal("Renamed", Assert.Single(vm.Sites).Name);
        Assert.Equal(AppHarness.Site.Id, vm.SelectedSite?.Id);
        Assert.Equal("Renamed", vm.SelectedSite?.Name);
    }

    [Fact]
    public async Task EditSite_Deleted_SelectsTheFirstLeft()
    {
        h.Sites.Save(Samples.Enterprise);
        var vm = await h.LoadedAsync();
        vm.SelectedSite = vm.Sites.Single(s => s.Id == AppHarness.Site.Id);
        h.Dialogs.OnEdit = e => ((SiteEditorViewModel)e).DeleteCommand.Execute(null);

        vm.EditSiteCommand.Execute(null);

        Assert.Equal(Samples.Enterprise.Id, Assert.Single(vm.Sites).Id);
        Assert.Equal(Samples.Enterprise.Id, vm.SelectedSite?.Id);
    }

    [Fact]
    public async Task ImportSite_WrongPassphrase_ErrorShown_StoreUnchanged()
    {
        var vm = await h.LoadedAsync();
        h.Dialogs.OpenFileAnswers.Enqueue(ExportedSite("right passphrase"));
        h.Dialogs.PassphraseAnswers.Enqueue("wrong passphrase");
        h.Dialogs.ConfirmAnswer = false;

        vm.ImportSiteCommand.Execute(null);

        Assert.Equal(("Import Location", "Portal Box location (*.pbloc)|*.pbloc"), Assert.Single(h.Dialogs.OpenFiles));
        Assert.Equal(("Import Location", "Enter the passphrase for lab.pbloc.", false), Assert.Single(h.Dialogs.Passphrases));
        Assert.Equal(
            ("Import Location", "Wrong passphrase or damaged file. Check the passphrase with whoever exported the file.", "Try Again", "Cancel"),
            Assert.Single(h.Dialogs.Confirms));
        Assert.Equal([AppHarness.Site.Id], h.Sites.List().Select(s => s.Id));
        Assert.Single(vm.Sites);
    }

    [Fact]
    public async Task ImportSite_WrongThenRight_SavesAndSelectsIt()
    {
        var vm = await h.LoadedAsync();
        h.Dialogs.OpenFileAnswers.Enqueue(ExportedSite("right passphrase"));
        h.Dialogs.PassphraseAnswers.Enqueue("wrong passphrase");
        h.Dialogs.PassphraseAnswers.Enqueue("right passphrase");
        h.Dialogs.ConfirmAnswers.Enqueue(true);

        vm.ImportSiteCommand.Execute(null);

        Assert.Equal(2, h.Dialogs.Passphrases.Count);
        var imported = Assert.Single(h.Sites.List(), s => s.Name == "Imported Space");
        Assert.NotEqual(Samples.Personal.Id, imported.Id);
        Assert.Equal("S3cret-pw", imported.Wifi.Password);
        Assert.Equal(imported.Id, vm.SelectedSite?.Id);
    }

    [Fact]
    public async Task ImportSite_CancelledAtTheFile_AsksNothingElse()
    {
        var vm = await h.LoadedAsync();
        h.Dialogs.OpenFileAnswers.Enqueue(null);

        vm.ImportSiteCommand.Execute(null);

        Assert.Empty(h.Dialogs.Passphrases);
        Assert.Single(h.Sites.List());
    }

    [Fact]
    public async Task ImportSite_CancelledAtThePassphrase_ImportsNothing()
    {
        var vm = await h.LoadedAsync();
        h.Dialogs.OpenFileAnswers.Enqueue(ExportedSite("right passphrase"));
        h.Dialogs.PassphraseAnswers.Enqueue(null);

        vm.ImportSiteCommand.Execute(null);

        Assert.Empty(h.Dialogs.Confirms);
        Assert.Single(h.Sites.List());
    }

    [Fact]
    public async Task ImportSite_FileGone_SaysWhy()
    {
        var vm = await h.LoadedAsync();
        h.Dialogs.OpenFileAnswers.Enqueue(Path.Combine(h.Files, "gone.pbsite"));

        vm.ImportSiteCommand.Execute(null);

        var shown = Assert.Single(h.Dialogs.Informs);
        Assert.Equal("Import Location", shown.Title);
        Assert.StartsWith("The file could not be read: ", shown.Text, StringComparison.Ordinal);
        Assert.Empty(h.Dialogs.Passphrases);
    }

    // --- hardware

    [Fact]
    public void NewHardware_NeedsARelease()
    {
        var vm = h.Create();

        Assert.False(vm.NewHardwareCommand.CanExecute(null));
    }

    [Fact]
    public async Task EditHardware_NotForReleaseDefaults()
    {
        h.Hardware.Save(Samples.Hardware);
        var vm = await h.LoadedAsync();

        Assert.Same(HardwareChoice.ReleaseDefaults, vm.SelectedHardware);
        Assert.False(vm.EditHardwareCommand.CanExecute(null));

        vm.SelectedHardware = vm.Hardware[1];
        Assert.True(vm.EditHardwareCommand.CanExecute(null));
    }

    [Fact]
    public async Task Choices_RaiseCanExecuteChanged_ForTheEditorButtons()
    {
        h.Hardware.Save(Samples.Hardware);
        var vm = await h.LoadedAsync();
        var raised = new List<string>();
        vm.EditSiteCommand.CanExecuteChanged += (_, _) => raised.Add("edit site");
        vm.NewHardwareCommand.CanExecuteChanged += (_, _) => raised.Add("new hardware");
        vm.EditHardwareCommand.CanExecuteChanged += (_, _) => raised.Add("edit hardware");

        vm.SelectedHardware = vm.Hardware[1];
        Assert.Equal(["edit hardware"], raised);
        raised.Clear();

        vm.SelectedFirmware = null;
        Assert.Equal(["new hardware", "edit hardware"], raised);
        raised.Clear();

        vm.SelectedSite = null;
        Assert.Contains("edit site", raised);
    }

    [Fact]
    public async Task NewHardware_EditsTheReleaseDefaults_AndSelectsTheSavedBuild()
    {
        var vm = await h.LoadedAsync();
        h.Dialogs.OnEdit = e =>
        {
            var hw = Assert.IsType<HardwareEditorViewModel>(e);
            hw.Name = "Twelve LEDs";
            hw.Settings.Single(r => r.Name == "LED_COUNT").Value = "12";
            hw.SaveCommand.Execute(null);
        };

        await vm.NewHardwareCommand.ExecuteAsync(null);

        var editor = Assert.IsType<HardwareEditorViewModel>(Assert.Single(h.Dialogs.Edits));
        Assert.Equal("Defaults from v0.2.0", editor.Release);
        var build = Assert.Single(h.Hardware.List());
        Assert.Equal(new SettingValue.Int(12), build.Settings["LED_COUNT"]);
        Assert.Equal(["Release Defaults", "Twelve LEDs"], vm.Hardware.Select(c => c.Name));
        Assert.Equal(build.Id, vm.SelectedHardware?.Profile?.Id);
        Assert.Null(vm.HardwareNotice);
    }

    [Fact]
    public async Task EditHardware_Deleted_BackToReleaseDefaults()
    {
        h.Hardware.Save(Samples.Hardware);
        var vm = await h.LoadedAsync();
        vm.SelectedHardware = vm.Hardware[1];
        h.Dialogs.OnEdit = e => ((HardwareEditorViewModel)e).DeleteCommand.Execute(null);

        await vm.EditHardwareCommand.ExecuteAsync(null);

        Assert.Equal("Edit Rev C board", Assert.Single(h.Dialogs.Edits).Title);
        Assert.Empty(h.Hardware.List());
        Assert.Equal([HardwareChoice.ReleaseDefaults], vm.Hardware);
        Assert.Same(HardwareChoice.ReleaseDefaults, vm.SelectedHardware);
    }

    [Fact]
    public async Task NewHardware_ReleaseUnavailable_SaysWhy()
    {
        var vm = await h.LoadedAsync();
        h.Run.GitHub.Offline = true;

        await vm.NewHardwareCommand.ExecuteAsync(null);

        Assert.Empty(h.Dialogs.Edits);
        Assert.StartsWith("Could not get v0.2.0's settings: ", vm.HardwareNotice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportHardware_SavesAndSelectsIt()
    {
        var vm = await h.LoadedAsync();
        var path = Path.Combine(h.Files, "rev-c.pbhw");
        File.WriteAllBytes(path, HardwareExport.Write(Samples.Hardware));
        h.Dialogs.OpenFileAnswers.Enqueue(path);

        vm.ImportHardwareCommand.Execute(null);

        Assert.Equal(("Import Hardware Build", "Portal Box hardware (*.pbhw)|*.pbhw"), Assert.Single(h.Dialogs.OpenFiles));
        var build = Assert.Single(h.Hardware.List());
        Assert.Equal("Rev C board", build.Name);
        Assert.Equal(build.Id, vm.SelectedHardware?.Profile?.Id);
    }

    [Fact]
    public async Task ImportHardware_Damaged_SaysWhy()
    {
        var vm = await h.LoadedAsync();
        var path = Path.Combine(h.Files, "junk.pbhw");
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes("not json"));
        h.Dialogs.OpenFileAnswers.Enqueue(path);

        vm.ImportHardwareCommand.Execute(null);

        Assert.Equal(
            ("Import Hardware Build", "This hardware file is damaged or from a newer tool. Ask for a fresh export."),
            Assert.Single(h.Dialogs.Informs));
        Assert.Empty(h.Hardware.List());
    }

    // --- store failures are told, not crashes

    [Fact]
    public async Task ImportSite_CannotSave_ShowsWhy_ListUnchanged()
    {
        var vm = await h.LoadedAsync();
        Directory.Delete(h.Run.Paths.Sites, recursive: true);
        File.WriteAllText(h.Run.Paths.Sites, "");
        h.Dialogs.OpenFileAnswers.Enqueue(ExportedSite("right passphrase"));
        h.Dialogs.PassphraseAnswers.Enqueue("right passphrase");

        vm.ImportSiteCommand.Execute(null);

        var (title, text) = Assert.Single(h.Dialogs.Informs);
        Assert.Equal("Import Location", title);
        Assert.StartsWith("Cannot save the location file ", text);
        Assert.Equal([AppHarness.Site.Id], vm.Sites.Select(s => s.Id));
    }

    [Fact]
    public async Task NewSite_SavedButTheListCannotBeRead_ShowsWhy()
    {
        var vm = await h.LoadedAsync();
        var held = new List<FileStream>();
        h.Dialogs.OnEdit = e =>
        {
            FillAndSave(e);
            held.Add(new FileStream(Path.Combine(h.Run.Paths.Sites, AppHarness.Site.Id + ".json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None));
        };

        try
        {
            vm.NewSiteCommand.Execute(null);
        }
        finally
        {
            held.ForEach(f => f.Dispose());
        }

        var (title, text) = Assert.Single(h.Dialogs.Informs);
        Assert.Equal("Locations", title);
        Assert.StartsWith($"Cannot read the saved location file {AppHarness.Site.Id}.json.", text);
    }

    [Fact]
    public async Task NewHardware_SavedButTheListCannotBeRead_ShowsWhy()
    {
        h.Hardware.Save(Samples.Hardware);
        var vm = await h.LoadedAsync();
        var held = new List<FileStream>();
        h.Dialogs.OnEdit = e =>
        {
            var build = Assert.IsType<HardwareEditorViewModel>(e);
            build.Name = "Second board";
            build.SaveCommand.Execute(null);
            held.Add(new FileStream(Path.Combine(h.Run.Paths.Hardware, Samples.Hardware.Id + ".json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None));
        };

        try
        {
            await vm.NewHardwareCommand.ExecuteAsync(null);
        }
        finally
        {
            held.ForEach(f => f.Dispose());
        }

        var (title, text) = Assert.Single(h.Dialogs.Informs);
        Assert.Equal("Hardware Builds", title);
        Assert.StartsWith($"Cannot read the saved hardware file {Samples.Hardware.Id}.json.", text);
        Assert.Same(HardwareChoice.ReleaseDefaults, vm.SelectedHardware);
    }
}
