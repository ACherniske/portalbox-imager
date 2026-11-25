using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>One board on one port; <see cref="Present"/> false is a board that is unplugged.</summary>
public sealed class FakePortFinder(BoxPort port) : IPortFinder
{
    public BoxPort Port { get; set; } = port;

    public bool Present { get; set; } = true;

    public int Finds { get; private set; }

    public bool NativeUsbOnly => false;

    public IReadOnlyList<BoxPort> List() => Present ? [Port] : [];

    public BoxPort? Find(BoxPort previous)
    {
        Finds++;
        return Present ? Port : null;
    }
}
