# Stand-in for the firmware's hardware/rfid.py. Each reader made takes the next entry of
# _pybox.json "cards" (the last repeats), so a test can change the card between checks.
import time

import _pybox


class _MFRC522:
    OK = 0
    ERROR = 1


class RFIDReader:
    made = 0

    def __init__(self, spi, cs_pin, rst_pin, debounce_ms=1000):
        RFIDReader.made += 1
        cards = _pybox.CTL.get("cards") or [None]
        self.card = cards[min(RFIDReader.made, len(cards)) - 1]
        self.reader = _MFRC522()
        self.initialized = not _pybox.CTL.get("reader_fails")
        print("@@STUB reader %d %d %d" % (RFIDReader.made, cs_pin, rst_pin))

    def detect_card(self):
        if self.card is None or time.ticks_ms() < _pybox.CTL.get("card_at_ms", 0):
            return self.reader.ERROR, None
        return self.reader.OK, self.card[:4]

    def read_card(self):
        raise AssertionError("read_card prints the UID")

    @property
    def is_initialized(self):
        return self.initialized
