using System.ComponentModel;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Wifi;
using PortalBoxImager.Tests.Fakes;

namespace PortalBoxImager.Tests.Wifi;

public sealed class NetshWifiTests
{
    private static readonly string Netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");

    private static string[] Interfaces(string auth, string ssid = "ExampleNet", string band = "2.4 GHz", string state = "connected") =>
    [
        "There is 1 interface on the system:",
        "    Name                   : Wi-Fi",
        "    Description            : Example Wireless Adapter",
        "    GUID                   : 00000000-0000-0000-0000-000000000000",
        "    Physical address       : 00:11:22:33:44:55",
        "    Interface type         : Primary",
        $"    State                  : {state}",
        $"    SSID                   : {ssid}",
        "    AP BSSID               : aa:bb:cc:dd:ee:ff",
        $"    Band                   : {band}",
        "    Channel                : 6",
        "    Network type           : Infrastructure",
        "    Radio type             : 802.11ax",
        $"    Authentication         : {auth}",
        "    Cipher                 : CCMP",
        "    Connection mode        : Auto Connect",
        "    Signal                 : 90%",
        $"    Profile                : {ssid} profile",
        "    Hosted network status  : Not available",
    ];

    private static string[] Profile(string eap) =>
    [
        "Profile ExampleNet-Secure profile on interface Wi-Fi:",
        "=======================================================================",
        "Security settings",
        "-----------------",
        "    Authentication         : WPA2-Enterprise",
        "    Cipher                 : CCMP",
        "    Security key           : Absent",
        "    802.1X                 : Enabled",
        $"    EAP type               : {eap}",
        "    802.1X auth credential : User credential",
    ];

    private static async Task<PcWifiReading> Read(FakeProcessRunner runner) =>
        await new NetshWifi(runner).ReadAsync(TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("WPA2-Personal", WifiSecurity.Wpa2Personal)]
    [InlineData("WPA3-Personal  (H2E)", WifiSecurity.Wpa3Personal)]
    [InlineData("WPA3-Personal", WifiSecurity.Wpa3Personal)]
    public async Task Personal_GivesNameAndSecurity(string auth, WifiSecurity security)
    {
        var runner = new FakeProcessRunner().Then(0, Interfaces(auth));

        var reading = await Read(runner);

        Assert.Equal(new PcWifiReading("ExampleNet", security, null), reading);
        var call = Assert.Single(runner.Calls);
        Assert.Equal(Netsh, call.Exe);
        Assert.Equal(["wlan", "show", "interfaces"], call.Args);
    }

    [Theory]
    [InlineData("Microsoft: Protected EAP (PEAP)", WifiSecurity.Peap)]
    [InlineData("Microsoft: EAP-TTLS", WifiSecurity.Ttls)]
    public async Task Enterprise_ReadsTheEapTypeFromTheProfile(string eap, WifiSecurity security)
    {
        var runner = new FakeProcessRunner()
            .Then(0, Interfaces("WPA2-Enterprise", ssid: "ExampleNet-Secure"))
            .Then(0, Profile(eap));

        var reading = await Read(runner);

        Assert.Equal(new PcWifiReading("ExampleNet-Secure", security, null), reading);
        Assert.Equal(["wlan", "show", "profile", "name=ExampleNet-Secure profile"], runner.Calls[1].Args);
    }

    [Fact]
    public async Task Enterprise_OtherEapType_NameOnlyWithANote()
    {
        var runner = new FakeProcessRunner()
            .Then(0, Interfaces("WPA2-Enterprise"))
            .Then(0, Profile("Microsoft: Smart Card or other certificate"));

        var reading = await Read(runner);

        Assert.Equal(
            new PcWifiReading("ExampleNet", null, "This PC signs in with Microsoft: Smart Card or other certificate; a box can use PEAP or EAP-TTLS only."),
            reading);
    }

    [Fact]
    public async Task Open_NameOnlyWithANote()
    {
        var reading = await Read(new FakeProcessRunner().Then(0, Interfaces("Open")));

        Assert.Equal(new PcWifiReading("ExampleNet", null, "This PC's network is open; a box needs WPA2 or WPA3. Pick the security yourself."), reading);
    }

