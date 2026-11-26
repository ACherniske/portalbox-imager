using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.ViewModels;

/// <summary>One entry of the site editor's Security list.</summary>
public sealed record SecurityChoice(WifiSecurity Value, string Label)
{
    public override string ToString() => Label;
}
