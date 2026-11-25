namespace PortalBoxImager.Core.Serial;

/// <summary>
/// One Windows Plug and Play device with a COM port, as WMI <c>Win32_PnPEntity</c> reports it:
/// <c>DeviceID</c> like <c>USB\VID_10C4&amp;PID_EA60\0001</c>, <c>Name</c> like <c>... (COM16)</c>.
/// </summary>
public sealed record PnpDevice(string DeviceId, string Name);
