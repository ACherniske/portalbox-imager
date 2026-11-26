namespace PortalBoxImager.Core.Settings;

/// <summary>The rewritten file and the overrides that could not be applied.</summary>
/// <param name="Text">The file with every applicable override written in.</param>
/// <param name="Skipped">Override names not in the file, or whose value does not fit the setting's kind, in ordinal order.</param>
public sealed record ApplyResult(string Text, IReadOnlyList<string> Skipped);
