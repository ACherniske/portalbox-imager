using PortalBoxImager.Core.Server;
using PortalBoxImager.Core.Wifi;

namespace PortalBoxImager.ViewModels;

/// <summary>
/// What the site editor reaches outside the app with: the Test button's server check
/// (<see cref="ServerCheck.CheckAsync"/> in the app) and "Use this PC's WiFi".
/// </summary>
public sealed record EditorServices(
    Func<string, CancellationToken, Task<(ServerCheckResult Result, string Detail)>> CheckServer,
    IPcWifi PcWifi);
