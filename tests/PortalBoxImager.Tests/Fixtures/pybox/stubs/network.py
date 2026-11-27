# Stand-in for MicroPython's network module: only what the box scripts use.

STA_IF = 0


class WLAN:
    def __init__(self, interface):
        self.interface = interface

    def config(self, name):
        if name != "mac":
            raise ValueError("unknown config param")
        return b"\x80\xb5\x4e\xea\x38\xb0"
