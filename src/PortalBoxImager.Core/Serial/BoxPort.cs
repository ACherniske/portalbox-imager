namespace PortalBoxImager.Core.Serial;

/// <summary>
/// A serial port that may be a box: its COM name, the USB bridge's VID and PID (upper-case hex),
/// the USB serial number (null when Windows made up the instance ID, as for chips without one),
/// and the name Windows shows without the "(COMn)" suffix.
/// </summary>
public sealed record BoxPort(string PortName, string Vid, string Pid, string? SerialNumber, string Description);
