using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Releases;

namespace PortalBoxImager.Core.Box;

/// <summary>
/// The Python each step runs on the box's REPL. Device paths may be given with or without
/// the leading <c>/</c> (<see cref="Deploy.BoxInfo"/> lists them without); every value goes
/// into the source through <see cref="PyLiteral"/>.
/// </summary>
public static class BoxScripts
{
    /// <summary>The flag file that keeps a box in dev mode (no OTA, no boot counting).</summary>
    public const string DevFlagPath = "config/dev_mode";

    /// <summary>
    /// Lists every file with its git blob SHA (skipping the box-owned <c>/tests /log /ota /sd</c>),
    /// MicroPython's <c>sys.implementation._mpy</c> and the installed version from
    /// <c>/ota/state.json</c>, as one <c>@@</c> line that <see cref="Deploy.BoxInfo.Parse"/> reads.
    /// </summary>
    public static BoxCommand ReadBox() => new("""
        import os, sys, json, uhashlib, ubinascii
        def _walk(d, out):
            for name in os.listdir(d):
                p = d + '/' + name if d != '/' else '/' + name
                if p in ('/tests', '/log', '/ota', '/sd'):
                    continue
                st = os.stat(p)
                if st[0] & 0x4000:
                    _walk(p, out)
                    continue
                h = uhashlib.sha1(('blob %d\0' % st[6]).encode())
                with open(p, 'rb') as f:
                    while True:
                        c = f.read(1024)
                        if not c:
                            break
                        h.update(c)
                out[p[1:]] = ubinascii.hexlify(h.digest()).decode()
        _out = {}
        _walk('/', _out)
        try:
            with open('/ota/state.json') as f:
                _version = json.load(f).get('version')
        except Exception:
            _version = None
        if not isinstance(_version, str):
            _version = None
        print('@@' + json.dumps({'files': _out, 'mpy': sys.implementation._mpy, 'version': _version}))
        """);

    /// <summary>Creates every parent directory of the given file paths; existing ones are fine.</summary>
    public static BoxCommand MakeDirs(IEnumerable<string> devicePaths)
    {
        var dirs = devicePaths.Select(p => p.Trim('/'))
            .Where(p => p.Contains('/', StringComparison.Ordinal))
            .Select(p => p[..p.LastIndexOf('/')])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        return new($"""
            import os
            for d in {PyLiteral.StrList(dirs)}:
                p = ''
                for part in d.split('/'):
                    p += '/' + part
                    try:
                        os.mkdir(p)
                    except OSError:
                        pass
            """);
    }

