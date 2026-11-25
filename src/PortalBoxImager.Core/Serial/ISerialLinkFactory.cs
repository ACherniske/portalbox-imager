namespace PortalBoxImager.Core.Serial;

/// <summary>Opens serial links; throws <see cref="PortBusyException"/> when another program has the port.</summary>
public interface ISerialLinkFactory
{
    ISerialLink Open(string portName);
}
