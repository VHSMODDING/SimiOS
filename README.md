# SimiOS

SimiOS is an alternative frontend for The Sims 1, built on the FreeSO engine, for macOS (Apple Silicon) and
Windows. It needs a legitimate copy of The Sims: Complete Collection or Legacy Collection; the game's own files
are never modified.

## What it adds

- A start menu with a city carousel, named saves, and in-game settings.
- Interface themes that follow the menu's colour (random at each launch or chosen), including a navy Makin' Magic theme.
- Seasonal weather, the same on every lot for a given date (Vacation Island keeps its climates).
- Ambient car traffic using every vehicle from the installed packs.
- Ageing: children grow up and elders pass away, after a configurable number of in-game days.
- Content from The Sims Online that The Sims 1 lacks (heads, outfits, furniture, decor), checked against the base
  game and expansions so nothing is duplicated, with a "Working" buy-mode category and a playable casino.
- Two-player multiplayer on a local network: one player hosts the city, the other joins it, both can visit each
  other's lots live; a visitor spends their own household's money.
- An optional 3D view, with the lawn continuing around the lot.
- Correct sprite rendering on Apple GPUs and Retina displays, with a UI sized for desktop windows.

## Playing

### macOS

Build and install the app (needs the .NET 9 SDK):

```bash
Client/SimiOS/SimiOS.Desktop/Packaging/package-macos.sh
Client/SimiOS/SimiOS.Desktop/Packaging/install-macos.sh   # into ~/Applications/SimiOS.app
```

Your saves, settings and caches are kept inside the app, in `SimiOS.app/Contents/Data`. Always update with
`install-macos.sh`: it moves that folder into the new version. Deleting the app deletes the saves.
Logs are in `~/Library/Logs/SimiOS`.

### Windows

`build.ps1 -Publish` (or the GitHub workflow) makes a self-contained build, the .NET runtime included, and, when
[Inno Setup 6](https://jrsoftware.org/isdl.php) is installed, the installer `SimiOS-Setup.exe`
(`Client/SimiOS/SimiOS.Windows/Installer/SimiOS.iss`).

The installer needs no administrator rights: SimiOS goes to `%LOCALAPPDATA%\Programs\SimiOS`, with your saves
and settings in its `Data` folder. Installing a new version keeps them; uninstalling asks whether to delete them.

### First start

SimiOS looks for The Sims 1 and asks you to pick the copy to use if it finds several, or to show it the folder.
A copy can also be given on the command line: `-path "/path/to/The Sims/"`.

## Building

- macOS: `dotnet build Client/SimiOS/SimiOS.Desktop/SimiOS.Desktop.csproj -c Release -r osx-arm64`, then
  `package-macos.sh` to make the app.
- Windows: `build.ps1` (`-Publish` for the release folder and the installer).

The objects imported from The Sims Online ship in `Client/SimiOS/SimiOS.Client/Content/TS1Extra`; the tools that
made them are kept outside this repository.

### Automated tests

Test runs use their own data folder, never the player's: `SIMIOS_USERDIR=<folder>` with `SIMIOS_TEST_NEWCITY=ud1`
(a fresh copy of the first neighbourhood), `SIMIOS_TEST_LOT=<house>` and `SIMIOS_TEST_SCRIPT=<file>` to play a
lot from a script, `SIMIOS_TEST_MENU=1` for the menus, `SIMIOS_TEST_NET=host|guest` for multiplayer, and
`SIMIOS_TEST_MOTIVES=max` so Sims don't tire during long runs. Logs and screenshots go to `SIMIOS_TEST_OUT`.

## Credits and licence

SimiOS is built on [FreeSO](https://github.com/riperiperi/FreeSO) and on the original The Sims 1 frontend by
[riperiperi](https://github.com/riperiperi), continued by [alexjyong](https://github.com/alexjyong), under the
Mozilla Public License 2.0 (see `FreeSO/LICENSE.md`).

- [sithtoast](https://github.com/sithtoast): Linux CI fix, expansion-pack catalog sorts, fixes for exceptions on
  lots with Sims, the automated test mode, catalog pictures for objects without one, detaching family members when
  deleting a family, the hillside car fix, the pet-naming text box and the headless lot runner.
- Eyedropper icon: [eyedropper](https://icons8.com/icon/78728/color-dropper) by [Icons8](https://icons8.com).
- Free Will icon: [Creativity And Resourcefulness](https://icons8.com/icon/13KBHI5xdOT3/creativity-and-resourcefulness) by [Icons8](https://icons8.com).
- Rain loop sound: Rubaoliva (CC0), [original file](https://freesound.org/s/624645/).
- Thunder sound: Raclure (CC0), [original file](https://freesound.org/s/458870/).

The Sims and The Sims Online are trademarks of Electronic Arts. SimiOS is not affiliated with Electronic Arts.
