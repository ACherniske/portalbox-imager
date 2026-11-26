using System.Windows.Input;

namespace PortalBoxImager.Services;

/// <summary>What <see cref="Views.ConfirmDialog"/> shows; <see cref="ConfirmCommand"/> closes it with yes.</summary>
public sealed record DialogContent(string Title, string Text, string Confirm, string Cancel, ICommand ConfirmCommand);
