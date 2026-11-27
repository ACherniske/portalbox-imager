using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PortalBoxImager.Core.Bundles;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>
/// An in-memory Portal Box behind <see cref="ISerialLink"/>: MicroPython's friendly and raw REPL,
/// a file table, and the <c>BoxScripts</c> commands (recognised by their shape, not run as Python).
/// A reset boots it; reading while it boots replays the bootloader lines and the startup report,
/// unless a Ctrl-C stops it first. Faults: a corrupted write, a pulled cable, a REPL that does not
/// answer yet. Reads move <see cref="ManualTime"/> as <see cref="ScriptedSerialLink"/> does.
/// </summary>
public sealed partial class FakeBox(ManualTime time) : ISerialLinkFactory
{
    public const string BootLine = "[BOOT] PortalBox bootloader starting...";
    private const byte CtrlA = 0x01, CtrlB = 0x02, CtrlC = 0x03, CtrlD = 0x04;
    private const string Probe = "print(\"REPL\" + \" OK\")";
    private const string DefaultBootPy = "# This file is executed on every boot (including wake-boot from deepsleep)\n";

    private readonly object gate = new();
    private readonly StringBuilder pending = new();

    // LateReply: what the quiet command printed after its reader gave up, and the USB bridge holding it.
    private string? late;
    private readonly StringBuilder bridge = new();
    private readonly List<byte> input = [];
    private readonly Dictionary<string, List<byte>> parts = new(StringComparer.Ordinal);
    private Mode mode = Mode.App;
    private bool formatted = true;
    private bool wifiConnected;

    // The firmware's core/api_mock.py cards that it accepts.
    private static readonly HashSet<string> TestCards = ["23BE9603", "73889103", "C38EC002"];

    private enum Mode { Booting, App, Friendly, Raw }

    public ManualTime Time { get; } = time;

    /// <summary>Device path (no leading <c>/</c>) → contents.</summary>
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Dirs { get; } = new(StringComparer.Ordinal);

    /// <summary><c>sys.implementation._mpy</c>: 6.3 on the bench board.</summary>
    public int MpyRaw { get; set; } = 11014;

    /// <summary>The <see cref="MpyRaw"/> a flash leaves behind, or null for the same as before.</summary>
    public int? MpyRawAfterFlash { get; set; }

    /// <summary>What <c>/ota/state.json</c> records, or null for none.</summary>
    public string? Version { get; set; }

    public string Mac { get; set; } = "001122334455";

    /// <summary>The startup report's text, or null for a box that never reports.</summary>
    public string? StartupText { get; set; } = "not registered";

    /// <summary>Bootloader starts per boot: 2 is an OTA update that restarts the box once.</summary>
    public int BootsPerStart { get; set; } = 1;

    /// <summary>After a boot with more than one start, the version the update left behind.</summary>
    public string? VersionAfterUpdate { get; set; }

    /// <summary>The next completed write of this path ends with its first byte flipped.</summary>
    public string? CorruptOnce { get; set; }

    /// <summary>The write chunk with this number (counting from 1 over the box's life) pulls the cable instead.</summary>
    public int? DisconnectOnChunk { get; set; }

    /// <summary>The cable is pulled when a command containing this text runs, once.</summary>
    public string? DisconnectOn { get; set; }

    /// <summary>Another program has the port: opening it throws <see cref="PortBusyException"/>.</summary>
    public bool Busy { get; set; }

    /// <summary>How many more <c>REPL OK</c> probes go unanswered (a box still formatting its filesystem).</summary>
    public int RefuseRepl { get; set; }

    /// <summary>Set after a flash: the next boot formats the filesystem this many probes long.</summary>
    public int RefuseReplAfterFlash { get; set; }

    /// <summary>Any command containing this text fails with a Python error.</summary>
    public string? FailOn { get; set; }

