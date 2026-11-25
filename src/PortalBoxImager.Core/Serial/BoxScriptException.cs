namespace PortalBoxImager.Core.Serial;

/// <summary>A command ran on the box and raised a Python error; <see cref="BoxError"/> is what it printed.</summary>
public sealed class BoxScriptException(string boxError)
    : ImagerException("The box reported an error.", "Press Try again; Show details has the box's message.")
{
    public string BoxError { get; } = boxError;
}
