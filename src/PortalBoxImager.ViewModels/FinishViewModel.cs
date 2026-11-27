using CommunityToolkit.Mvvm.Input;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// The end of a run that worked: the MAC to enter in the Maker Portal, what the server said, what
/// to do next, and a Card Check of the box.
/// </summary>
public sealed partial class FinishViewModel(
    string? mac, StartupReport? startup, string? finalVersion, CardCheckViewModel cardCheck, IClipboard clipboard,
    Action setUpAnother, Action openLog)
{
    public string Mac { get; } = mac ?? "";

    public CardCheckViewModel CardCheck { get; } = cardCheck;

    /// <summary>The server's startup answer in plain words.</summary>
    public string StartupMeaning { get; } = startup?.Result switch
    {
        StartupResult.Ok => "The server knows this box.",
        StartupResult.NotRegistered => "Not registered: expected for a new box.",
        StartupResult.OutOfService => "The server has this box marked out of service.",
        StartupResult.Error => $"The server could not be reached: {startup.Text}.",
        _ => "",
    };

    public string VersionLine { get; } = finalVersion is null ? "" : $"Running {finalVersion}";

    public IReadOnlyList<string> PortalSteps { get; } =
    [
        "Add the equipment in the Maker Portal with this MAC.",
        "Mark it in service.",
        "Authorize the people who may use it.",
    ];

    [RelayCommand]
    private void CopyMac() => clipboard.SetText(Mac);

    /// <summary>Ends a card check first, so the box is back in its app before the main screen shows.</summary>
    [RelayCommand]
    private async Task SetUpAnotherAsync()
    {
        await CardCheck.EndAsync();
        setUpAnother();
    }

    [RelayCommand]
    private void OpenLog() => openLog();
}