    /// <summary>The next command containing this text runs but never answers, once: a box stuck in it.</summary>
    public string? QuietOn { get; set; }

    /// <summary>
    /// The quiet command does answer, late: its reply waits in the USB bridge, which neither a close
    /// nor a reset clears, and comes first in a read once the port is opened again or the box reset.
    /// </summary>
    public bool LateReply { get; set; }

    /// <summary>The next read waits for this (or its cancel), once: a box in the middle of a long answer.</summary>
    public TaskCompletionSource? HoldNextRead { get; set; }

    /// <summary>The held read waits for <see cref="HoldNextRead"/> only, ignoring the cancel: a hung port.</summary>
    public bool HoldIgnoresCancel { get; set; }

    // ---- CardScripts: WiFi, the card reader and the server (the api config is the box's own file)

    /// <summary>SetUpWifi joins when the box has a <c>config/wifi_config.json</c>; false: it fails.</summary>
    public bool WifiJoins { get; set; } = true;

    /// <summary>SetUpWifi prints fail, but the WiFi comes up anyway (a join finishing after the box's own retries).</summary>
    public bool WifiJoinsLate { get; set; }

    /// <summary><c>ENABLE_RFID</c> in the box's settings.</summary>
    public bool RfidEnabled { get; set; } = true;

    /// <summary>The reader is on but does not start.</summary>
    public bool ReaderFails { get; set; }

    /// <summary>The UID (upper-case hex, 4 bytes) of the card on the reader, or null for none.</summary>
    public string? CardUid { get; set; }

    /// <summary>What the server answers an activation, or null for no answer.</summary>
    public int? ServerStatus { get; set; } = 200;

    /// <summary>The equipment's time limit in an accepted answer, or null to leave it out.</summary>
    public int? ServerTimeoutMinutes { get; set; } = 60;

    /// <summary>How many deactivate calls fail before one goes through.</summary>
    public int DeactivateFails { get; set; }

    /// <summary>Activations that reached the server.</summary>
    public int Activations { get; private set; }

    /// <summary>Deactivations that reached the server.</summary>
    public int Deactivations { get; private set; }

    internal TaskCompletionSource? TakeHold()
    {
        lock (gate)
        {
            var hold = HoldNextRead;
            HoldNextRead = null;
            return hold;
        }
    }

    public int Chunks { get; private set; }

    public int ClearStateCalls { get; private set; }

    public int Opens { get; private set; }

    public int OpenLinks { get; private set; }

    /// <summary>The managed thread each link was closed on.</summary>
    public List<int> CloseThreads { get; } = [];

    public List<string> OpenedPorts { get; } = [];

    public List<TimeSpan> ResetTimes { get; } = [];

    /// <summary>Raised (under the box's lock) for each command the box has received whole, before it runs.</summary>
    public event Action<string>? CommandReceived;

    /// <summary>Every command the box ran, in order.</summary>
    public List<string> Commands { get; } = [];

    /// <summary>True while the box sits at a MicroPython prompt instead of booting or running its app.</summary>
    public bool AtRepl
    {
        get
        {
            lock (gate)
                return mode is Mode.Friendly or Mode.Raw;
        }
    }

    public bool Has(string path) => Files.ContainsKey(path);

    public string Text(string path) => Encoding.UTF8.GetString(Files[path]);

    public ISerialLink Open(string portName)
    {
        if (Busy)
            throw new PortBusyException(portName, new UnauthorizedAccessException("fake port in use"));
        lock (gate)
        {
            Opens++;
            OpenLinks++;
            OpenedPorts.Add(portName);
            pending.Clear();
            ReleaseLate();
        }

        return new FakeBoxLink(this, portName);
    }

    /// <summary>What esptool's erase-flash does.</summary>
    public void Erase()
    {
        lock (gate)
        {
            Files.Clear();
            Dirs.Clear();
            parts.Clear();
            formatted = false;
        }
    }

