# Build & Sandbox (macOS)

How to build SimiOS into a `.app` and how to launch an isolated test sandbox
that does **not** touch your real save.

All paths are relative to the repository root (`SimiOS-macOS/`).

## Prerequisites

- Apple Silicon Mac (osx-arm64)
- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- A copy of *The Sims 1* installed somewhere (Complete / Legacy Collection)

## Build the `.app`

```sh
Client/SimiOS/SimiOS.Desktop/Packaging/package-macos.sh
```

What it does:

- `dotnet build` in `Release` for `osx-arm64`
- bundles the .NET runtime inside the app so no system install is needed
- patches MonoGame for Retina / HiDPI
- rewrites `Info.plist` (`CFBundleName`, `NSHighResolutionCapable`, etc.)

Output:
```
Client/SimiOS/SimiOS.Desktop/bin/Release/net9.0/osx-arm64/SimiOS.Desktop.app
```

If `dotnet` is not on your `PATH`, or you want a specific SDK:

```sh
DOTNET_BIN=/opt/homebrew/opt/dotnet@9/bin/dotnet \
DOTNET_RUNTIME_ROOT=/opt/homebrew/opt/dotnet@9/libexec \
Client/SimiOS/SimiOS.Desktop/Packaging/package-macos.sh
```

## Install into `~/Applications`

```sh
Client/SimiOS/SimiOS.Desktop/Packaging/install-macos.sh
```

- Installs as `~/Applications/SimiOS.app`.
- Keeps your save: the installer moves `Contents/Data` from the old bundle
  into the new one before replacing it.
- The previous build is kept as `SimiOS.previous.app` as a safety net.
- The game must be closed; the script refuses otherwise.

To install elsewhere:
```sh
Client/SimiOS/SimiOS.Desktop/Packaging/install-macos.sh /some/other/dir
```

## Launch the test sandbox

The sandbox runs the installed app with:

- a **separate user folder** (`SIMIOS_USERDIR`) so your real save is untouched;
- a fresh **city** created on first launch (`SIMIOS_TEST_NEWCITY`);
- motives **kept at max** (`SIMIOS_TEST_MOTIVES=max`) so long sessions don't
  starve or exhaust the household.

One-liner:

```sh
SIMIOS_USERDIR="$HOME/Library/Application Support/SimiOS-sandbox-ud1" \
SIMIOS_TEST_NEWCITY=ud1 \
SIMIOS_TEST_MOTIVES=max \
"$HOME/Applications/SimiOS.app/Contents/MacOS/SimiOS"
```

Rules:

- Do **not** use the Finder / `open -a SimiOS` to launch the sandbox: that
  spawns the app without the env vars and it would write to your real save.
- Each `SIMIOS_USERDIR` is independent: pick a different one (`ud2`, …) to
  run several sandboxes side by side (useful for LAN multiplayer tests, where
  one process hosts and another joins on the same machine).
- Delete the sandbox folder to reset:
  `rm -rf "$HOME/Library/Application Support/SimiOS-sandbox-ud1"`.

### Other useful env vars

See `Client/SimiOS/SimiOS.Client/Utils/TestMode.cs` for the full list.
Frequently used:

| Variable                  | Effect                                           |
| ------------------------- | ------------------------------------------------ |
| `SIMIOS_TEST_MOTIVES=max` | Household motives stay at 100                    |
| `SIMIOS_TEST_CITYSPEED=3` | Faster city clock for long multiplayer tests    |
| `SIMIOS_TEST_NET=host`    | Start as LAN host on launch                      |
| `SIMIOS_TEST_NET=guest`   | Auto-join a LAN host                             |
| `SIMIOS_TEST_NET=guest2`  | Auto-join as a second guest in a third sandbox   |
| `SIMIOS_TEST_LOT=<n>`     | Auto-open lot number `<n>`                       |

## Typical dev loop

```sh
# 1. edit code
# 2. rebuild + reinstall
Client/SimiOS/SimiOS.Desktop/Packaging/package-macos.sh
Client/SimiOS/SimiOS.Desktop/Packaging/install-macos.sh
# 3. launch the sandbox (real save untouched)
SIMIOS_USERDIR="$HOME/Library/Application Support/SimiOS-sandbox-ud1" \
  SIMIOS_TEST_NEWCITY=ud1 SIMIOS_TEST_MOTIVES=max \
  "$HOME/Applications/SimiOS.app/Contents/MacOS/SimiOS"
```
