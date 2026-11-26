# Third-party software

Portal Box Imager is licensed under GPL-3.0 (see [LICENSE](LICENSE)). The published `PortalBoxImager.exe` also carries the parts below, each under its own license.

## esptool v5.6.0

- **What:** Espressif's standalone Windows build of esptool, which erases boxes and writes their firmware. It is embedded in the exe unchanged.
- **License:** GNU General Public License v2.0 or later (GPL-2.0-or-later).
- **Source code:** https://github.com/espressif/esptool/tree/v5.6.0
- **Binary:** `esptool-windows-amd64/esptool.exe` from https://github.com/espressif/esptool/releases/download/v5.6.0/esptool-v5.6.0-windows-amd64.zip (zip SHA-256 `d55a96fbeb97fd4cb05bd93f201e5c8f6518b7bfcde2fc6966fd0190fd891629`, exe SHA-256 `7a4fc0b651197d8034dab52db1468ebf5c009d8e754306e59c7de0aa47767914`).
- **License text:** the app writes esptool's own `LICENSE` file beside `esptool.exe` in `%LOCALAPPDATA%\PortalBoxImager\tools\esptool-v5.6.0\` the first time it starts.

## Root certificates

`src/PortalBoxImager.Core/Server/Resources/github_roots.pem` holds two public root CA certificates, copied unchanged from portalbox-firmware v0.2.0 (`src/certs/github_roots.pem`). They are the roots every box trusts, and the Location editor's **Test** button checks a Maker Portal address against them.

- **USERTrust ECC Certification Authority** (The USERTRUST Network, now Sectigo), valid until 2038-01-18.
- **ISRG Root X1** (Internet Security Research Group, Let's Encrypt), valid until 2035-06-04.

## .NET and NuGet packages

The exe is self-contained, so it includes the .NET 10 runtime and Windows Desktop (WPF) runtime, along with these packages. All are MIT-licensed, Copyright © .NET Foundation and Contributors:

| Part | Version | Source |
|---|---|---|
| .NET runtime and Windows Desktop runtime | 10.0 | https://github.com/dotnet/runtime, https://github.com/dotnet/wpf |
| System.IO.Ports, System.Management, System.Security.Cryptography.ProtectedData | 10.0.15 | https://github.com/dotnet/runtime |
| CommunityToolkit.Mvvm | 8.4.2 | https://github.com/CommunityToolkit/dotnet |

MIT License:

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

Each package's own third-party notices ship inside its NuGet package (`THIRD-PARTY-NOTICES.TXT` / `ThirdPartyNotices.txt`).
