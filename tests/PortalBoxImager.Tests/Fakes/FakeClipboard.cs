using PortalBoxImager.ViewModels.Services;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>Keeps the last text copied.</summary>
public sealed class FakeClipboard : IClipboard
{
    public string? Text { get; private set; }

    public void SetText(string text) => Text = text;
}
