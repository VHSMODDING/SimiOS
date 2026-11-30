#!/bin/sh
# Produce a Finder-launchable, Apple-Silicon SimiOS app (SimiOS.Desktop.app) after a Release build.
# Usage (from the repository root):
#   DOTNET_BIN=/path/to/dotnet DOTNET_RUNTIME_ROOT=/path/to/dotnet-sdk \
#     Client/SimiOS/SimiOS.Desktop/Packaging/package-macos.sh
set -eu

repo_root=$(CDPATH= cd -- "$(dirname -- "$0")/../../../.." && pwd)
project="$repo_root/Client/SimiOS/SimiOS.Desktop/SimiOS.Desktop.csproj"
app="$repo_root/Client/SimiOS/SimiOS.Desktop/bin/Release/net9.0/osx-arm64/SimiOS.Desktop.app"
dotnet_bin=${DOTNET_BIN:-dotnet}
runtime_root=${DOTNET_RUNTIME_ROOT:-}

if [ -z "$runtime_root" ]; then
    runtime_path=$("$dotnet_bin" --list-runtimes | sed -n 's/^Microsoft.NETCore.App 9\.[^ ]* \[\(.*\)\]$/\1/p' | head -n 1)
    if [ -z "$runtime_path" ]; then echo "Cannot locate the .NET 9 runtime; install it or set DOTNET_RUNTIME_ROOT." >&2; exit 1; fi
    runtime_root=$(CDPATH= cd -- "$runtime_path/../.." && pwd)
fi

# The desktop bundle copies project references from their non-RID Release
# outputs. Build the client explicitly before --no-dependencies so the app
# never packages a stale SimiOS.Client.dll.
"$dotnet_bin" build "$repo_root/Client/SimiOS/SimiOS.Client/SimiOS.Client.csproj" -c Release --no-restore \
    -m:1 -nodeReuse:false -p:UseSharedCompilation=false -p:RestoreIgnoreFailedSources=true

"$dotnet_bin" build "$project" -c Release -r osx-arm64 --no-restore \
    --no-dependencies -m:1 -nodeReuse:false -p:UseSharedCompilation=false \
    -p:RestoreIgnoreFailedSources=true

macos="$app/Contents/MacOS"
resources="$app/Contents/Resources"
test -d "$macos"
test -x "$runtime_root/dotnet"
if ! ls -d "$runtime_root"/shared/Microsoft.NETCore.App/9.* >/dev/null 2>&1; then
    echo "The bundled runtime must include Microsoft.NETCore.App 9.x: $runtime_root" >&2
    exit 1
fi

# Eto overwrites the executable during every build. Preserve it for debugging,
# then install our launcher which uses the runtime embedded in this bundle.
cp "$repo_root/Client/SimiOS/SimiOS.Desktop/bin/Release/net9.0/osx-arm64/SimiOS" "$macos/SimiOS.bin"
chmod 755 "$macos/SimiOS.bin"
cp "$repo_root/Client/SimiOS/SimiOS.Desktop/Packaging/macos-launcher.sh" "$macos/SimiOS"
chmod 755 "$macos/SimiOS"

mkdir -p "$resources/dotnet" "$resources/Content"
cp -R "$runtime_root/host" "$runtime_root/shared" "$runtime_root/dotnet" "$resources/dotnet/"
if [ ! -L "$macos/Content" ]; then
    rm -rf "$resources/Content"
    ditto "$macos/Content" "$resources/Content"
    # Data folders such as english.dir look like broken bundles to codesign when
    # they sit in Contents/MacOS. The game still reads "Content/" from there.
    rm -rf "$macos/Content"
    ln -s ../Resources/Content "$macos/Content"
fi

# MonoGame DesktopGL exposes SDL's HiDPI flag but does not add it when it
# creates the macOS window. Patch the bundled framework so the GL drawable is
# allocated at the Retina backing resolution while the window remains in
# logical points.
"$dotnet_bin" run --project "$repo_root/Client/SimiOS/SimiOS.Desktop/Packaging/MonoGameHiDpiPatcher/MonoGameHiDpiPatcher.csproj" \
    -- "$macos/MonoGame.Framework.dll"
mkdir -p "$macos/Monogame/MacOS"
cp "$macos/MonoGame.Framework.dll" "$macos/Monogame/MacOS/MonoGame.Framework.dll"
plutil -replace NSHighResolutionCapable -bool YES "$app/Contents/Info.plist"
# Don't let macOS try to restore windows on next launch. SDL/MonoGame does not
# participate in Cocoa window restoration, so when it exits macOS treats the
# missing restore as a crash and shows "unexpectedly quit while reopening
# windows" on the next launch, even after a clean quit.
plutil -replace NSQuitAlwaysKeepsWindows -bool NO "$app/Contents/Info.plist"
# The game's name, as the Finder, the Dock and the menu bar show it.
plutil -replace CFBundleName -string "SimiOS" "$app/Contents/Info.plist"
plutil -replace CFBundleDisplayName -string "SimiOS" "$app/Contents/Info.plist"
# SimiOS's icon (Finder, Dock, Launchpad)
cp "$repo_root/Client/SimiOS/SimiOS.Desktop/Packaging/SimiOS.icns" "$resources/Icon.icns"
plutil -replace CFBundleIconFile -string "Icon.icns" "$app/Contents/Info.plist"
# the running game's Dock icon comes from the window icon (SDL): the same picture
cp "$repo_root/Client/SimiOS/SimiOS.Desktop/Packaging/Icon.bmp" "$macos/Icon.bmp"

# MonoGame's macOS native libraries are not copied by the framework pack.
package_root=${NUGET_PACKAGES:-"$HOME/.nuget/packages"}
openal="$package_root/monogame.library.openal/1.23.1.10/runtimes/osx/native/libopenal.dylib"
if [ -f "$openal" ]; then cp "$openal" "$macos/"; fi

# Both the engine and MonoGame use SDL, under different library names.
if [ -f "$macos/libSDL2-2.0.0.dylib" ]; then
    ln -sf libSDL2-2.0.0.dylib "$macos/libSDL2.dylib"
fi

test -x "$macos/SimiOS.bin"
test -f "$resources/Content/OGL/Effects/2DWorldBatch.xnb"

# macOS refuses to open an unsigned bundle from the Finder ("damaged or
# incomplete"). Sign it ad hoc, after every change to its contents.
xattr -cr "$app"
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"

echo "Packaged: $app"
