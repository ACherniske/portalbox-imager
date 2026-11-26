using System.ComponentModel;
using System.Text.RegularExpressions;
using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Core.Wifi;

/// <summary>
/// Reads this PC's WiFi with <c>netsh wlan show interfaces</c>, and for enterprise networks
/// <c>netsh wlan show profile</c> to tell PEAP from EAP-TTLS. netsh prints English labels on
/// English Windows only; other languages end in "Couldn't read this PC's WiFi".
/// </summary>
public sealed partial class NetshWifi(IProcessRunner runner) : IPcWifi
{
    private static readonly string Netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");

    public async Task<PcWifiReading> ReadAsync(CancellationToken ct)
    {
        var (exit, lines) = await RunAsync(["wlan", "show", "interfaces"], ct).ConfigureAwait(false);
        if (lines.Any(l => l.Contains("location permission", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ImagerException(
                "Windows only shares WiFi details with apps when location services are on.",
                "Turn on Settings > Privacy & security > Location, then try again, or type the network name.");
        }

        var interfaces = Blocks(lines);
        if (exit != 0 || interfaces.Count == 0 || !interfaces.All(i => i.ContainsKey("State")))
            throw CouldNotRead();

        var connected = interfaces.FirstOrDefault(i => i["State"] == "connected" && i.ContainsKey("SSID"))
            ?? throw new ImagerException(
                "This PC isn't connected to WiFi.",
                "Connect it to the network the boxes will use, or type the network name.");

        var ssid = connected["SSID"];
        var auth = connected.GetValueOrDefault("Authentication", "").Trim();
        WifiSecurity? security = null;
        string? note = null;
        if (auth.StartsWith("WPA2-Personal", StringComparison.Ordinal))
            security = WifiSecurity.Wpa2Personal;
        else if (auth.StartsWith("WPA3-Personal", StringComparison.Ordinal))
            security = WifiSecurity.Wpa3Personal;
        else if (auth.StartsWith("WPA2-Enterprise", StringComparison.Ordinal) || auth.StartsWith("WPA3-Enterprise", StringComparison.Ordinal))
            (security, note) = await EapAsync(connected.GetValueOrDefault("Profile", ssid), ct).ConfigureAwait(false);
        else if (auth == "Open")
            note = "This PC's network is open; a box needs WPA2 or WPA3. Pick the security yourself.";
        else
            note = $"This PC's network uses {auth}, which a box cannot use. Pick the security yourself.";

        var band = connected.GetValueOrDefault("Band", "").Trim();
        if (band.Length > 0 && !band.StartsWith("2.4", StringComparison.Ordinal))
        {
            var bandNote = $"This PC is on {band}; a box uses 2.4 GHz only, so check the network runs on 2.4 GHz too.";
            note = note is null ? bandNote : $"{note} {bandNote}";
        }

        // netsh writes in the console's code page, not UTF-8: past plain ASCII the name may be wrong.
        if (ssid.Any(c => c > '~'))
        {
            const string nameNote = "Check the network name: Windows can garble letters like é when it shares them.";
            note = note is null ? nameNote : $"{nameNote} {note}";
        }

        return new PcWifiReading(ssid, security, note);
    }

    private async Task<(WifiSecurity?, string?)> EapAsync(string profile, CancellationToken ct)
    {
        var (exit, lines) = await RunAsync(["wlan", "show", "profile", $"name={profile}"], ct).ConfigureAwait(false);
        var eap = exit == 0
            ? Blocks(lines).Select(b => b.GetValueOrDefault("EAP type")).FirstOrDefault(v => v is not null)?.Trim()
            : null;
        return eap switch
        {
            null => (null, "Couldn't tell whether this PC uses PEAP or EAP-TTLS. Pick the security yourself."),
            _ when eap.Contains("PEAP", StringComparison.Ordinal) => (WifiSecurity.Peap, null),
            _ when eap.Contains("TTLS", StringComparison.Ordinal) => (WifiSecurity.Ttls, null),
            _ => (null, $"This PC signs in with {eap}; a box can use PEAP or EAP-TTLS only."),
        };
    }

    private async Task<(int Exit, List<string> Lines)> RunAsync(string[] args, CancellationToken ct)
    {
        var lines = new List<string>();
        try
        {
            var exit = await runner.RunAsync(Netsh, args, lines.Add, ct).ConfigureAwait(false);
            return (exit, lines);
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            throw CouldNotRead(e);
        }
    }

    private static ImagerException CouldNotRead(Exception? inner = null) =>
        new("Couldn't read this PC's WiFi.", "Type the network name and pick the security yourself.", inner);

    /// <summary>
    /// <c>Label : value</c> lines grouped into one dictionary per interface; a <c>Name</c> line starts
    /// the next one. Lines before the first <c>Name</c> form their own block (a profile's settings).
    /// </summary>
    private static List<Dictionary<string, string>> Blocks(IEnumerable<string> lines)
    {
        var blocks = new List<Dictionary<string, string>>();
        Dictionary<string, string>? current = null;
        foreach (var line in lines)
        {
            var m = Field().Match(line);
            if (!m.Success)
                continue;
            var key = m.Groups["k"].Value;
            if (current is null || key == "Name")
                blocks.Add(current = new Dictionary<string, string>(StringComparer.Ordinal));
            current.TryAdd(key, m.Groups["v"].Value);
        }

        return blocks;
    }

    [GeneratedRegex(@"\A\s+(?<k>[^:]+?)\s*: (?<v>.*)\z")]
    private static partial Regex Field();
}
