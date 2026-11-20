#!/bin/sh
# Publishes a SimiOS update into the server folder, ready to upload.
#
#   Client/SimiOS/SimiOS.Desktop/Packaging/publish-update.sh 1.0.1 "Notes en français" "Notes in English"
#
# It sets the version in SimiOSVersion.cs, builds and packages the Mac app, then puts in UPDATE_DIR:
#   SimiOS-1.0.1-mac.zip        the app (players' saves are never in it)
#   SimiOS-Setup-1.0.1.exe      the Windows installer, if you give it: WIN_SETUP=/path/to/SimiOS-Setup-1.0.1.exe
#                               (built by the GitHub workflow or build.ps1 -Publish from the same version)
#   SimiOS-1.0.1-windows.zip    Windows as a folder to unzip (built here; WIN_ZIP=0 to skip): offered on the site
#                               when there is no installer (the game's updates on Windows need the installer)
#   latest.json                 the version, notes, and each file's size and SHA-256
#   latest.json.sig             latest.json signed with your private key (~/.simios/update-key.pem)
# Older packages are removed from the folder. Then upload the folder's contents to the server
# (www.lutralink.com/UpdateSimiOS/): every SimiOS checks it at launch and offers the update.
#
# Keep ~/.simios/update-key.pem safe (and backed up): without it, no update can be published for the copies
# already installed, and anyone with it could publish one.
set -eu

version="${1:?usage: publish-update.sh <version> [notes_fr] [notes_en]}"
notes_fr="${2:-}"
notes_en="${3:-$notes_fr}"
update_dir="${UPDATE_DIR:-$HOME/Documents/DEV/Serveur/lutralink.com/UpdateSimiOS}"
key="${UPDATE_KEY:-$HOME/.simios/update-key.pem}"
win_setup="${WIN_SETUP:-}"
win_zip="${WIN_ZIP:-1}"

script_dir="$(cd "$(dirname "$0")" && pwd)"
repo_root="$(cd "$script_dir/../../../.." && pwd)"
dotnet="${DOTNET_BIN:-$HOME/.dotnet-simios/dotnet}"
[ -x "$dotnet" ] || dotnet="dotnet"

[ -f "$key" ] || { echo "No signing key at $key" >&2; exit 1; }
mkdir -p "$update_dir"

# 1. the version, in the game
version_file="$repo_root/Client/SimiOS/SimiOS.Client/SimiOSVersion.cs"
sed -i '' "s/public const string Current = \"[^\"]*\";/public const string Current = \"$version\";/" "$version_file"
grep -q "Current = \"$version\"" "$version_file" || { echo "Could not set the version in $version_file" >&2; exit 1; }

# 2. Windows, as a zipped folder (self-contained: the .NET runtime included), built first: the Mac build after it
#    restores its own targets
win_zip_file=""
rm -f "$update_dir"/SimiOS-*-windows.zip
if [ "$win_zip" = "1" ]; then
    win_out="$(mktemp -d)/SimiOS"
    "$dotnet" publish "$repo_root/Client/SimiOS/SimiOS.Windows/SimiOS.Windows.csproj" -c Release -r win-x64 --self-contained true \
        -p:EnableWindowsTargeting=true -p:RestoreIgnoreFailedSources=true -o "$win_out" >/dev/null
    # what SimiOS never uses (TSO online data, other platforms, translations of the .NET libraries), as the Windows release does
    for d in Content/Objects Content/Patch Content/Avatar Content/MeshReplace Content/iOS Content/Cities Content/Blueprints DatabaseScripts MailTemplates IDERes \
             ru ja fr de it pl ko es pt-BR tr cs zh-Hans zh-Hant sv ro hu; do rm -rf "${win_out:?}/$d"; done
    if [ -d "$win_out/runtimes" ]; then
        for r in "$win_out"/runtimes/*; do case "$(basename "$r")" in win|win-x64) ;; *) rm -rf "$r" ;; esac; done
    fi
    win_zip_file="SimiOS-$version-windows.zip"
    ditto -c -k --norsrc --keepParent "$win_out" "$update_dir/$win_zip_file"
    rm -rf "$(dirname "$win_out")"
fi

# 3. the Mac app
"$dotnet" build "$repo_root/Client/SimiOS/SimiOS.Desktop/SimiOS.Desktop.csproj" -c Release -r osx-arm64 -p:RestoreIgnoreFailedSources=true >/dev/null
DOTNET_BIN="$dotnet" DOTNET_ROOT="$(dirname "$dotnet")" "$script_dir/package-macos.sh" >/dev/null
built="$repo_root/Client/SimiOS/SimiOS.Desktop/bin/Release/net9.0/osx-arm64/SimiOS.Desktop.app"
staging="$(mktemp -d)"
ditto "$built" "$staging/SimiOS.app"
rm -rf "$staging/SimiOS.app/Contents/Data"
mac_zip="SimiOS-$version-mac.zip"
rm -f "$update_dir"/SimiOS-*-mac.zip
ditto -c -k --sequesterRsrc --keepParent "$staging/SimiOS.app" "$update_dir/$mac_zip"
rm -rf "$staging"

# 4. the Windows installer (only one built from this same version, or Windows players would be offered it again and again)
win_file=""
if [ -n "$win_setup" ]; then
    win_file="SimiOS-Setup-$version.exe"
    rm -f "$update_dir"/SimiOS-Setup-*.exe
    cp "$win_setup" "$update_dir/$win_file"
else
    rm -f "$update_dir"/SimiOS-Setup-*.exe
fi

# 5. latest.json, then its signature
python3 - "$update_dir" "$version" "$mac_zip" "$win_file" "$notes_fr" "$notes_en" "$win_zip_file" <<'EOF'
import hashlib, json, os, sys, datetime
folder, version, mac, win, fr, en, winzip = sys.argv[1:8]
def pkg(name, key):
    if not name: return None
    path = os.path.join(folder, name)
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""): h.update(block)
    # downloaded through the server's gate (simios/get.php): direct links to the files are refused
    return {"file": name, "size": os.path.getsize(path), "sha256": h.hexdigest(), "url": "../simios/get.php?f=" + key}
manifest = {"version": version, "date": datetime.date.today().isoformat(), "notes_fr": fr, "notes_en": en,
            "mac": pkg(mac, "mac"), "windows": pkg(win, "windows"), "windows_zip": pkg(winzip, "windows_zip")}
open(os.path.join(folder, "latest.json"), "w", encoding="utf-8").write(json.dumps(manifest, ensure_ascii=False, indent=1))
EOF
work="$(mktemp -d)"
openssl dgst -sha256 -sign "$key" -out "$work/sig.der" "$update_dir/latest.json"
base64 -i "$work/sig.der" | tr -d '\n' > "$update_dir/latest.json.sig"
# check the signature as the game will
openssl ec -in "$key" -pubout -out "$work/pub.pem" 2>/dev/null
openssl dgst -sha256 -verify "$work/pub.pem" -signature "$work/sig.der" "$update_dir/latest.json" >/dev/null \
    || { echo "The signature does not verify" >&2; rm -rf "$work"; exit 1; }
rm -rf "$work"

echo "SimiOS $version is ready in $update_dir:"
ls -la "$update_dir"
echo
echo "Upload these files to the server (www.lutralink.com/UpdateSimiOS/), then commit the version change in SimiOSVersion.cs."
