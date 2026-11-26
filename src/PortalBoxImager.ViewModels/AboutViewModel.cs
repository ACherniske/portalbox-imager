using System.Reflection;
using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.Core.Flashing;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// The About dialog: this build's version, the app's license and source, and the notice for the
/// esptool it carries. Its links open only the two source pages it shows.
/// </summary>
public sealed partial class AboutViewModel(IShell shell)
{
    public const string Title = "About Portal Box Imager";

    public string Version { get; } = FormatVersion(
        typeof(AboutViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "");

    public string License => "Free software under the GNU General Public License v3.0 (GPL-3.0). It comes with no warranty.";

    public string SourceUrl => "https://github.com/ACherniske/portalbox-imager";

    public string EsptoolNotice =>
        $"Includes esptool {EsptoolInstaller.Version} by Espressif Systems, under the GNU General Public License v2.0 or later (GPL-2.0-or-later).";

    public string EsptoolSourceUrl => "https://github.com/espressif/esptool/tree/" + EsptoolInstaller.Version;

    /// <summary>"1.0.0+3fe9bdc…" (version + commit) becomes "1.0.0 (3fe9bdc)".</summary>
    public static string FormatVersion(string informational)
    {
        var plus = informational.IndexOf('+');
        if (plus < 0)
            return informational;
        var commit = informational[(plus + 1)..];
        return $"{informational[..plus]} ({commit[..Math.Min(7, commit.Length)]})";
    }

    [RelayCommand]
    private void Open(string url)
    {
        if (url == SourceUrl || url == EsptoolSourceUrl)
            shell.Open(url);
    }
}
