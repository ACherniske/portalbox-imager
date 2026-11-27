# Stand-in for the firmware's config/settings.py.
import _pybox

ENABLE_RFID = _pybox.CTL.get("enable_rfid", 1)
API_TIMEOUT_S = 5
