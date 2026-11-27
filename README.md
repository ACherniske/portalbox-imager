# Portal Box Imager

Portal Box Imager is a Windows desktop app that takes an ESP32-S3 Portal Box from blank, or from in service, to a working box in one guided run: firmware, app, per-box settings and a startup check. It is built for makerspace staff, so nobody needs a terminal, Python or esptool. It works with the [portalbox-firmware](https://github.com/ACherniske/portalbox-firmware) releases and their forks.

It installs published releases only. It never builds firmware.

## Download

1. Download `PortalBoxImager.exe` from the [Releases](https://github.com/ACherniske/portalbox-imager/releases) page. It is a single file (about 80 MB) with everything inside, so the PC does not need .NET installed. Windows 10 or 11, 64-bit.
2. Put it anywhere, for example on the desktop, and double-click it.
3. The exe is not code-signed yet, so the first time Windows shows **Windows protected your PC**. Click **More info**, then **Run anyway**. Windows remembers this for that file.

## First Run: Add a Location

A *location* holds what every box at one site shares: the Maker Portal address, the WiFi, and where updates come from. Add one before setting up a box.

- **New…** beside Location opens the editor:
  - **Server:** the Maker Portal **Address** (for example `https://portal.example.edu`). **Test** checks that a box would trust that server's certificate.
  - **WiFi:** **Network Name**, **Security** and **Password**. **Use This PC's WiFi** fills in the name and security from the network this PC is on (never the password). PEAP and TTLS networks also need the **Enterprise Sign-In** (username, password, and the CA certificate from the people who run the WiFi).
  - **Updates:** **Automatic Updates** lets boxes install new releases by themselves. **Repository** is the GitHub repository releases come from (`ACherniske/portalbox-firmware`, or your fork). **Token** is only for a private repository. **Kept Paths** lists files an update leaves alone.
- **Import…** opens a `.pbloc` file someone exported from another PC. It asks for the passphrase they chose.
- **Export…** in the editor saves the location to a passphrase-protected `.pbloc` for another PC. The file holds the WiFi password and update token, so share the passphrase separately.

Locations are saved for your Windows account only. Another account, or another PC, needs the `.pbloc` imported.

## Set Up a New Box

1. Plug a USB cable into the board's **UART** connector (not the one marked USB) and into the PC. On the wrong one the app says to move the cable.
2. Pick **Set Up Box**, then the **Location**, the **Firmware** release, the **Hardware** build and the **Box** (its COM port; **Refresh** if it is not listed).
3. Leave **Erase First (Recommended)** ticked. Tick **Dev Mode** only for a box on your workbench: with it on, the box never installs updates and does not restart itself if it freezes.
4. Press **Set Up Box**. The steps are **Download**, **Erase**, **Install Firmware**, **Load App**, **Write Settings** and **Check Startup**. The **Activity Log** shows what happens; **Copy** copies it.
5. At the end the app shows the box's **MAC** (with **Copy**) and what the server said. *Not registered* is expected for a new box. Then, in the Maker Portal, add the equipment with that MAC, mark it in service, and authorize the people who may use it.

**Set Up Another Box** goes back for the next one, keeping every choice.

## Update a Box

Pick **Update Box** for a box already in service. The steps are **Download**, **Reach Box**, then whatever is ticked, then **Write Settings** and **Check Startup**:

- **Load App vX** (ticked by default) copies only the app files that changed. The box keeps its settings.
- **Replace Location Settings (Name)** rewrites the box's WiFi, server and update settings from the chosen location.
- **Replace Hardware Settings (Name)** rewrites the box's pins and settings from the chosen hardware build.
- **Reinstall Firmware** writes the MicroPython firmware again. If the box's firmware is too old for the chosen release, **Reach Box** stops and says to press **Start Over** and tick it.
- **Dev Mode** as above.

Anything not ticked is left as it is on the box.

## Check a Box

Pick **Check Box** to see what a box has without changing anything on it. It needs only the **Box**; **Firmware** is the release it compares with. The box stops while it is read and restarts into its app when the check ends. The page shows:

- the box's **MAC** (**Copy** copies it for the Maker Portal), whether **Dev Mode** is on, and the version the box recorded;
- **App**: whether its files match the chosen release, and which differ, including files left from an older release;
- **Location**: which saved location has the same server, WiFi name and update settings, if any, and whether a PEAP or TTLS box is missing its CA certificate (the WiFi password is never read);
- **Hardware**: release defaults, the same as one of your builds, or which settings are custom;
- **Box Log**: the last 50 lines of the box's event log, in this PC's time. **Save Box Log…** saves the whole log to a file.

The check writes its own log, like a run.

## Check a Card

**Card Check** is on the page at the end of a setup or update, and on the Check Box page. Press it, then tap a card on the box's reader within 20 seconds. The page shows the card's number (**Copy** copies it), its UID, and what the portal says: **Accepted** with the time limit, **Refused**, **This box isn't on the portal yet**, **Equipment is out of service**, or **Couldn't reach the server**. A box set up without a server checks its test cards instead.

- The box pauses its app for the check and joins WiFi with its own saved settings; the first check can take up to 2 minutes while it joins. **Check Another Card** reuses that connection.
- An accepted card starts a session on the portal, which the check ends at once: the portal shows a session of about a second for that card.
- The box starts its app again when you leave the page (**Set Up Another Box**, **Done**, or closing the app). If the app is closed some other way (for example, killed from Task Manager), the box stays paused until its power is turned off and on again.
- The card number and UID are never written to the log.

## Hardware Builds

A box's `pins.py` and `settings.py` come from the release. **Release Defaults** uses them as published. If your boxes are wired differently, **New…** beside Hardware makes a *build*. Its **Pins** tab shows which GPIO each part uses and flags pins the board does not have or that two parts share. Its **Settings** tab covers LED count, buzzer and the like. Changed rows are bold, and **Reset All** puts everything back to the release default. Builds export to `.pbhw` files, which hold no secrets.

## When Something Fails

A failed step says what went wrong in one sentence, and what to do next:

- **Try Again** re-runs from the step that failed, for example after you plug the cable back in or close another program that was using the COM port.
- **Start Over** goes back to the main screen with your choices kept.
- **Open Log** opens the full log of the run.

## Where Files Live

| What | Where |
|---|---|
| Locations (WiFi password and token encrypted for your Windows account) | `%APPDATA%\PortalBoxImager\sites\` |
| Hardware builds | `%APPDATA%\PortalBoxImager\hardware\` |
| Run logs, one per run, named by time and box (passwords and tokens never written) | `%LOCALAPPDATA%\PortalBoxImager\logs\` |
| Downloaded releases (so a later run works offline) | `%LOCALAPPDATA%\PortalBoxImager\releases\` |
| esptool and its license, written on first start | `%LOCALAPPDATA%\PortalBoxImager\tools\esptool-v5.6.0\` |

**About** in the bottom-right corner shows the version, license and source links.

## Building from Source

You need the .NET SDK version pinned in `global.json` (10.0.401). The app ships Espressif's esptool v5.6.0 inside it. Fetch it once before the first build (the script checks the SHA-256 of the download and of each file):

```powershell
powershell -ExecutionPolicy Bypass -File tools\fetch-esptool.ps1
dotnet build PortalBoxImager.slnx
dotnet test --project tests/PortalBoxImager.Tests
```

The build stops with a pointer to the script if `third_party\esptool\` is missing or holds a different esptool. A few tests are skipped unless you opt in: bench tests need a box plugged in and `PORTBOX_PORT=COMn`, and live GitHub tests need `PBI_LIVE_GITHUB=1`.

To make the single exe in `artifacts\`:

```powershell
dotnet publish src/PortalBoxImager -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/
```

The project file sets these same options for any publish, so `dotnet publish src/PortalBoxImager -c Release -o artifacts/` gives the same exe. It is compressed, and its debug symbols are inside it.

## License

Portal Box Imager is free software under the [GNU General Public License v3.0](LICENSE). It includes esptool (GPL-2.0-or-later) and other parts listed in [THIRD-PARTY.md](THIRD-PARTY.md).

Source: https://github.com/ACherniske/portalbox-imager
