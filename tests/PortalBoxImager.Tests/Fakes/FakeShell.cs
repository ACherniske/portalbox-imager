using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>Records each file it was asked to open.</summary>
public sealed class FakeShell : IShell
{
    public List<string> Opened { get; } = [];

    public void Open(string path) => Opened.Add(path);
}
