"""Runs box scripts under CPython against a folder that stands in for the box's flash.

Usage: py -3 -I pybox.py ROOT MPY < scripts
stdin is UTF-8: the scripts, separated by \\x04 (raw REPL's end-of-code byte, which a
box script never contains). They run in order in one namespace, as on the box.
os, open, uhashlib, ubinascii and sys.implementation._mpy behave like MicroPython's
for what the scripts use; stubs/ stands in for the firmware modules.
"""

import binascii
import builtins
import hashlib
import os as _os
import sys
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
