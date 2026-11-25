using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Runs;

/// <summary>
/// What staff chose for one run. A new-box run ignores the four update ticks (<see cref="LoadApp"/>,
/// <see cref="ReplaceSite"/>, <see cref="ReplaceHardware"/>, <see cref="ReinstallFirmware"/>);
/// <see cref="DevMode"/> is the state the box ends in.
/// </summary>
public sealed record RunOptions(
    RunMode Mode,
    RepoRef Repo,
    string Tag,
    SiteProfile Site,
    HardwareProfile? Hardware,
    BoxPort Port,
    bool Erase,
    bool LoadApp,
    bool ReplaceSite,
    bool ReplaceHardware,
    bool ReinstallFirmware,
    bool DevMode);