    /// <summary>What esptool's write-flash does: new MicroPython, then a hard reset.</summary>
    public void Flash()
    {
        lock (gate)
        {
            RefuseRepl = RefuseReplAfterFlash;
            MpyRaw = MpyRawAfterFlash ?? MpyRaw;
            Boot();
        }
    }

    internal void LinkClosed()
    {
        lock (gate)
        {
            OpenLinks--;
            CloseThreads.Add(Environment.CurrentManagedThreadId);
        }
    }

    internal void Reset()
    {
        lock (gate)
        {
            ResetTimes.Add(Time.Elapsed);
            Boot();
            ReleaseLate();
        }
    }

    private void ReleaseLate()
    {
        bridge.Append(late);
        late = null;
    }

    /// <summary>The cable came out: the box loses power and boots again when it returns.</summary>
    internal void PowerCycle()
    {
        lock (gate)
            Boot();
    }

    internal string Take()
    {
        lock (gate)
        {
            if (mode == Mode.Booting && pending.Length == 0)
                RunApp();
            var s = bridge.ToString() + pending;
            bridge.Clear();
            pending.Clear();
            return s;
        }
    }

    /// <summary>Takes bytes from the wire; throws <see cref="BoxDisconnectedException"/> when the cable is pulled.</summary>
    internal void Receive(ReadOnlySpan<byte> data)
    {
        lock (gate)
        {
            foreach (var b in data)
                ReceiveByte(b);
        }
    }

    private void Boot()
    {
        mode = Mode.Booting;
        wifiConnected = false;
        input.Clear();
        pending.Clear();
        if (!formatted)
        {
            Files["boot.py"] = Encoding.UTF8.GetBytes(DefaultBootPy);
            formatted = true;
        }
    }

    private void RunApp()
    {
        mode = Mode.App;
        for (var i = 0; i < BootsPerStart; i++)
            pending.Append(BootLine).Append("\r\n[BOOT] Loading app\r\n");
        if (BootsPerStart > 1 && VersionAfterUpdate is not null)
            Version = VersionAfterUpdate;
        pending.Append("[APP] Connecting to WiFi\r\n");
        if (StartupText is not null)
            pending.Append("[APP] Server startup report: ").Append(StartupText).Append("\r\n");
    }

    private void ReceiveByte(byte b)
    {
        switch (mode)
        {
            case Mode.Booting or Mode.App:
                if (b == CtrlC)
                {
                    mode = Mode.Friendly;
                    pending.Append("\r\nKeyboardInterrupt\r\n>>> ");
                }

                break;
            case Mode.Friendly:
                Friendly(b);
                break;
            case Mode.Raw:
                Raw(b);
                break;
        }
    }

    private void Friendly(byte b)
    {
        switch (b)
        {
            case CtrlA:
                mode = Mode.Raw;
                input.Clear();
                pending.Append("\r\nraw REPL; CTRL-B to exit\r\n>");
                break;
            case CtrlB:
                input.Clear();
                pending.Append("\r\nMicroPython v1.24.1 on 2024-11-29; Generic ESP32S3 module with ESP32S3\r\n>>> ");
                break;
            case CtrlC:
                input.Clear();
                pending.Append("\r\n>>> ");
                break;
            case (byte)'\r':
                var line = Encoding.UTF8.GetString(input.ToArray());
                input.Clear();
                if (line == Probe && RefuseRepl > 0)
                    RefuseRepl--;
                else if (line == Probe)
                    pending.Append(line).Append("\r\nREPL OK\r\n>>> ");
                else
                    pending.Append(line).Append("\r\n>>> ");
                break;
            default:
                input.Add(b);
                break;
        }
    }

