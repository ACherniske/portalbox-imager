using System.Management;
using System.Runtime.InteropServices;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Tests.Serial;

public class PortFinderTests
{
    private const string Cp210xId = @"USB\VID_10C4&PID_EA60\0123456789ABCDEF0123456789ABCDEF";
    private const string Cp210xName = "Silicon Labs CP210x USB to UART Bridge (COM16)";
    private const string NativeId = @"USB\VID_303A&PID_4001&MI_00\6&12E9CC59&0&0000";

    private static readonly PnpDevice Cp210x = new(Cp210xId, Cp210xName);
    private static readonly PnpDevice Ch340 = new(@"USB\VID_1A86&PID_7523\5&2E8F1A3&0&3", "USB-SERIAL CH340 (COM5)");
    private static readonly PnpDevice Native = new(NativeId, "USB Serial Device (COM9)");
    private static readonly PnpDevice Builtin = new(@"ACPI\PNP0501\1", "Communications Port (COM1)");

    private static BoxPort Port(string name, string? serial, string vid = "10C4", string pid = "EA60") =>
        new(name, vid, pid, serial, "bridge");

    // ---- ParseDevice ----

    [Fact]
    public void ParseDevice_UsbBridge()
    {
        var port = PortFinder.ParseDevice(Cp210x);
        Assert.Equal(
            new BoxPort("COM16", "10C4", "EA60", "0123456789ABCDEF0123456789ABCDEF", "Silicon Labs CP210x USB to UART Bridge"),
            port);
    }

    [Fact]
    public void ParseDevice_WindowsMadeUpInstanceId_HasNoSerial()
    {
        var port = PortFinder.ParseDevice(Ch340);
        Assert.Equal(new BoxPort("COM5", "1A86", "7523", null, "USB-SERIAL CH340"), port);
    }

    [Fact]
    public void ParseDevice_InterfaceSuffix_StillReadsVidPid()
    {
        var port = PortFinder.ParseDevice(Native);
        Assert.Equal(new BoxPort("COM9", "303A", "4001", null, "USB Serial Device"), port);
    }

    [Fact]
    public void ParseDevice_LowerCaseHex_IsUpperCased()
    {
        var port = PortFinder.ParseDevice(new PnpDevice(@"usb\vid_10c4&pid_ea60\0001", "CP2102 (COM3)"));
        Assert.Equal(new BoxPort("COM3", "10C4", "EA60", "0001", "CP2102"), port);
    }

    [Theory]
    [InlineData(@"ACPI\PNP0501\1", "Communications Port (COM1)")]          // not USB
    [InlineData(@"FTDIBUS\VID_0403+PID_6001+A1\0000", "USB Serial Port (COM4)")] // not the USB bus
    [InlineData(@"ROOT\USB\VID_10C4&PID_EA60\0001", "Virtual bridge (COM8)")]  // USB only as a sub-path
    [InlineData(Cp210xId, "Silicon Labs CP210x USB to UART Bridge")]        // no COM port in the name
    [InlineData(Cp210xId, "Silicon Labs (COM16) bridge")]                   // COM port not at the end
    [InlineData(@"USB\VID_10C4&PID_EA60", Cp210xName)]                      // no instance part
    public void ParseDevice_NotABoxPort_ReturnsNull(string id, string name) =>
        Assert.Null(PortFinder.ParseDevice(new PnpDevice(id, name)));

    // ---- List ----

    [Fact]
    public void List_KeepsUartBridgesOnly_InComNumberOrder()
    {
        var finder = new PortFinder(() => [Cp210x, Native, Builtin, Ch340]);

        var ports = finder.List();

        Assert.Equal(["COM5", "COM16"], ports.Select(p => p.PortName));
        Assert.False(finder.NativeUsbOnly);
    }

    [Fact]
    public void Filter_NativeUsbOnly_FlagsMoveCable()
    {
        IPortFinder finder = new PortFinder(() => [Native, Builtin]);   // what the Box list sees

        Assert.Empty(finder.List());
        Assert.True(finder.NativeUsbOnly);
    }

    [Fact]
    public void List_NativeAndBridge_NotNativeOnly()
    {
        var finder = new PortFinder(() => [Native, Cp210x]);

        Assert.Single(finder.List());
        Assert.False(finder.NativeUsbOnly);
    }

    [Fact]
    public void List_NothingPlugged_NotNativeOnly()
    {
        var finder = new PortFinder(() => [Builtin]);

        Assert.Empty(finder.List());
        Assert.False(finder.NativeUsbOnly);
    }

