using System.Diagnostics;
using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.Services;

/// <summary>Opens a file in the program Windows uses for its type (Notepad for a log).</summary>
public sealed class Shell : IShell
{
    public void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
}
