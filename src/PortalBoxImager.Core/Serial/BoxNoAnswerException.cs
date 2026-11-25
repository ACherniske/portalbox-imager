namespace PortalBoxImager.Core.Serial;

/// <summary>A command was sent but the box did not finish answering in time (hung or restarted).</summary>
public sealed class BoxNoAnswerException()
    : ImagerException("The box stopped answering the installer.", "Press Try again; Show details has the box's last output.");
