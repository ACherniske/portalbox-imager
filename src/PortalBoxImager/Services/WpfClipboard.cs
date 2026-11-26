using System.Runtime.InteropServices;
using System.Windows;
using PortalBoxImager.Core;
using IClipboard = PortalBoxImager.ViewModels.Services.IClipboard;

namespace PortalBoxImager.Services;

/// <summary>
/// The Windows clipboard; WPF retries for a moment when another program holds it. Still held after
/// that is an <see cref="ImagerException"/>, which the app's last-resort handler shows in words.
/// </summary>
public sealed class WpfClipboard : IClipboard
{
    public void SetText(string text)
    {
        try
        {
            Clipboard.SetDataObject(text, copy: true);
        }
        catch (ExternalException e)
        {
            throw new ImagerException("Could not copy: another program is using the clipboard.", "Wait a moment, then copy again.", e);
        }
    }
}
