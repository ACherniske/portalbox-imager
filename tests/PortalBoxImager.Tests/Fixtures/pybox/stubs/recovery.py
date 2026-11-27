# Stand-in for the firmware's recovery.py.
import os

import _pybox


def clear_state():
    print("@@cleared")


def log(tag, msg):
    """As the firmware: appends one line to /log/events.log on the box's flash."""
    try:
        os.mkdir("/log")
    except OSError:
        pass
    with _pybox.open_box("/log/events.log", "a") as f:
        f.write("0 %s %s\n" % (tag, msg))
