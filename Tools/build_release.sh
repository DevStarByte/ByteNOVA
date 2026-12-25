#!/usr/bin/env bash
# Builds release exports for Linux x86_64 and Windows x86_64 into build/linux and build/windows.
# Needs Godot 4.8 Mono (godot-mono), .NET 10 SDK or newer, and the Godot 4.8 Mono export templates.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

GODOT="${GODOT:-godot-mono}"
GODOT_VERSION="4.8.stable.mono"
TEMPLATE_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/godot/export_templates/$GODOT_VERSION"
LINUX_TEMPLATE="$TEMPLATE_DIR/linux_release.x86_64"
WINDOWS_TEMPLATE="$TEMPLATE_DIR/windows_release_x86_64.exe"

if ! command -v "$GODOT" >/dev/null 2>&1; then
  echo "ERROR: Godot Mono not found ('$GODOT'). Install Godot 4.8 Mono or set GODOT=/path/to/godot-mono." >&2
  exit 1
fi

if [ ! -f "$LINUX_TEMPLATE" ] || [ ! -f "$WINDOWS_TEMPLATE" ]; then
  cat >&2 <<EOF
ERROR: Godot $GODOT_VERSION export templates are missing.
Expected files in: $TEMPLATE_DIR
  linux_release.x86_64
  windows_release_x86_64.exe

Install them in one of these ways:
  1. In the Godot editor: Editor > Manage Export Templates... > Download and Install.
  2. Download the Mono export templates for Godot 4.8-stable from
       https://godotengine.org/download/archive/4.8-stable/
     and unpack Godot_v4.8-stable_mono_export_templates.tpz into:
       $TEMPLATE_DIR
EOF
  exit 1
fi

for file in export_presets.cfg ByteNOVA.sln ByteNOVA.csproj steam_appid.txt \
            Assets/Branding/icon_512.png Assets/Branding/icon.ico; do
  if [ ! -f "$file" ]; then
    echo "ERROR: required file is missing: $file" >&2
    exit 1
  fi
done

echo "== Importing project =="
mkdir -p build
if ! "$GODOT" --headless --path . --import > build/import.log 2>&1; then
  echo "ERROR: Godot import failed. Log: build/import.log" >&2
  tail -n 30 build/import.log >&2
  exit 1
fi

rm -rf build/linux build/windows
mkdir -p build/linux build/windows

export_platform() {
  local preset="$1" output="$2" log="$3"
  echo "== Exporting $preset -> $output =="
  if ! "$GODOT" --headless --path . --export-release "$preset" "$output" > "$log" 2>&1; then
    echo "ERROR: Godot export failed for $preset. Log: $log" >&2
    tail -n 40 "$log" >&2
    exit 1
  fi
}

fail() { echo "ERROR: $*" >&2; exit 1; }

export_platform "Linux" "build/linux/ByteNOVA.x86_64" "build/export-linux.log"
export_platform "Windows" "build/windows/ByteNOVA.exe" "build/export-windows.log"

LINUX_DATA="build/linux/data_ByteNOVA_linuxbsd_x86_64"
WINDOWS_DATA="build/windows/data_ByteNOVA_windows_x86_64"

# Files that must be present next to the game assembly (C# runtime output).
for file in "$LINUX_DATA/ByteNOVA.dll" "$LINUX_DATA/Steamworks.NET.dll" "$LINUX_DATA/DiscordRPC.dll" "$LINUX_DATA/libsteam_api.so"; do
  [ -f "$file" ] || fail "missing Linux build file: $file"
done
for file in "$WINDOWS_DATA/ByteNOVA.dll" "$WINDOWS_DATA/Steamworks.NET.dll" "$WINDOWS_DATA/DiscordRPC.dll" "$WINDOWS_DATA/steam_api64.dll"; do
  [ -f "$file" ] || fail "missing Windows build file: $file"
done
[ -f build/linux/ByteNOVA.x86_64 ] && [ -f build/linux/ByteNOVA.pck ] || fail "missing Linux executable or pack"
[ -f build/windows/ByteNOVA.exe ] && [ -f build/windows/ByteNOVA.pck ] || fail "missing Windows executable or pack"

# Each build must carry only its own Valve native library.
[ ! -e "$LINUX_DATA/steam_api64.dll" ] || fail "Windows Steam library found in the Linux build"
[ ! -e "$WINDOWS_DATA/libsteam_api.so" ] || fail "Linux Steam library found in the Windows build"

# steam_appid.txt and the icon go next to the executable.
for dir in build/linux build/windows; do
  cp steam_appid.txt "$dir/steam_appid.txt"
  cp Assets/Branding/icon_512.png "$dir/icon.png"
done
cp Assets/Branding/icon.ico build/windows/icon.ico

# The Data folder must be inside the exported pack (it is not imported as a resource).
while IFS= read -r file; do
  grep -aq "$file" build/linux/ByteNOVA.pck || fail "Data file missing from the pack: $file"
  grep -aq "$file" build/windows/ByteNOVA.pck || fail "Data file missing from the pack: $file"
done < <(find Data -type f -name '*.json' | sort)

echo "== Release builds OK =="
echo "Linux:   build/linux/ByteNOVA.x86_64"
echo "Windows: build/windows/ByteNOVA.exe"