    /// <summary>
    /// Writes the file in chunks of <paramref name="chunkBytes"/> to <c>&lt;path&gt;.part</c>, then
    /// renames it over the target, so a cut cable never leaves a half-written file under the real
    /// name. The parent directory must exist. An empty file is still one command.
    /// </summary>
    public static IEnumerable<BoxCommand> WriteFile(string devicePath, ReadOnlyMemory<byte> data, int chunkBytes = 1536)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkBytes);
        var path = Abs(devicePath);
        return Chunks(path, data, chunkBytes);
    }

    private static IEnumerable<BoxCommand> Chunks(string path, ReadOnlyMemory<byte> data, int chunkBytes)
    {
        var part = PyLiteral.Str(path + ".part");
        int at = 0;
        do
        {
            var chunk = data.Slice(at, Math.Min(chunkBytes, data.Length - at));
            var code = $"""
                import ubinascii
                with open({part}, {PyLiteral.Str(at == 0 ? "wb" : "ab")}) as f:
                    f.write(ubinascii.a2b_base64({PyLiteral.Str(Convert.ToBase64String(chunk.Span))}))

                """;
            var logText = $"write {path} bytes {at}-{at + chunk.Length} of {data.Length}";
            at += chunk.Length;
            if (at == data.Length)
            {
                logText += ", then rename into place";
                code += $"""
                    import os
                    try:
                        os.remove({PyLiteral.Str(path)})
                    except OSError:
                        pass
                    os.rename({part}, {PyLiteral.Str(path)})

                    """;
            }
            yield return new(code) { LogText = logText };
        }
        while (at < data.Length);
    }

    /// <summary>Deletes a file; a missing file is not an error, anything else still raises.</summary>
    public static BoxCommand Remove(string devicePath) => new($"""
        import os
        try:
            os.remove({PyLiteral.Str(Abs(devicePath))})
        except OSError as e:
            if e.args[0] != 2:
                raise
        """);

    /// <summary>Makes the box forget every update (state, journal, old and staged copies).</summary>
    public static BoxCommand ClearState() => new("""
        import recovery
        recovery.clear_state()
        """);

    /// <summary>
    /// Prints <c>@@</c> and the WiFi MAC as the server stores it (12 lowercase hex), as the
    /// firmware's <c>api.mac()</c> does, but without the app's modules, so a box with only
    /// MicroPython on it (or no <c>config/settings.py</c>) still answers.
    /// </summary>
    public static BoxCommand Mac() => new("""
        import network
        print('@@' + ''.join('%02x' % b for b in network.WLAN(network.STA_IF).config('mac')))
        """);

    /// <summary>
    /// Prints one <c>@@LOC</c> line that <see cref="Checks.BoxLocation.Parse"/> reads: the server
    /// address, the WiFi name and security type, the update settings and whether
    /// <c>/ca-cert.pem</c> is there. It copies those fields by name, so no password, hash or
    /// token ever leaves the box. A missing or damaged file gives nulls for its fields.
    /// </summary>
    public static BoxCommand ReadLocation() => new("""
        import json, os
        def _cfg(p):
            try:
                with open(p) as f:
                    d = json.load(f)
                return d if isinstance(d, dict) else {}
            except Exception:
                return {}
        _a = _cfg('/config/api_config.json')
        _w = _cfg('/config/wifi_config.json')
        _o = _cfg('/config/ota_config.json')
        try:
            os.stat('/ca-cert.pem')
            _ca = True
        except OSError:
            _ca = False
        print('@@LOC ' + json.dumps({'url': _a.get('url'), 'ssid': _w.get('ssid'), 'network_type': _w.get('network_type'), 'eap_method': _w.get('eap_method'), 'ota_enabled': _o.get('enabled'), 'ota_user': _o.get('user'), 'ota_repository': _o.get('repository'), 'ca_cert': _ca}))
        """);

    /// <summary>
    /// Prints a file for <see cref="Checks.BoxText.Parse"/>: <c>@@TEXT -</c> when it does not exist,
    /// else <c>@@TEXT +</c> then one <c>@@TEXT &lt;base64&gt;</c> line per 1536 bytes, so a 16 KB log
    /// never needs one big string in the box's memory.
    /// </summary>
    public static BoxCommand ReadText(string devicePath) => new($"""
        import ubinascii
        try:
            _f = open({PyLiteral.Str(Abs(devicePath))}, 'rb')
        except OSError:
            _f = None
            print('@@TEXT -')
        if _f:
            print('@@TEXT +')
            with _f:
                while True:
                    _c = _f.read(1536)
                    if not _c:
                        break
                    print('@@TEXT ' + ubinascii.b2a_base64(_c).decode().strip())
        """);

    /// <summary>Turns dev mode on (creates <c>/config/dev_mode</c>) or off (removes it).</summary>
    public static BoxCommand SetDevFlag(bool on) => on
        ? new($"""
            import os
            try:
                os.mkdir('/config')
            except OSError:
                pass
            open({PyLiteral.Str(Abs(DevFlagPath))}, 'w').close()
            """)
        : Remove(DevFlagPath);

    /// <summary>Writes <c>/config/ota_config.json</c> through the firmware's own <c>ota.create_config</c>.</summary>
    /// <exception cref="ImagerException">The repository is not <c>owner/name</c> (as <see cref="RepoRef"/> reads it).</exception>
    public static BoxCommand WriteOta(OtaSettings o)
    {
        if (!RepoRef.TryParse(o.Repository, out var repo))
            throw new ImagerException(
                $"The location's update repository \"{o.Repository}\" is not owner/name.",
                "Fix the repository in the location's Updates tab.");

        return new($"""
            from net import ota
            ota.create_config(user={PyLiteral.Str(repo.Owner)}, repository={PyLiteral.Str(repo.Name)}, token={PyLiteral.Str(o.Token)}, ignore={PyLiteral.StrList(o.Ignore)}, enabled={PyLiteral.Bool(o.Enabled)})
            """, Secrets(o.Token));
    }

    /// <summary>
    /// Writes <c>/config/wifi_config.json</c> through the firmware's own <c>WiFiConfig</c>, which
    /// encrypts the password on the box. Enterprise uses <c>ca-cert.pem</c>, written separately.
    /// </summary>
    /// <exception cref="ImagerException">PEAP or TTLS without a username.</exception>
    public static BoxCommand WriteWifi(WifiSettings w)
    {
        string ssid = PyLiteral.Str(w.Ssid), password = PyLiteral.Str(w.Password), bssid = PyLiteral.StrOrNone(w.Bssid);
        string set;
        if (w.Security is WifiSecurity.Wpa2Personal or WifiSecurity.Wpa3Personal)
        {
            var method = w.Security == WifiSecurity.Wpa2Personal ? "set_wpa2_psk" : "set_wpa3_psk";
            set = $"c.{method}({ssid}, {password}, {bssid})";
        }
        else
        {
            if (string.IsNullOrWhiteSpace(w.Username))
                throw new ImagerException(
                    $"The location's WiFi uses {w.Security} but has no username.",
                    "Add the username in the location's WiFi tab.");
            var method = w.Security switch
            {
                WifiSecurity.Peap => "set_eap_peap",
                WifiSecurity.Ttls => "set_eap_ttls",
                _ => throw new ArgumentOutOfRangeException(nameof(w), w.Security, null),
            };
            var identity = string.IsNullOrEmpty(w.Identity) ? w.Username : w.Identity;
            set = $"c.{method}({ssid}, {PyLiteral.Str(w.Username)}, {password}, {PyLiteral.Str(identity)}, \"ca-cert.pem\")";
            if (w.Bssid is not null)
                set += $"\nc.bssid = {bssid}";
        }

        return new($"""
            from net.models import WiFiConfig
            c = WiFiConfig()
            {set}
            if not c.save():
                raise OSError("wifi save failed")
            """, Secrets(w.Password));
    }

    private static string Abs(string devicePath)
    {
        var p = devicePath.TrimStart('/');
        if (p.Length == 0)
            throw new ArgumentException("A device path names a file.", nameof(devicePath));
        return "/" + p;
    }

    private static string[] Secrets(string secret) => secret.Length == 0 ? [] : [secret];
}
