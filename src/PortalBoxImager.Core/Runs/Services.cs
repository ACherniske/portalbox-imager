using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Core.Runs;

/// <summary>
/// What steps reach the outside world through. <see cref="Time"/> is the one clock for every wait
/// (REPL replies, the boot watch, pauses between tries), so tests can run them instantly.
/// </summary>
public sealed record Services(
    ReleaseCatalog Catalog,
    IFlasher Flasher,
    ISerialLinkFactory Links,
    IPortFinder Ports,
    AppPaths Paths,
    IPersonPrompt Prompt,
    TimeProvider Time);
