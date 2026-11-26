using System.Windows;
using IClipboard = PortalBoxImager.ViewModels.Services.IClipboard;

namespace PortalBoxImager.Services;

/// <summary>The Windows clipboard; WPF retries for a moment when another program holds it.</summary>
public sealed class WpfClipboard : IClipboard
{
    public void SetText(string text) => Clipboard.SetDataObject(text, copy: true);
}
