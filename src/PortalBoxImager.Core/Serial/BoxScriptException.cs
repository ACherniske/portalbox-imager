namespace PortalBoxImager.Core.Serial;

/// <summary>
/// A command ran on the box and raised a Python error; <see cref="BoxError"/> is what it printed.
/// For a command whose reply stays out of the log, <see cref="BoxError"/> is only the error's type
/// and the log has nothing more, so the next step does not send people to it.
/// </summary>
public sealed class BoxScriptException(string boxError, bool logged = true)
    : ImagerException("The box reported an error.", logged ? "Press Try Again; Open Log has the box's message." : "Press Try Again.")
{
    public string BoxError { get; } = boxError;
}
