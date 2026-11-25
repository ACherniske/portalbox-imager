using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PortalBoxImager.Core.Serial;

/// <summary>
/// Finds boxes on the USB-to-UART bridge of an ESP32 board: CP210x (VID <c>10C4</c>) or CH34x
/// (VID <c>1A86</c>). Espressif's native USB port (VID <c>303A</c>) is not accepted in v1; when it is
/// the only one there, <see cref="NativeUsbOnly"/> tells the Box list to ask for the cable to move.
/// </summary>
public sealed partial class PortFinder(Func<IReadOnlyList<PnpDevice>> devices) : IPortFinder
{
    public const string NativeUsbVid = "303A";

    private static readonly string[] AcceptedVids = ["10C4", "1A86"];

    /// <summary>Reads the ports Windows has right now, through WMI.</summary>
    public PortFinder() : this(QueryWmi) { }

    /// <summary>True after <see cref="List"/> found no accepted port but an Espressif native USB one.</summary>
    public bool NativeUsbOnly { get; private set; }

    public IReadOnlyList<BoxPort> List()
    {
        IReadOnlyList<PnpDevice> found;
        try
        {
            found = devices();
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException)
        {
            throw new ImagerException(
                "Windows could not list the serial ports.",
                "Press Refresh. If it keeps failing, restart the PC.",
                e);
        }

        var ports = found.Select(ParseDevice).OfType<BoxPort>().ToList();
        var accepted = ports
            .Where(p => AcceptedVids.Contains(p.Vid))
            .OrderBy(p => int.Parse(p.PortName.AsSpan(3)))
            .ToList();
        NativeUsbOnly = accepted.Count == 0 && ports.Any(p => p.Vid == NativeUsbVid);
        return accepted.AsReadOnly();
    }

    public BoxPort? Find(BoxPort previous) => Match(List(), previous);

    /// <summary>
    /// Reads one WMI device: <c>DeviceID</c> must be <c>USB\VID_hhhh&amp;PID_hhhh[&amp;...]\instance</c>
    /// and <c>Name</c> must end in <c>(COMn)</c>; anything else is not a box port. An instance with
    /// <c>&amp;</c> in it was made up by Windows (the chip has no serial number), so it is not kept.
    /// </summary>
    public static BoxPort? ParseDevice(PnpDevice device)
    {
        var id = DeviceIdPattern().Match(device.DeviceId);
        var name = NamePattern().Match(device.Name);
        if (!id.Success || !name.Success)
            return null;

        var instance = id.Groups["instance"].Value;
        return new BoxPort(
            name.Groups["port"].Value.ToUpperInvariant(),
            id.Groups["vid"].Value.ToUpperInvariant(),
            id.Groups["pid"].Value.ToUpperInvariant(),
            instance.Contains('&') ? null : instance,
            name.Groups["desc"].Value);
    }

    /// <summary>
    /// The port <paramref name="previous"/>'s board is on in <paramref name="now"/>. A port is another
    /// board when its VID/PID differ, or when both serial numbers are known and differ. Tries: the same
    /// serial number; the same port name; the single port left; else null (staff pick by hand).
    /// </summary>
    public static BoxPort? Match(IReadOnlyList<BoxPort> now, BoxPort previous)
    {
        var candidates = now.Where(p => !IsAnotherBoard(p, previous)).ToList();

        if (previous.SerialNumber is not null
            && candidates.FirstOrDefault(p => p.SerialNumber == previous.SerialNumber) is { } sameSerial)
            return sameSerial;

        if (candidates.FirstOrDefault(p => p.PortName == previous.PortName) is { } sameName)
            return sameName;

        return candidates.Count == 1 ? candidates[0] : null;
    }

    private static bool IsAnotherBoard(BoxPort port, BoxPort previous) =>
        port.Vid != previous.Vid
        || port.Pid != previous.Pid
        || (port.SerialNumber is not null && previous.SerialNumber is not null
            && port.SerialNumber != previous.SerialNumber);

    private static IReadOnlyList<PnpDevice> QueryWmi()
    {
        using var searcher = new ManagementObjectSearcher(
            "SELECT DeviceID, Name FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");
        using var results = searcher.Get();
        var list = new List<PnpDevice>();
        foreach (var o in results)
        {
            using (o)
            {
                if (o["DeviceID"] is string id && o["Name"] is string name)
                    list.Add(new PnpDevice(id, name));
            }
        }
        return list;
    }

    [GeneratedRegex(@"^USB\\VID_(?<vid>[0-9A-F]{4})&PID_(?<pid>[0-9A-F]{4})(?:&[^\\]*)?\\(?<instance>[^\\]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceIdPattern();

    [GeneratedRegex(@"^(?<desc>.*?)\s*\((?<port>COM\d+)\)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}
