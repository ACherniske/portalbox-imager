using PortalBoxImager.Core.Box;

namespace PortalBoxImager.Core.Cards;

/// <summary>
/// The Python a Card Check runs on a paused box (firmware v0.2.0 modules). Both scripts swap the
/// box's <c>recovery.log</c> for a no-op while they run, so a check writes nothing on the box,
/// and keep their working values inside a function, so nothing stays in the REPL afterwards.
/// </summary>
public static class CardScripts
{
    /// <summary>
    /// Joins WiFi with the box's own saved settings and code (<c>core/system.py</c>): the box
    /// decrypts its own password, nothing secret is sent or printed. The WiFi driver is set up
    /// first, before <c>core.system</c>'s imports take the RAM it needs. Prints
    /// <c>@@WIFI ok</c>, <c>@@WIFI fail</c>, or <c>@@WIFI none</c> (no WiFi settings).
    /// Takes as long as the box's own WiFi retries (about 2 minutes).
    /// </summary>
    public static BoxCommand SetUpWifi() => new("""
        import network
        network.WLAN(network.STA_IF)
        import recovery
        def _wifi():
            from core import system
            from net.models import WiFiConfig
            c = WiFiConfig()
            if not system._load_wifi_config(c):
                return 'none'
            p = system._get_password(c)
            if p and system._connect_wifi(c, p):
                return 'ok'
            return 'fail'
        _log = recovery.log
        recovery.log = lambda tag, msg: None
        try:
            print('@@WIFI ' + _wifi())
        finally:
            recovery.log = _log
            del _log
        """);

    /// <summary>
    /// Reads one card and asks the server about it, keeping the reply out of the run log (the
    /// card number is the portal's credential). <c>@@CARD off</c> when <c>ENABLE_RFID</c> is 0;
    /// <c>@@CARD fail</c> when the reader does not start; otherwise builds the reader as
    /// <c>core/device.py</c> does and polls <c>detect_card()</c> (<c>read_card()</c> prints the
    /// UID) until a card or <paramref name="wait"/>: <c>@@CARD none</c>. For a card it calls
    /// <c>api.activate</c>, keeping the HTTP status through a wrapped <c>api._call</c>, and ends
    /// any session it started (accepted, or a 200 the box could not read) with
    /// <c>api.deactivate</c>, retried once. It never touches the relay or the device FSM.
    /// Prints <c>@@CARD &lt;uid&gt; &lt;card&gt; &lt;accepted 1|0&gt; &lt;status|-&gt; &lt;timeout ms|-&gt;
    /// &lt;deactivated 1|0|-&gt; &lt;test cards 1|0&gt;</c>, which <see cref="CardCheckResult.Parse"/> reads.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="wait"/> is not positive.</exception>
    public static BoxCommand CheckCard(TimeSpan wait)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(wait, TimeSpan.Zero);
        return new($$"""
            import time, recovery
            from config import settings, pins
            def _check(wait_ms):
                if not settings.ENABLE_RFID:
                    return 'off'
                from machine import Pin, SPI
                from hardware.rfid import RFIDReader
                try:
                    spi = SPI(pins.SPI_ID, baudrate=pins.SPI_BAUDRATE, polarity=0, phase=0, sck=Pin(pins.SPI_SCK), mosi=Pin(pins.SPI_MOSI), miso=Pin(pins.SPI_MISO))
                    r = RFIDReader(spi, pins.RFID_CS, pins.RFID_RST)
                except Exception:
                    return 'fail'
                if not r.is_initialized:
                    return 'fail'
                t0 = time.ticks_ms()
                while True:
                    st, raw = r.detect_card()
                    if st == r.reader.OK and raw:
                        break
                    if time.ticks_diff(time.ticks_ms(), t0) >= wait_ms:
                        return 'none'
                    time.sleep_ms(50)
                uid = ''.join('%02X' % b for b in raw)
                from core import api
                call = api._call
                last = [None]
                def keep(*a, **k):
                    last[0] = call(*a, **k)
                    return last[0]
                api._call = keep
                try:
                    mock = api._server('card check') == ''
                    ok, ms = api.activate(uid)
                    status = last[0][0] if last[0] else None
                    done = None
                    if ok or status == 200:
                        done = api.deactivate(uid) or api.deactivate(uid)
                finally:
                    api._call = call
                return '%s %s %d %s %s %s %d' % (uid, api.card_id(uid), 1 if ok else 0, '-' if status is None else status, '-' if ms is None else ms, '-' if done is None else (1 if done else 0), 1 if mock else 0)
            _log = recovery.log
            recovery.log = lambda tag, msg: None
            try:
                print('@@CARD ' + _check({{PyLiteral.Int((long)wait.TotalMilliseconds)}}))
            finally:
                recovery.log = _log
                del _log
            """) { LogReply = false };
    }
}
