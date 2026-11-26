using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Server;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// The site editor: three tabs, one per file a box gets (Server: <c>api_config.json</c>; WiFi:
/// <c>wifi_config.json</c> and <c>/ca-cert.pem</c>; Updates: <c>ota_config.json</c>). Every change is
/// checked with <see cref="SiteProfile.Validate"/>; Save and Export wait until nothing is wrong.
/// </summary>
public sealed partial class SiteEditorViewModel : EditorViewModel
{
    public const string FileFilter = "Portal Box location (*.pbloc)|*.pbloc";

    private const string CertFilter = "Certificates (*.pem;*.crt;*.cer)|*.pem;*.crt;*.cer|All files (*.*)|*.*";

    // The fields whose change re-runs the checks.
    private static readonly HashSet<string> Inputs =
    [
        nameof(Name), nameof(ServerUrl), nameof(Ssid), nameof(Security), nameof(Password), nameof(Username),
        nameof(Identity), nameof(CaCertPem), nameof(Bssid), nameof(UpdatesEnabled), nameof(Repository),
        nameof(Token), nameof(IgnoreText),
    ];

    private readonly SiteProfile? original;
    private readonly string id;
    private readonly SiteStore store;
    private readonly EditorServices services;

    /// <param name="site">The site to edit, or null for a new one.</param>
    public SiteEditorViewModel(SiteProfile? site, SiteStore store, IDialogService dialogs, EditorServices services)
        : base(dialogs)
    {
        original = site;
        id = site?.Id ?? Guid.NewGuid().ToString("N");
        this.store = store;
        this.services = services;
        if (site is null)
        {
            UpdatesEnabled = true;
            Repository = RepoRef.Default.ToString();
        }
        else
        {
            Name = site.Name;
            ServerUrl = site.ServerUrl;
            Ssid = site.Wifi.Ssid;
            Security = site.Wifi.Security;
            Password = site.Wifi.Password;
            Username = site.Wifi.Username ?? "";
            Identity = site.Wifi.Identity ?? "";
            CaCertPem = site.Wifi.CaCertPem;
            Bssid = site.Wifi.Bssid ?? "";
            UpdatesEnabled = site.Ota.Enabled;
            Repository = site.Ota.Repository;
            Token = site.Ota.Token;
            IgnoreText = string.Join("\n", site.Ota.Ignore);
        }

        Recheck();
    }

    public static IReadOnlyList<SecurityChoice> SecurityChoices { get; } =
    [
        new(WifiSecurity.Wpa2Personal, "WPA2-Personal"),
        new(WifiSecurity.Wpa3Personal, "WPA3-Personal"),
        new(WifiSecurity.Peap, "WPA2-Enterprise (PEAP)"),
        new(WifiSecurity.Ttls, "WPA2-Enterprise (EAP-TTLS)"),
    ];

    public override string Title => original is null ? "New Location" : $"Edit {original.Name}";

