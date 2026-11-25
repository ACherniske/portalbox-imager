namespace PortalBoxImager.Core.Runs;

/// <summary>What the running step is doing, for the line under its checklist entry; <see cref="Percent"/> is 0-100 or null.</summary>
public sealed record StepProgress(string Status, double? Percent);
