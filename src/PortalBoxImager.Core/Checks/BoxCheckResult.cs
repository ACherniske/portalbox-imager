using PortalBoxImager.Core.Deploy;

namespace PortalBoxImager.Core.Checks;

/// <summary>
/// What Check Box read from a box. <see cref="PinsPy"/> and <see cref="SettingsPy"/> are UTF-8 text;
/// the two logs are the files' bytes, unchanged, for Save Box Log. Null is a file the box doesn't have.
/// </summary>
public sealed record BoxCheckResult(
    string Mac,
    BoxInfo Box,
    BoxLocation Location,
    string? PinsPy,
    string? SettingsPy,
    byte[]? EventsLog,
    byte[]? EventsLogOld);