    [Fact]
    public void List_CableMoved_ClearsNativeOnly()
    {
        IReadOnlyList<PnpDevice> now = [Native];
        var finder = new PortFinder(() => now);
        finder.List();

        now = [Cp210x];
        finder.List();

        Assert.False(finder.NativeUsbOnly);
    }

    public static TheoryData<Exception> WmiFailures => new()
    {
        new COMException("RPC server unavailable"),
        new ManagementException(),
        new UnauthorizedAccessException(),
    };

    [Theory]
    [MemberData(nameof(WmiFailures))]
    public void List_WindowsCannotList_IsImagerException(Exception failure)
    {
        var finder = new PortFinder(() => throw failure);

        var e = Assert.Throws<ImagerException>(finder.List);

        Assert.Equal("Windows could not list the serial ports.", e.Message);
        Assert.Same(failure, e.InnerException);
    }

    // ---- Match / Find ----

    [Fact]
    public void Match_PrefersSerialNumber_WhenPortRenamed()
    {
        var now = new[] { Port("COM16", "B"), Port("COM17", "A") };
        Assert.Equal("COM17", PortFinder.Match(now, Port("COM16", "A"))?.PortName);
    }

    [Fact]
    public void Match_SerialNumber_BeatsPortName()
    {
        // Board A moved to COM17; a board without a serial number took COM16.
        var now = new[] { Port("COM16", null), Port("COM17", "A") };
        Assert.Equal("COM17", PortFinder.Match(now, Port("COM16", "A"))?.PortName);
    }

    [Fact]
    public void Match_SerialNumber_NeedsSameChip()
    {
        var now = new[] { Port("COM17", "A", vid: "1A86", pid: "55D3") };
        Assert.Null(PortFinder.Match(now, Port("COM16", "A")));
    }

    [Fact]
    public void Match_NoSerial_SamePortName()
    {
        var now = new[] { Port("COM6", null, "1A86", "7523"), Port("COM5", null, "1A86", "7523") };
        Assert.Equal("COM5", PortFinder.Match(now, Port("COM5", null, "1A86", "7523"))?.PortName);
    }

    [Fact]
    public void Match_SamePortName_OtherSerial_IsAnotherBoard()
    {
        var now = new[] { Port("COM16", "B") };
        Assert.Null(PortFinder.Match(now, Port("COM16", "A")));
    }

    [Fact]
    public void Match_SamePortName_OtherChip_IsAnotherBoard()
    {
        var now = new[] { Port("COM5", null, "10C4", "7523") };
        Assert.Null(PortFinder.Match(now, Port("COM5", null, "1A86", "7523")));
    }

    [Fact]
    public void Match_SamePortName_OtherPid_IsAnotherBoard()
    {
        var now = new[] { Port("COM5", null, "1A86", "55D3") };
        Assert.Null(PortFinder.Match(now, Port("COM5", null, "1A86", "7523")));
    }

    [Fact]
    public void Match_NoSerial_Renamed_SingleRemainingPort()
    {
        var now = new[] { Port("COM7", null, "1A86", "7523") };
        Assert.Equal("COM7", PortFinder.Match(now, Port("COM5", null, "1A86", "7523"))?.PortName);
    }

    [Fact]
    public void Match_TwoNewPorts_NoSerial_ReturnsNull()
    {
        var now = new[] { Port("COM6", null, "1A86", "7523"), Port("COM7", null, "1A86", "7523") };
        Assert.Null(PortFinder.Match(now, Port("COM5", null, "1A86", "7523")));
    }

    [Fact]
    public void Match_SingleRemaining_SkipsBoardsRuledOut()
    {
        var now = new[] { Port("COM17", "B"), Port("COM18", null), Port("COM19", null, "1A86", "7523") };
        Assert.Equal("COM18", PortFinder.Match(now, Port("COM16", "A"))?.PortName);
    }

    [Fact]
    public void Match_OnlyAnotherBoard_ReturnsNull()
    {
        var now = new[] { Port("COM17", "B") };
        Assert.Null(PortFinder.Match(now, Port("COM16", "A")));
    }

    [Fact]
    public void Match_NothingPlugged_ReturnsNull() =>
        Assert.Null(PortFinder.Match([], Port("COM16", "A")));

    [Fact]
    public void Find_UsesTheCurrentList()
    {
        var finder = new PortFinder(() => [new PnpDevice(Cp210xId, "Silicon Labs CP210x USB to UART Bridge (COM17)"), Ch340]);
        var before = PortFinder.ParseDevice(Cp210x)!;

        Assert.Equal("COM17", finder.Find(before)?.PortName);
    }
}
