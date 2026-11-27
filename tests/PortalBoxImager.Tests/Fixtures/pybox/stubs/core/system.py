# Stand-in for the firmware's core/system.py WiFi helpers. Its imports (core.device and every
# hardware module) take the RAM the WiFi driver's one-time setup needs, so loading it before
# the driver is set up is an error here.
import network
import recovery

import _pybox

if network.created == 0:
    raise RuntimeError("core.system loaded before network.WLAN(network.STA_IF)")


def _load_wifi_config(config):
    print("[SYSTEM] Loading WiFi configuration...")
    return config.load()


def _get_password(config):
    return config.get_decrypted_password()


def _connect_wifi(config, password):
    # WifiManager.connect writes one event-log line per manager.
    recovery.log("wifi", "connect, ram 1/2")
    print("@@STUB join %s" % config.ssid)
    if password != config.PASSWORD or not _pybox.CTL.get("wifi_joins", True):
        return None
    network.connected = True
    return object()
