namespace PortalBoxImager.Core;

/// <summary>
/// A failure staff can act on. <see cref="Exception.Message"/> is the one sentence they read;
/// <see cref="NextAction"/> says what to do about it. Every user-facing failure derives from this.
/// </summary>
public class ImagerException(string message, string nextAction, Exception? inner = null)
    : Exception(message, inner)
{
    public string NextAction { get; } = nextAction;
}
