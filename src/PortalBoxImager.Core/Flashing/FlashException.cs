namespace PortalBoxImager.Core.Flashing;

/// <summary>An erase or write that failed. <see cref="Kind"/> is null for failures with no specific advice.</summary>
public sealed class FlashException(FlashFailure? kind, string message, string nextAction)
    : ImagerException(message, nextAction)
{
    public FlashFailure? Kind { get; } = kind;
}
