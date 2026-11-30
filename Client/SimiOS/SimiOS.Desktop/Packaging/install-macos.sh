#!/bin/sh
# Installs the built SimiOS.app into ~/Applications (or the folder given as $1), keeping the player's data.
#
# SimiOS keeps saves, settings and caches inside its own app (SimiOS.app/Contents/Data), so replacing the
# app would lose them: the new app takes over the installed one's Contents/Data before taking its place.
# The previous app is kept as SimiOS.previous.app until the next install.
# The game must be closed.
set -eu

script_dir="$(cd "$(dirname "$0")" && pwd)"
repo_root="$(cd "$script_dir/../../../.." && pwd)"
built="$repo_root/Client/SimiOS/SimiOS.Desktop/bin/Release/net9.0/osx-arm64/SimiOS.Desktop.app"
dest_dir="${1:-$HOME/Applications}"
dest="$dest_dir/SimiOS.app"
staging="$dest_dir/.SimiOS.staging.app"
previous="$dest_dir/SimiOS.previous.app"

if [ ! -d "$built" ]; then
    echo "No built app at $built: run package-macos.sh first." >&2
    exit 1
fi
if pgrep -f "SimiOS.app/Contents/MacOS" >/dev/null 2>&1; then
    echo "SimiOS is running: close the game first." >&2
    exit 1
fi

mkdir -p "$dest_dir"
rm -rf "$staging"
ditto "$built" "$staging"
rm -rf "$staging/Contents/Data"

if [ -d "$dest" ]; then
    # Copy before moving anything so an interrupted installation leaves the current app intact.
    if [ -d "$dest/Contents/Data" ]; then
        ditto "$dest/Contents/Data" "$staging/Contents/Data"
    fi
    rm -rf "$previous"
    mv "$dest" "$previous"
fi
if ! mv "$staging" "$dest"; then
    if [ -d "$previous" ] && [ ! -e "$dest" ]; then mv "$previous" "$dest"; fi
    echo "Installation failed; previous application restored when possible." >&2
    exit 1
fi
echo "Installed $dest"
if [ -d "$dest/Contents/Data" ]; then echo "Player data kept: $dest/Contents/Data"; fi
