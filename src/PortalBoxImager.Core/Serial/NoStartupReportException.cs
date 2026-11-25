namespace PortalBoxImager.Core.Serial;

/// <summary>The box booted but never printed its server startup report.</summary>
public sealed class NoStartupReportException()
    : ImagerException("The box started but did not report to the server.", "Check the WiFi settings; Show details has the box's last lines.");
