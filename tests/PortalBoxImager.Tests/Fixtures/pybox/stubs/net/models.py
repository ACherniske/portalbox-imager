# Stand-in for the firmware's net/models.py: records the calls and prints them on save.
import json


class WiFiConfig:
    def __init__(self):
        self.calls = []
        self.bssid = None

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
