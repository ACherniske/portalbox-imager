# Stand-in for the firmware's net/models.py: records the calls and prints them on save;
# loads the box's /config/wifi_config.json and "decrypts" PASSWORD (_pybox.json "decrypt_ok").
import json

import _pybox


class WiFiConfig:
    PASSWORD = "DECRYPTEDPW"

    def __init__(self):
        self.calls = []
        self.bssid = None
        self.ssid = None

    def load(self):
        try:
            with _pybox.open_box("/config/wifi_config.json") as f:
                self.ssid = json.load(f)["ssid"]
            return True
        except Exception as e:
            print("[Config] Load failed: %s" % e)
            return False

    def get_decrypted_password(self):
        return self.PASSWORD if _pybox.CTL.get("decrypt_ok", True) else None

    def _record(self, name, args):
        self.calls.append([name] + list(args))

    def set_wpa2_psk(self, ssid, password, bssid=None):
        self._record("set_wpa2_psk", (ssid, password, bssid))
        self.bssid = bssid

    def set_wpa3_psk(self, ssid, password, bssid=None):
        self._record("set_wpa3_psk", (ssid, password, bssid))
        self.bssid = bssid

    def set_eap_peap(self, ssid, username, password, identity=None, ca_cert_file="ca-cert.pem"):
        self._record("set_eap_peap", (ssid, username, password, identity, ca_cert_file))

    def set_eap_ttls(self, ssid, username, password, identity=None, ca_cert_file="ca-cert.pem"):
        self._record("set_eap_ttls", (ssid, username, password, identity, ca_cert_file))

    def save(self):
        print("@@" + json.dumps({"calls": self.calls, "bssid": self.bssid}))
        return self.calls[0][1] != "save-fails"
