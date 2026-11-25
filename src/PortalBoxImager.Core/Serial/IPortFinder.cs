namespace PortalBoxImager.Core.Serial;

/// <summary>Finds the serial ports a box can be on.</summary>
public interface IPortFinder
{
    /// <summary>The ports on a UART bridge the Imager accepts, in COM number order.</summary>
    IReadOnlyList<BoxPort> List();

    /// <summary>The port <paramref name="previous"/>'s board is on now (after a reset), or null.</summary>
    BoxPort? Find(BoxPort previous);

    /// <summary>
    /// True after the last <see cref="List"/> or <see cref="Find"/> saw no accepted port but an
    /// Espressif native USB one: the Box list then asks for the cable to move to the UART connector.
    /// </summary>
    bool NativeUsbOnly { get; }
}
