namespace PortalBoxImager.Core.Profiles;

/// <summary>A site export could not be opened: wrong passphrase, or the file was changed or damaged.</summary>
public sealed class WrongPassphraseException(Exception? inner = null)
    : ImagerException("Wrong passphrase or damaged file.", "Check the passphrase with whoever exported the file.", inner);
