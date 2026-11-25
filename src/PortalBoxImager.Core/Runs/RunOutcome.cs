namespace PortalBoxImager.Core.Runs;

/// <summary>
/// How a run ended: every step done; or the index of the step that failed and why; or, with
/// neither, cancelled by staff.
/// </summary>
public sealed record RunOutcome(bool Success, int? FailedStep, ImagerException? Error);
