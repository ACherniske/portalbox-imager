namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// Where the tool keeps its files. <see cref="Roaming"/> holds what a user creates (sites,
/// hardware builds); <see cref="Local"/> holds what can be fetched again (releases, tools) and logs.
/// </summary>
public sealed record AppPaths(string Roaming, string Local)
{
    /// <summary><c>%APPDATA%\PortalBoxImager</c> and <c>%LOCALAPPDATA%\PortalBoxImager</c>.</summary>
    public static AppPaths Default => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PortalBoxImager"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PortalBoxImager"));

    public string Sites => Path.Combine(Roaming, "sites");

    public string Hardware => Path.Combine(Roaming, "hardware");

    public string Releases => Path.Combine(Local, "releases");

    public string Logs => Path.Combine(Local, "logs");

    public string Tools => Path.Combine(Local, "tools");
}
