using System.Windows.Input;
using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Services;

/// <summary>What <see cref="Views.PassphraseDialog"/> shows; <see cref="AcceptCommand"/> closes it with OK.</summary>
public sealed record PassphraseContent(PassphraseViewModel Model, ICommand AcceptCommand);
