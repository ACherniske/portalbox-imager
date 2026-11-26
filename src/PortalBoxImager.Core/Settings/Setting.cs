namespace PortalBoxImager.Core.Settings;

/// <summary>One top-level <c>NAME = value</c> line of a settings file.</summary>
/// <param name="Name">The upper-case name.</param>
/// <param name="Kind">What the value is.</param>
/// <param name="Default">The value in the file; null for <see cref="SettingKind.None"/> and <see cref="SettingKind.ReadOnly"/>.</param>
/// <param name="IsConst">True when the value is wrapped in <c>const(...)</c>.</param>
/// <param name="Comment">The trailing <c># ...</c> text without the hash, or null.</param>
public sealed record Setting(string Name, SettingKind Kind, SettingValue? Default, bool IsConst, string? Comment);
