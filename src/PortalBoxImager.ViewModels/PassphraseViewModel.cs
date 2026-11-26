using CommunityToolkit.Mvvm.ComponentModel;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// The passphrase dialog. With <see cref="Twice"/> (export) the passphrase is typed twice and must
/// be at least 8 characters; otherwise (import) any passphrase will do.
/// </summary>
public sealed partial class PassphraseViewModel(string title, string text, bool twice) : ObservableObject
{
    public string Title { get; } = title;

    public string Text { get; } = text;

    public bool Twice { get; } = twice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(CanAccept))]
    public partial string Passphrase { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(CanAccept))]
    public partial string Repeat { get; set; } = "";

    /// <summary>Why OK is off, once there is something to say; null otherwise.</summary>
    public string? Error =>
        !Twice || Passphrase.Length == 0 ? null
        : Passphrase.Length < 8 ? "Use at least 8 characters."
        : Repeat.Length > 0 && Repeat != Passphrase ? "The two passphrases differ."
        : null;

    public bool CanAccept => Twice ? Passphrase.Length >= 8 && Repeat == Passphrase : Passphrase.Length > 0;
}
