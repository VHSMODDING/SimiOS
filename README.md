<p align="center">
  <img src="Client/SimiOS/SimiOS.Client/Content/uigraphics/load/logo_simios_clean.png" width="480" alt="The SimiOS logo">
</p>

<h1 align="center">SimiOS</h1>

<p align="center">
  Play The Sims together with this community-made Simitone adaptation for macOS and Windows.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/platform-macOS%20%7C%20Windows-blue" alt="Platforms: macOS and Windows">
  <img src="https://img.shields.io/badge/macOS-Apple%20Silicon-orange" alt="macOS: Apple Silicon">
  <img src="https://img.shields.io/badge/multiplayer-LAN%20%7C%20online-brightgreen" alt="Multiplayer: LAN and online">
  <img src="https://img.shields.io/badge/license-MPL%202.0-lightgrey" alt="License: MPL 2.0">
</p>

---

## Download

**[⬇ Download SimiOS from GitHub Releases](https://github.com/VHSMODDING/SimiOS/releases)**

> You need your own legitimate installation of The Sims: Complete Collection or Legacy Collection. SimiOS does not replace the original game.
>
> SimiOS can check for updates and install them from within the game. Back up your saves before updating.

---

## Features

- **Multiplayer cities**: host a shared city and play with friends on a local network or online
- **Live visits**: visit other players' lots while the city shares a clock
- **Named saves and city selection**: manage your games from the start menu
- **Seasons and weather**: bring changing conditions to your city
- **A living neighbourhood**: traffic and ageing for your Sims
- **Interface options**: themes, a mood-coloured plumbob and French translations
- **Modern platforms**: macOS support for Apple Silicon and Retina displays, plus a Windows build

---

## Multiplayer

1. Select **Multiplayer** in the main menu, then create or join a game.
2. To join over a local network, enter the host's local IP address.
3. To play over the internet, enter the host's public IP address or domain name. Forward TCP port `37570` on the city host and the appropriate lot port (`37572`, `37573`, or `37574`) on each player hosting a lot, or use a VPN such as Tailscale.
4. Choose a household, explore the shared city and visit other players' lots.

> Multiplayer is evolving. Keep backups of your saves.

---

## Compatibility

| Requirement | Details |
|---|---|
| **macOS** | Apple Silicon; Retina displays supported |
| **Windows** | Windows build available |
| **Original game** | A legitimate copy of The Sims: Complete Collection or Legacy Collection |
| **Multiplayer** | Local network, or an internet connection configured by the host |

Available builds may vary between releases. See the release notes for the files provided.

---

## Build from source

The projects use the .NET 9 SDK. Platform-specific dependencies and options are documented in the scripts.

```bash
git clone https://github.com/VHSMODDING/SimiOS.git
cd SimiOS
```

**macOS:** run `Client/SimiOS/SimiOS.Desktop/Packaging/package-macos.sh`. An `install-macos.sh` script is provided in the same directory.

**Windows:** run `build.ps1 -Publish`, or use the workflow in `.github/workflows/build.yml`.

### Publishing an update

Set `SimiOSVersion.Current` to the release version and build both packages from that commit. The macOS zip must contain `SimiOS.app` at its root, without player data; Windows requires the installer executable.

```bash
python3 Client/SimiOS/SimiOS.Desktop/Packaging/prepare-release.py 1.2.3 \
  --mac /path/to/SimiOS-1.2.3-mac.zip \
  --windows /path/to/SimiOS-Setup-1.2.3.exe
```

Upload both packages and the resulting `release-update/latest.json` and `latest.json.sig` to the GitHub release tagged `v1.2.3`. The script uses `~/.simios/update-key.pem` by default; `--key` selects another key. Keep the private key secure: installed games trust only the matching public key. The Windows workflow can publish an installer, but a release is ready for in-game updates only after the signed metadata and packages are uploaded.

---

## Credits

SimiOS is an independent adaptation of [Simitone](https://github.com/riperiperi/Simitone), created by Rhys Simpson (riperiperi), and builds on [FreeSO](https://github.com/riperiperi/FreeSO) and [alexjyong's macOS port](https://github.com/alexjyong/Simitone). Thanks to all contributors to [Simitone](https://github.com/riperiperi/Simitone/graphs/contributors) and [FreeSO](https://github.com/riperiperi/FreeSO/graphs/contributors).

Weather and seasons are inspired by [Plumbob Engine](https://github.com/testinglol/plumbob-engine), created by testinglol. Its MIT notice is included in [Plumbob-Engine-MIT.txt](Client/SimiOS/SimiOS.Client/Content/Licenses/Plumbob-Engine-MIT.txt).

The Sims and The Sims Online are trademarks of Electronic Arts. SimiOS is not affiliated with or endorsed by Electronic Arts.

---

## License

SimiOS is distributed under the [Mozilla Public License 2.0](LICENSE). Third-party components and assets may have their own licenses and notices, which must be retained. The source for a release should remain available alongside the executable.
