using PortalBoxImager.Core.Deploy;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Runs;

/// <summary>
/// One run's state, shared by its steps: the options and services, the log, the box connection,
/// and what the steps have found out so far. It outlives a failed step, so Try again starts from
/// what the earlier steps left here.
/// </summary>
public sealed class RunContext(RunOptions options, Services services, RunLog log, IProgress<StepProgress> progress)
{
    public RunOptions Options { get; } = options;

    public Services Services { get; } = services;

    public RunLog Log { get; } = log;

    public IProgress<StepProgress> Progress { get; } = progress;

    public BoxSession Session { get; } = new(services, log, options.Port);

    /// <summary>Whether the box ends in dev mode; starts as <see cref="RunOptions.DevMode"/>.</summary>
    public bool KeepDevMode { get; set; } = options.DevMode;

    public ReleaseFiles? Release { get; set; }

    /// <summary>The box as last read (after the app load).</summary>
    public BoxInfo? Box { get; set; }

    /// <summary>The WiFi MAC as the server stores it.</summary>
    public string? Mac { get; set; }

    public StartupReport? Startup { get; set; }

    /// <summary>The app version the box ended on (an update during the startup check can move it on).</summary>
    public string? FinalVersion { get; set; }
}
