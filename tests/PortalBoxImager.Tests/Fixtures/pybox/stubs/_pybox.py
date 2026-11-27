# Test control for the stubs: ROOT/_pybox.json (no file = a box where everything works).
# Keys: enable_rfid (0/1), spi_fails, reader_fails, cards (one entry per RFIDReader made:
# a list of UID bytes or null; the last entry repeats), card_at_ms (virtual time the card
# arrives), wifi_joins, decrypt_ok, server ({call name: [[status, body] or null, ...]},
# the last reply repeats). Stubs print "@@STUB ..." lines for the tests to read.
import builtins
import json
import sys

ROOT = sys.argv[1]


def path(box_path):
    return ROOT + "/" + box_path.strip("/")


def open_box(box_path, mode="r"):
    return builtins.open(path(box_path), mode, encoding=None if "b" in mode else "utf-8")


try:
    with open_box("/_pybox.json") as _f:
        CTL = json.load(_f)
except OSError:
    CTL = {}


def take(queue):
    """The next entry of a list that repeats its last entry, or None for an empty one."""
    if not queue:
        return None
    return queue.pop(0) if len(queue) > 1 else queue[0]
