using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.ViewModels;

/// <summary>One entry of the Hardware list: a saved build, or the release's own defaults (no profile).</summary>
public sealed record HardwareChoice(string Name, HardwareProfile? Profile)
{
    public static HardwareChoice ReleaseDefaults { get; } = new("Release defaults", null);

    public override string ToString() => Name;
}