    [Fact]
    public async Task OtherSecurity_NameOnlyWithANote()
    {
        var reading = await Read(new FakeProcessRunner().Then(0, Interfaces("WPA-Personal")));

        Assert.Equal(new PcWifiReading("ExampleNet", null, "This PC's network uses WPA-Personal, which a box cannot use. Pick the security yourself."), reading);
    }

    [Theory]
    [InlineData("5 GHz")]
    [InlineData("6 GHz")]
    public async Task NotOn24Ghz_AddsABandNote(string band)
    {
        var reading = await Read(new FakeProcessRunner().Then(0, Interfaces("WPA2-Personal", band: band)));

        Assert.Equal(
            new PcWifiReading("ExampleNet", WifiSecurity.Wpa2Personal, $"This PC is on {band}; a box uses 2.4 GHz only, so check the network runs on 2.4 GHz too."),
            reading);
    }

    // netsh prints in the console's code page, so a name like "Café" can arrive garbled.
    [Theory]
    [InlineData("Caf�")]
    [InlineData("Café")]
    [InlineData("Caf‚")]
    public async Task NameBeyondPlainAscii_AddsACheckNote(string ssid)
    {
        var reading = await Read(new FakeProcessRunner().Then(0, Interfaces("WPA2-Personal", ssid: ssid)));

        Assert.Equal(
            new PcWifiReading(ssid, WifiSecurity.Wpa2Personal, "Check the network name: Windows can garble letters like é when it shares them."),
            reading);
    }

    [Fact]
    public async Task NameBeyondPlainAscii_NoteComesFirst()
    {
        var reading = await Read(new FakeProcessRunner().Then(0, Interfaces("WPA2-Personal", ssid: "Café", band: "5 GHz")));

        Assert.Equal(
            "Check the network name: Windows can garble letters like é when it shares them. This PC is on 5 GHz; a box uses 2.4 GHz only, so check the network runs on 2.4 GHz too.",
            reading.Note);
    }

    [Fact]
    public async Task TwoInterfaces_TakesTheConnectedOne()
    {
        string[] lines =
        [
            "There are 2 interfaces on the system:",
            "    Name                   : Wi-Fi 2",
            "    State                  : disconnected",
            "    Radio status           : Hardware On",
            "",
            .. Interfaces("WPA2-Personal", ssid: "Second"),
        ];

        var reading = await Read(new FakeProcessRunner().Then(0, lines));

        Assert.Equal("Second", reading.Ssid);
    }

    [Fact]
    public async Task NotConnected_Throws()
    {
        var runner = new FakeProcessRunner().Then(0, Interfaces("WPA2-Personal", state: "disconnected"));

        var e = await Assert.ThrowsAsync<ImagerException>(() => Read(runner));

        Assert.Equal("This PC isn't connected to WiFi.", e.Message);
        Assert.Equal("Connect it to the network the boxes will use, or type the network name.", e.NextAction);
    }

    [Fact]
    public async Task LocationOff_SaysHowToTurnItOn()
    {
        var runner = new FakeProcessRunner().Then(1,
        [
            "Network shell commands need location permission to access WLAN information. Turn on Location services on the Location page in Privacy & security settings.",
        ]);

        var e = await Assert.ThrowsAsync<ImagerException>(() => Read(runner));

        Assert.Equal("Windows only shares WiFi details with apps when location services are on.", e.Message);
        Assert.Equal("Turn on Settings > Privacy & security > Location, then try again, or type the network name.", e.NextAction);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public async Task FailedOrUnknownOutput_Throws(int exit)
    {
        var runner = new FakeProcessRunner().Then(exit, ["    Nom                    : Wi-Fi", "    État                   : connecté"]);

        var e = await Assert.ThrowsAsync<ImagerException>(() => Read(runner));

        Assert.Equal("Couldn't read this PC's WiFi.", e.Message);
        Assert.Equal("Type the network name and pick the security yourself.", e.NextAction);
    }

    [Fact]
    public async Task NetshMissing_Throws()
    {
        var runner = new FakeProcessRunner().ThenThrow(new Win32Exception(2));

        var e = await Assert.ThrowsAsync<ImagerException>(() => Read(runner));

        Assert.Equal("Couldn't read this PC's WiFi.", e.Message);
    }
}
