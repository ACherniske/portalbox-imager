# Stand-in for the firmware's core/api_mock.py: one authorized and one refused test card.
USERS = {"23BE9603": True, "83EE8F03": False}


def activate(uid):
    print("@@STUB mock activate")
    return (USERS.get(uid) is True, None)


def deactivate(uid):
    print("@@STUB mock deactivate")
    return True