    private void Raw(byte b)
    {
        switch (b)
        {
            case CtrlA:
                input.Clear();
                pending.Append("\r\nraw REPL; CTRL-B to exit\r\n>");
                break;
            case CtrlB:
                mode = Mode.Friendly;
                input.Clear();
                pending.Append("\r\n>>> ");
                break;
            case CtrlC:
                input.Clear();
                break;
            case CtrlD:
                var code = Encoding.UTF8.GetString(input.ToArray());
                input.Clear();
                if (code.Contains("a2b_base64(", StringComparison.Ordinal) && ++Chunks == DisconnectOnChunk)
                {
                    DisconnectOnChunk = null;
                    PowerCycle();
                    throw new BoxDisconnectedException(new IOException("fake cable pulled"));
                }

                if (DisconnectOn is not null && code.Contains(DisconnectOn, StringComparison.Ordinal))
                {
                    DisconnectOn = null;
                    PowerCycle();
                    throw new BoxDisconnectedException(new IOException("fake cable pulled"));
                }

                Commands.Add(code);
                CommandReceived?.Invoke(code);
                if (QuietOn is not null && code.Contains(QuietOn, StringComparison.Ordinal))
                {
                    QuietOn = null;
                    if (LateReply)
                    {
                        var (lateOut, lateErr) = Run(code);
                        late = "OK" + lateOut + '\x04' + lateErr + "\x04>";
                    }

                    break;
                }

                var (stdout, stderr) = Run(code);
                pending.Append("OK").Append(stdout).Append('\x04').Append(stderr).Append("\x04>");
                break;
            default:
                input.Add(b);
                break;
        }
    }

    private (string Out, string Err) Run(string code)
    {
        try
        {
            if (FailOn is not null && code.Contains(FailOn, StringComparison.Ordinal))
                return ("", Error("OSError: [Errno 5] EIO"));
            if (code.Contains("system._connect_wifi(", StringComparison.Ordinal))
                return (SetUpWifi(), "");
            if (code.Contains("detect_card(", StringComparison.Ordinal))
                return (CheckCard(), "");
            if (code.Contains("_walk('/', _out)", StringComparison.Ordinal))
                return (ReadBox(), "");
            if (code.Contains("a2b_base64(", StringComparison.Ordinal))
                return WriteChunk(code);
            if (code.Contains("os.mkdir(p)", StringComparison.Ordinal))
                return MakeDirs(code);
            if (code.Contains("recovery.clear_state()", StringComparison.Ordinal))
            {
                if (!Has("recovery.py"))
                    return ("", Error("ImportError: no module named 'recovery'"));
                ClearStateCalls++;
                return ("", "");
            }

            if (code.Contains("print('@@LOC '", StringComparison.Ordinal))
                return (ReadLocation(), "");
            if (code.Contains("print('@@TEXT +')", StringComparison.Ordinal))
                return (ReadText(Path(ReadPath().Match(code).Groups[1].Value)), "");
            if (code.Contains("network.WLAN(network.STA_IF).config('mac')", StringComparison.Ordinal))
                return ("@@" + Mac + "\r\n", "");
            if (code.Contains("api.mac()", StringComparison.Ordinal))
            {
                // The app's api module imports recovery and config.settings, as on a real box.
                if (!(Has("core/api.py") || Has("core/api.mpy")) || !Has("recovery.py") || !Has("config/settings.py"))
                    return ("", Error("ImportError: no module named 'core.api'"));
                return ("@@" + Mac + "\r\n", "");
            }
            if (code.Contains("ota.create_config(", StringComparison.Ordinal))
                return Store("config/ota_config.json", code);
            if (code.Contains("WiFiConfig()", StringComparison.Ordinal))
                return Store("config/wifi_config.json", code);
            if (code.Contains("open(\"/config/dev_mode\", 'w').close()", StringComparison.Ordinal))
            {
                Dirs.Add("config");
                return Store("config/dev_mode", "");
            }

            if (OsRemove().Match(code) is { Success: true } remove)
            {
                Files.Remove(Path(remove.Groups[1].Value));
                return ("", "");
            }

            return ("", Error("NameError: the fake box does not know this command"));
        }
        catch (FileNotFoundException)
        {
            return ("", Error("OSError: [Errno 2] ENOENT"));
        }
    }

