# Portal Box Imager

Portal Box Imager is a Windows desktop app that takes an ESP32-S3 Portal Box from blank, or from in service, to a working box in one guided run: firmware, app, per-box settings and a startup check. It is built for makerspace staff, so nobody needs a terminal, Python or esptool. It works with the [portalbox-firmware](https://github.com/ACherniske/portalbox-firmware) releases and their forks.

## Building

The app ships Espressif's esptool v5.6.0 inside it. Fetch it once before the first build (it checks the SHA-256 of the download and of each file):

```powershell
powershell -ExecutionPolicy Bypass -File tools\fetch-esptool.ps1
dotnet build PortalBoxImager.slnx
dotnet test --project tests/PortalBoxImager.Tests
```

The build stops with a pointer to the script if `third_party\esptool\` is missing or holds a different esptool.
