# Stand-in for MicroPython's network module: only what the box scripts use.

STA_IF = 0

created = 0  # WLAN objects made so far (the first sets up the driver)
connected = False  # set by the core.system stub when it joins


class WLAN:
    def __init__(self, interface):
        global created
        created += 1
        self.interface = interface

    def config(self, name):
        if name != "mac":
            raise ValueError("unknown config param")
        return b"\x80\xb5\x4e\xea\x38\xb0"

    def isconnected(self):
        return connected
