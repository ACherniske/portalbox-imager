# Stand-in for the firmware's core/api.py: the same answers for the same server replies, and
# _call and _log looked up by name at call time as there. Replies come from _pybox.json
# "server"; each call that reaches the server prints "@@STUB call <name> <method> <card>".
import json

import network
import recovery
from config import settings
from core import api_mock

import _pybox

CONFIG_PATH = "/config/api_config.json"
_HEX = "0123456789abcdefABCDEF"
_replies = {name: list(queue) for name, queue in _pybox.CTL.get("server", {}).items()}


def mac():
    return "a0b1c2d3e4f5"


def card_id(uid_hex):
    if not isinstance(uid_hex, str) or not uid_hex:
        return None
    for c in uid_hex:
        if c not in _HEX:
            return None
    return str(int(uid_hex, 16))


def _log(msg):
    try:
        recovery.log("api", msg)
    except Exception:
        pass


def _server(name):
    try:
        with _pybox.open_box(CONFIG_PATH) as f:
            url = json.load(f).get("url")
    except Exception as e:
        _log("%s: no api config (%r)" % (name, e))
        return None
    if not isinstance(url, str):
        _log("%s: api config url %r" % (name, url))
        return None
    return url


def _call(name, server, method, path, card=None, body=None, headers=None):
    if not network.WLAN(network.STA_IF).isconnected():
        _log(name + ": no wifi")
        return None
    print("@@STUB call %s %s %s" % (name, method, card))
    reply = _pybox.take(_replies.get(name))
    if reply is None:
        _log(name + ": timeout")
        return None
    return (reply[0], reply[1].encode())


def _ok(name, reply):
    if reply is None:
        return False
    if reply[0] != 200:
        _log("%s: %d" % (name, reply[0]))
        return False
    return True


def _timeout_ms(minutes):
    if type(minutes) is str and minutes.isdigit():
        minutes = int(minutes)
    if type(minutes) is int and minutes >= 0:
        return minutes * 60000
    return None


def activate(uid):
    server = _server("activate")
    if server == "":
        return api_mock.activate(uid)
    card = card_id(uid)
    if server is None or card is None:
        return (False, None)
    reply = _call("activate", server, "PUT", "/api/v2/box-activation.php", card)
    if not _ok("activate", reply):
        return (False, None)
    try:
        timeout = json.loads(reply[1])["equipment"].get("timeout")
    except Exception as e:
        _log("activate: bad body %r" % (e,))
        return (False, None)
    return (True, _timeout_ms(timeout))


def deactivate(uid):
    server = _server("deactivate")
    if server == "":
        return api_mock.deactivate(uid)
    card = card_id(uid)
    if server is None or card is None:
        return False
    return _ok("deactivate", _call("deactivate", server, "DELETE", "/api/v2/box-activation.php", card))
