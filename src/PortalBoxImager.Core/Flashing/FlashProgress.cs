namespace PortalBoxImager.Core.Flashing;

/// <summary>Where esptool is, for the run screen. <see cref="Percent"/> is 0-100, or null when esptool gives none.</summary>
public sealed record FlashProgress(string Stage, double? Percent)
{
    public const string Connecting = "Connecting to the box";

    public const string Writing = "Writing the firmware";

    public const string Erasing = "Erasing the box";
}