    // --- Server tab

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UrlWarning))]
    [NotifyCanExecuteChangedFor(nameof(TestCommand))]
    public partial string ServerUrl { get; set; } = "";

    public string? UrlWarning => ServerUrl.Trim().Length == 0 ? "Empty means built-in test cards only." : null;

    /// <summary>The Test button's answer in words, or null before a test.</summary>
    [ObservableProperty]
    public partial string? TestResult { get; private set; }

    /// <summary>True when the last test found nothing wrong; null before a test or while one runs.</summary>
    [ObservableProperty]
    public partial bool? TestPassed { get; private set; }

    // --- WiFi tab

    [ObservableProperty]
    public partial string Ssid { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnterprise), nameof(IsPersonal))]
    public partial WifiSecurity Security { get; set; }

    public bool IsEnterprise => Security is WifiSecurity.Peap or WifiSecurity.Ttls;

    public bool IsPersonal => !IsEnterprise;

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string Username { get; set; } = "";

    /// <summary>The outer identity; blank means the username.</summary>
    [ObservableProperty]
    public partial string Identity { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CaCertText))]
    public partial string? CaCertPem { get; private set; }

    public string CaCertText =>
        string.IsNullOrWhiteSpace(CaCertPem) ? "No certificate chosen"
        : CaCertificate.IsPem(CaCertPem) ? CaCertificate.Describe(CaCertPem)
        : "Not a PEM certificate";

    /// <summary>Under Advanced: one access point to join; blank lets the box pick.</summary>
    [ObservableProperty]
    public partial string Bssid { get; set; } = "";

    /// <summary>What "Use this PC's WiFi" or the certificate chooser has to say, or null.</summary>
    [ObservableProperty]
    public partial string? WifiNote { get; private set; }

    // --- Updates tab

    [ObservableProperty]
    public partial bool UpdatesEnabled { get; set; }

    [ObservableProperty]
    public partial string Repository { get; set; } = "";

    /// <summary>For a private repository; blank for none.</summary>
    [ObservableProperty]
    public partial string Token { get; set; } = "";

    /// <summary>Under Advanced: device paths an update leaves alone, one per line.</summary>
    [ObservableProperty]
    public partial string IgnoreText { get; set; } = "";

    // --- checks

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrors))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(ExportCommand))]
    public partial IReadOnlyList<string> Errors { get; private set; } = [];

    public bool HasErrors => Errors.Count > 0;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } name && Inputs.Contains(name))
            Recheck();
    }

    partial void OnServerUrlChanged(string value)
    {
        TestResult = null;
        TestPassed = null;
    }

    private void Recheck() => Errors = SiteProfile.Validate(ToProfile());

    /// <summary>The site as the form shows it; the enterprise fields only for an enterprise network.</summary>
    private SiteProfile ToProfile()
    {
        var enterprise = IsEnterprise;
        var identity = Identity.Trim();
        var bssid = Bssid.Trim();
        var ignore = IgnoreText.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        return new SiteProfile(
            id,
            Name.Trim(),
            ServerUrl.Trim(),
            new WifiSettings(
                Ssid,
                Security,
                Password,
                enterprise ? Username.Trim() : null,
                enterprise && identity.Length > 0 ? identity : null,
                enterprise ? CaCertPem : null,
                bssid.Length > 0 ? bssid : null),
            new OtaSettings(UpdatesEnabled, Repository.Trim(), Token.Trim(), ignore));
    }

    // --- commands

    private bool CanTest => SiteProfile.IsHttpsAddress(ServerUrl);

    [RelayCommand(CanExecute = nameof(CanTest))]
    private async Task TestAsync()
    {
        var url = ServerUrl;
        TestResult = "Testing…";
        TestPassed = null;
        var (result, detail) = await services.CheckServer(url.Trim(), CancellationToken.None);
        if (url != ServerUrl)
            return; // The address changed while the test ran; its answer is for the old one.
        TestResult = detail;
        TestPassed = result == ServerCheckResult.Ok;
    }

    [RelayCommand]
    private async Task UsePcWifiAsync()
    {
        try
        {
            var reading = await services.PcWifi.ReadAsync(CancellationToken.None);
            Ssid = reading.Ssid;
            if (reading.Security is { } security)
                Security = security;
            WifiNote = reading.Note ?? (IsEnterprise
                ? "Filled in from this PC. Enter the username, password and CA certificate yourself."
                : "Filled in from this PC. Enter the password yourself.");
        }
        catch (ImagerException e)
        {
            WifiNote = $"{e.Message} {e.NextAction}";
        }
    }

    [RelayCommand]
    private void ChooseCaCert()
    {
        var path = Dialogs.OpenFile("Choose CA Certificate", CertFilter);
        if (path is null)
            return;
        try
        {
            CaCertPem = CaCertificate.FromFile(File.ReadAllBytes(path));
            WifiNote = null;
        }
        catch (ImagerException e)
        {
            WifiNote = $"{e.Message} {e.NextAction}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            WifiNote = $"The file could not be read: {e.Message}";
        }
    }

    private bool CanSave => !HasErrors;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (!Stored("Save Failed", () => store.Save(ToProfile())))
            return;
        SavedId = id;
        Close();
    }

    private bool CanDelete => original is not null;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete() => DeleteAfterAsking(original!.Name, "location", () => store.Delete(id));

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Export()
    {
        const string title = "Export Location";
        var passphrase = Dialogs.Passphrase(
            title,
            "Choose a passphrase of at least 8 characters. The file holds the WiFi password and update token; whoever imports it needs this passphrase.",
            twice: true);
        if (passphrase is null)
            return;
        var site = ToProfile();
        ExportTo(title, FileFilter, site.Name, ".pbloc", () => SiteExport.Write(site, passphrase));
    }
}
