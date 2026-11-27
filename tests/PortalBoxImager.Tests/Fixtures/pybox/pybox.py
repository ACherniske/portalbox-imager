"""Runs box scripts under CPython against a folder that stands in for the box's flash.

Usage: py -3 -I pybox.py ROOT MPY < scripts
stdin is UTF-8: the scripts, separated by \\x04 (raw REPL's end-of-code byte, which a
box script never contains). They run in order in one namespace, as on the box.
os, open, uhashlib, ubinascii, sys.implementation._mpy and time's ticks_ms, ticks_diff
and sleep_ms behave like MicroPython's for what the scripts use (time runs on a virtual
clock that only sleeps move); stubs/ stands in for the firmware modules, which
ROOT/_pybox.json sets up (see stubs/_pybox.py).
"""

import binascii
import builtins
import hashlib
import os as _os
import sys
import time as _time
import traceback
import types

root = sys.argv[1]
sys.implementation._mpy = int(sys.argv[2])
sys.path.insert(0, _os.path.join(_os.path.dirname(_os.path.abspath(__file__)), "stubs"))


def _p(path):
    if not path.startswith("/"):
        raise OSError(2, "box paths are absolute: " + path)
    return _os.path.join(root, *[part for part in path.split("/") if part])


box_os = types.ModuleType("os")
box_os.listdir = lambda d: _os.listdir(_p(d))
box_os.stat = lambda p: tuple(_os.stat(_p(p)))
box_os.mkdir = lambda p: _os.mkdir(_p(p))
box_os.remove = lambda p: _os.remove(_p(p))
box_os.rename = lambda a, b: _os.rename(_p(a), _p(b))
sys.modules["os"] = box_os
sys.modules["uhashlib"] = hashlib
sys.modules["ubinascii"] = binascii

box_time = types.ModuleType("time")
box_time.__dict__.update({k: v for k, v in _time.__dict__.items() if not k.startswith("__")})
box_time.now_ms = 0


def _sleep_ms(ms):
    box_time.now_ms += ms


box_time.ticks_ms = lambda: box_time.now_ms
box_time.ticks_diff = lambda a, b: a - b
box_time.sleep_ms = _sleep_ms
box_time.sleep = lambda s: _sleep_ms(int(s * 1000))
sys.modules["time"] = box_time


def box_open(path, mode="r", *args, **kwargs):
    return builtins.open(_p(path), mode, *args, **kwargs)


scripts = sys.stdin.buffer.read().decode("utf-8").split("\x04")
namespace = {"__name__": "__main__", "__builtins__": builtins, "open": box_open}
for script in scripts:
    try:
        exec(compile(script, "<box>", "exec"), namespace)
    except BaseException:
        traceback.print_exc()
        sys.exit(1)
