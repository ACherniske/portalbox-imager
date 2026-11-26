namespace PortalBoxImager.ViewModels.Services;

/// <summary>Opens files in the program Windows uses for them.</summary>
public interface IShell
{
    void Open(string path);
}
