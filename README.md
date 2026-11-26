# SimiOS

SimiOS is a fork of [Simitone](https://github.com/riperiperi/Simitone), running on the
[FreeSO](https://github.com/riperiperi/FreeSO) engine, to play The Sims 1 on macOS (Apple Silicon) and Windows.
It started from [alexjyong's macOS fork of Simitone](https://github.com/alexjyong/Simitone).

The engine, the simulation, the rendering and much of the interface are the work of the FreeSO and Simitone
teams. SimiOS adds its own changes on top (see below).

You need your own copy of The Sims 1 (Complete Collection or Legacy Collection). No game data from
Electronic Arts is included here.

## License

FreeSO and Simitone are released under the **Mozilla Public License 2.0** (MPL 2.0). SimiOS is distributed
under the same license:

- the files that come from FreeSO and Simitone remain under the MPL 2.0, with their original notices;
- SimiOS's changes to those files, and the files SimiOS adds, are under the MPL 2.0 too;
- the full text of the license is in [LICENSE.md](LICENSE.md) (and in [FreeSO/LICENSE.md](FreeSO/LICENSE.md)).

Under the MPL 2.0, this repository is the source code of the SimiOS releases: every build offered for download
is made from the code published here, at <https://github.com/VHSMODDING/SiOS>.

## What SimiOS changes

- macOS support: rendering on Apple GPUs and Retina displays, an app bundle that keeps its data inside it.
- A new start menu: named saves, city carousel, settings, interface themes, credits.
- Seasons and weather, car traffic, ageing (children grow up, elders pass away).
- Optional local network multiplayer: a shared city, live visits, one clock for every lot.
- A plumbob coloured by mood, French translations of the pie menus, UI changes.
- Updates from a signed manifest, a Windows installer.

## Building

- macOS: `Client/SimiOS/SimiOS.Desktop/Packaging/package-macos.sh`, then `install-macos.sh` (needs the .NET 9 SDK).
- Windows: `build.ps1 -Publish`, or the GitHub workflow in `.github/workflows/build.yml`.

## Credits

Thanks to Rhys Simpson (riperiperi) and everyone who worked on FreeSO and Simitone: without them, this work could
never have been done. The full list of contributors is on the
[FreeSO](https://github.com/riperiperi/FreeSO/graphs/contributors) and
[Simitone](https://github.com/riperiperi/Simitone/graphs/contributors) repositories, and in the game's credits.

SimiOS's weather and seasons are inspired by [Plumbob Engine](https://github.com/testinglol/plumbob-engine),
created by [testinglol](https://github.com/testinglol). Plumbob Engine is distributed under the MIT License;
its copyright and license notice is included in [Plumbob-Engine-MIT.txt](Client/SimiOS/SimiOS.Client/Content/Licenses/Plumbob-Engine-MIT.txt).

The Sims and The Sims Online are trademarks of Electronic Arts. SimiOS is not affiliated with or endorsed by
Electronic Arts.
