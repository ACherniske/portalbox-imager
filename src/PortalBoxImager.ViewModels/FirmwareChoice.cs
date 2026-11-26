namespace PortalBoxImager.ViewModels;

/// <summary>One entry of the Firmware list; <see cref="Latest"/> marks GitHub's newest release.</summary>
public sealed record FirmwareChoice(string Tag, bool Latest)
{
    public override string ToString() => Latest ? $"{Tag} (latest)" : Tag;
}
