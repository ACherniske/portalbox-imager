# Stand-in for the firmware's net/ota.py: prints what create_config was given.
import json


def create_config(user="", repository="", token="", ignore=None, enabled=False):
    print("@@" + json.dumps({"user": user, "repository": repository, "token": token,
                             "ignore": ignore, "enabled": enabled}))
