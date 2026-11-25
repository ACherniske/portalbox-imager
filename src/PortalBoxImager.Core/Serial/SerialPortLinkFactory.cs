using System.IO.Ports;

namespace PortalBoxImager.Core.Serial;

/// <summary>
/// Opens a real COM port for a box: 115200 8N1, no handshake, DTR and RTS low so opening neither
/// resets the board nor holds it in the bootloader.
/// </summary>
public sealed class SerialPortLinkFactory : ISerialLinkFactory
{
    public ISerialLink Open(string portName)
    {
        var port = new SerialPort(portName, SerialPortLink.BaudRate)
        {
            Handshake = Handshake.None,
            DtrEnable = false,
            RtsEnable = false,
            ReadTimeout = 1000,
            WriteTimeout = 5000,
            ReadBufferSize = 65536,
        };
        try
        {
            port.Open();
            return new SerialPortLink(port);
        }
        catch (Exception e)
        {
            port.Dispose();
            if (SerialPortLink.MapOpenError(e, portName) is { } mapped)
                throw mapped;
            throw;
        }
    }
}
