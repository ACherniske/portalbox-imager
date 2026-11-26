using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>One board on one port; <see cref="Present"/> false is a board that is unplugged.</summary>
public sealed class FakePortFinder(BoxPort port) : IPortFinder
{
    public BoxPort Port { get; set; } = port;

    public bool Present { get; set; } = true;

    public int Finds { get; private set; }

    public bool NativeUsbOnly { get; set; }

    /// <summary>Other boards listed after <see cref="Port"/>.</summary>
    public List<BoxPort> Others { get; } = [];

    public IReadOnlyList<BoxPort> List() => Present ? [Port, .. Others] : [.. Others];

    public BoxPort? Find(BoxPort previous)
    {
        Finds++;
        return Present ? Port : null;
    }
}
