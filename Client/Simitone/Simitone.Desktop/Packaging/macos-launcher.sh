#!/bin/sh
# Run the bundled .NET runtime so Simitone does not require a system-wide
# .NET installation on an Apple Silicon Mac.
set -eu

bundle_root="$(cd "$(dirname "$0")/.." && pwd)"
log_dir="$HOME/Library/Logs/Simitone"
mkdir -p "$log_dir"
exec >>"$log_dir/launcher.log" 2>&1
echo "--- Simitone launch $(date) ---"

# The native .NET host stays in Contents/MacOS so Eto can identify this
# process as a real macOS application bundle and present native windows.
export DOTNET_ROOT="$bundle_root/Resources/dotnet"
export DOTNET_MULTILEVEL_LOOKUP=0
exec "$bundle_root/MacOS/Simitone.bin" "$@"