    private string ReadBox()
    {
        var files = Files
            .Where(f => !f.Key.StartsWith("tests/", StringComparison.Ordinal) && !f.Key.StartsWith("log/", StringComparison.Ordinal)
                        && !f.Key.StartsWith("ota/", StringComparison.Ordinal) && !f.Key.StartsWith("sd/", StringComparison.Ordinal))
            .ToDictionary(f => f.Key, f => GitBlob.Sha(f.Value));
        return "@@" + JsonSerializer.Serialize(new { files, mpy = MpyRaw, version = Version }) + "\r\n";
    }

    // BoxScripts.ReadLocation: the named fields of the three config files, nulls for a missing or damaged file.
    private string ReadLocation()
    {
        JsonElement Config(string path)
        {
            try
            {
                var e = JsonDocument.Parse(Files.GetValueOrDefault(path) ?? []).RootElement;
                return e.ValueKind == JsonValueKind.Object ? e : default;
            }
            catch (JsonException)
            {
                return default;
            }
        }

        static object? Field(JsonElement o, string name) =>
            o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) ? v : null;

        JsonElement api = Config("config/api_config.json"), wifi = Config("config/wifi_config.json"), ota = Config("config/ota_config.json");
        var fields = new Dictionary<string, object?>
        {
            ["url"] = Field(api, "url"),
            ["ssid"] = Field(wifi, "ssid"),
            ["network_type"] = Field(wifi, "network_type"),
            ["eap_method"] = Field(wifi, "eap_method"),
            ["ota_enabled"] = Field(ota, "enabled"),
            ["ota_user"] = Field(ota, "user"),
            ["ota_repository"] = Field(ota, "repository"),
            ["ca_cert"] = Has("ca-cert.pem"),
        };
        return "@@LOC " + JsonSerializer.Serialize(fields) + "\r\n";
    }

    // CardScripts.SetUpWifi: the box's saved WiFi; a restart drops the connection.
    private string SetUpWifi()
    {
        if (!Has("config/wifi_config.json"))
            return "@@WIFI none\r\n";
        if (WifiJoinsLate)
        {
            wifiConnected = true;
            return "@@WIFI fail\r\n";
        }

        if (!WifiJoins)
            return "@@WIFI fail\r\n";
        wifiConnected = true;
        return "@@WIFI ok\r\n";
    }

    // CardScripts.CheckCard, as core/api.py answers: no api config, no WiFi or no answer is no status;
    // url "" is the test cards; a 200 is ended at once, retried once.
    private string CheckCard()
    {
        if (!RfidEnabled)
            return "@@CARD off\r\n";
        if (ReaderFails)
            return "@@CARD fail\r\n";
        if (CardUid is not { } uid)
            return "@@CARD none\r\n";

        var url = ApiUrl();
        var mock = url == "";
        bool accepted;
        int? status = null;
        long? timeoutMs = null;
        bool? ended = null;
        if (mock)
        {
            accepted = TestCards.Contains(uid);
            if (accepted)
                ended = true;
        }
        else if (url is null || !wifiConnected)
        {
            accepted = false;
        }
        else
        {
            Activations++;
            status = ServerStatus;
            accepted = status == 200;
            if (accepted)
            {
                timeoutMs = ServerTimeoutMinutes * 60_000L;
                ended = Deactivate() || Deactivate();
            }
        }

        static string Or(object? v) => v?.ToString() ?? "-";
        var card = Convert.ToInt64(uid, 16);
        return $"@@CARD {uid} {card} {(accepted ? 1 : 0)} {Or(status)} {Or(timeoutMs)} {Or(ended is null ? null : ended.Value ? 1 : 0)} {(mock ? 1 : 0)}\r\n";
    }

    private bool Deactivate()
    {
        Deactivations++;
        if (DeactivateFails <= 0)
            return true;
        DeactivateFails--;
        return false;
    }

    private string? ApiUrl()
    {
        try
        {
            var e = JsonDocument.Parse(Files.GetValueOrDefault("config/api_config.json") ?? []).RootElement;
            return e.ValueKind == JsonValueKind.Object && e.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String
                ? url.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // BoxScripts.ReadText: "-" for a missing file, else "+" and 1536-byte base64 pieces.
    private string ReadText(string path)
    {
        if (!Files.TryGetValue(path, out var data))
            return "@@TEXT -\r\n";
        var s = new StringBuilder("@@TEXT +\r\n");
        for (var at = 0; at < data.Length; at += 1536)
            s.Append("@@TEXT ").Append(Convert.ToBase64String(data, at, Math.Min(1536, data.Length - at))).Append("\r\n");
        return s.ToString();
    }

    private (string, string) WriteChunk(string code)
    {
        var open = OpenPart().Match(code);
        var data = Convert.FromBase64String(Base64().Match(code).Groups[1].Value);
        var part = Path(open.Groups[1].Value);
        CheckParent(part);
        if (open.Groups[2].Value == "wb")
            parts[part] = [];
        else if (!parts.ContainsKey(part))
            throw new FileNotFoundException();
        parts[part].AddRange(data);

        if (Rename().Match(code) is { Success: true } rename)
        {
            var target = Path(rename.Groups[2].Value);
            var bytes = parts[part].ToArray();
            parts.Remove(part);
            if (target == CorruptOnce && bytes.Length > 0)
            {
                CorruptOnce = null;
                bytes[0] ^= 0xFF;
            }

            Files[target] = bytes;
        }

        return ("", "");
    }

    private (string, string) MakeDirs(string code)
    {
        var list = DirList().Match(code).Groups[1].Value;
        foreach (Match m in Literal().Matches(list))
        {
            var p = "";
            foreach (var part in Decode(m.Value).Split('/'))
            {
                p = p.Length == 0 ? part : p + "/" + part;
                Dirs.Add(p);
            }
        }

        return ("", "");
    }

    private (string, string) Store(string path, string text)
    {
        CheckParent(path);
        Files[path] = Encoding.UTF8.GetBytes(text);
        return ("", "");
    }

    private void CheckParent(string path)
    {
        var slash = path.LastIndexOf('/');
        if (slash > 0 && !Dirs.Contains(path[..slash]))
            throw new FileNotFoundException(path);
    }

    private static string Path(string literal) => Decode(literal).TrimStart('/');

    private static string Decode(string literal) => JsonSerializer.Deserialize<string>(literal)!;

    private static string Error(string line) => "Traceback (most recent call last):\r\n  File \"<stdin>\", line 1\r\n" + line + "\r\n";

    [GeneratedRegex("""open\(("(?:[^"\\]|\\.)*"), "(wb|ab)"\)""")]
    private static partial Regex OpenPart();

    [GeneratedRegex("""open\(("(?:[^"\\]|\\.)*"), 'rb'\)""")]
    private static partial Regex ReadPath();

    [GeneratedRegex("""a2b_base64\("([^"]*)"\)""")]
    private static partial Regex Base64();

    [GeneratedRegex("""os\.rename\(("(?:[^"\\]|\\.)*"), ("(?:[^"\\]|\\.)*")\)""")]
    private static partial Regex Rename();

    [GeneratedRegex("""os\.remove\(("(?:[^"\\]|\\.)*")\)\s*except OSError as e""")]
    private static partial Regex OsRemove();

    [GeneratedRegex("""for d in (\[.*\]):""")]
    private static partial Regex DirList();

    [GeneratedRegex("""("(?:[^"\\]|\\.)*")""")]
    private static partial Regex Literal();
}
