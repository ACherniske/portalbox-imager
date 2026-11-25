namespace PortalBoxImager.Core.Serial;

/// <summary>The box's startup report: the result, its text as printed, and how many times the bootloader started.</summary>
public sealed record StartupReport(StartupResult Result, string Text, int Boots);
