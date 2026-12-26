#!/usr/bin/env bash
# Builds Trailer/ByteNOVA_trailer.mp4 and Trailer/ByteNOVA_trailer_poster.jpg from the project scenes, in full HD (1920x1080) by default.
# The MP4 is a local upload file for YouTube; it is not tracked in git (see .gitignore).
#
#   Tools/make_trailer.sh              # full rebuild in 1920x1080: render all shot frames, capture live shots, then build the video
#   Tools/make_trailer.sh --build-only # skip the render and rebuild the video from the frames in FRAMES_DIR
#   Tools/make_trailer.sh --no-clean   # keep the old frame files during the render (reuses unchanged shots)
#
# Environment overrides: GODOT (default: godot-mono), DISPLAY (default: :0), FRAMES_DIR (default: /tmp/trailer_frames),
#                        OUT (default: Trailer/ByteNOVA_trailer.mp4), WIDTH (default 1920), HEIGHT (default 1080).
#                        WIDTH=2560 HEIGHT=1440 for 2K, WIDTH=3840 HEIGHT=2160 for 4K (slower).
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

GODOT="${GODOT:-godot-mono}"
export DISPLAY="${DISPLAY:-:0}"
FRAMES_DIR="${FRAMES_DIR:-/tmp/trailer_frames}"
OUT="${OUT:-Trailer/ByteNOVA_trailer.mp4}"
WIDTH="${WIDTH:-1920}"
HEIGHT="${HEIGHT:-1080}"
FPS=30  # build_trailer.py is fixed at 30 fps

BUILD_ONLY=0
CLEAN=1
for arg in "$@"; do
    case "$arg" in
        --build-only) BUILD_ONLY=1 ;;
        --no-clean) CLEAN=0 ;;
        -h|--help) awk 'NR > 1 && /^set /{exit} NR > 1{sub(/^# ?/, ""); print}' "${BASH_SOURCE[0]}"; exit 0 ;;
        *) echo "Unknown option: $arg (try --help)" >&2; exit 2 ;;
    esac
done

mkdir -p "$(dirname "$OUT")"

# A temporary override.cfg sets the project's render size for the live captures (Movie Maker records at the
# project viewport size, not at --resolution, when the project stretches in canvas_items mode).
OVERRIDE="$ROOT/override.cfg"
OVERRIDE_BAK=""
cleanup_override() {
    if [ -n "$OVERRIDE_BAK" ] && [ -f "$OVERRIDE_BAK" ]; then mv -f "$OVERRIDE_BAK" "$OVERRIDE"; else rm -f "$OVERRIDE"; fi
}
if [ "$BUILD_ONLY" -eq 0 ]; then
    if [ -f "$OVERRIDE" ]; then OVERRIDE_BAK="${TMPDIR:-/tmp}/byte_nova_override_$$.cfg"; cp "$OVERRIDE" "$OVERRIDE_BAK"; fi
    trap cleanup_override EXIT
    printf '[display]\n\nwindow/size/viewport_width=%s\nwindow/size/viewport_height=%s\nwindow/size/mode=0\nwindow/size/borderless=true\n' "$WIDTH" "$HEIGHT" > "$OVERRIDE"
fi

if [ "$BUILD_ONLY" -eq 0 ]; then
    command -v "$GODOT" >/dev/null || { echo "Godot not found: $GODOT (set GODOT=...)" >&2; exit 1; }
    if [ "$CLEAN" -eq 1 ]; then
        rm -rf "$FRAMES_DIR"
    fi
    mkdir -p "$FRAMES_DIR"
    echo "== 1/2 Rendering ${WIDTH}x${HEIGHT} shot frames to $FRAMES_DIR (takes about 15-20 minutes on a fast GPU) =="
    set +e
    "$GODOT" --path "$ROOT" --disable-vsync --script Tools/trailer.gd -- "$FRAMES_DIR" "$WIDTH" "$HEIGHT" "$FPS"
    rc=$?
    set -e
    if [ "$rc" -ne 0 ]; then
        echo "Frame render failed (exit $rc). No video was built." >&2
        exit "$rc"
    fi
fi

if [ "$BUILD_ONLY" -eq 0 ]; then
    command -v "$GODOT" >/dev/null || { echo "Godot not found: $GODOT (set GODOT=...)" >&2; exit 1; }
    echo "== 1b/2 Capturing the battle shot at ${WIDTH}x${HEIGHT} =="
    BATTLE_TMP="${TMPDIR:-/tmp}/byte_nova_battle_$$"
    rm -rf "$BATTLE_TMP" && mkdir -p "$BATTLE_TMP"
    rm -f "$FRAMES_DIR"/battle_*.png
    set +e
    "$GODOT" --path "$ROOT" --disable-vsync --write-movie "$BATTLE_TMP/b.png" --fixed-fps 30 -- --trailer-battle=12
    rc=$?
    set -e
    if [ "$rc" -ne 0 ]; then
        echo "Battle capture failed (exit $rc). No video was built." >&2
        exit "$rc"
    fi
    # skip the first 3 frames (camera setup) and keep 11 s = 330 frames for Tools/build_trailer.py
    n=0
    for idx in $(seq 3 332); do
        src=$(printf "%s/b%08d.png" "$BATTLE_TMP" "$idx")
        [ -f "$src" ] || break
        cp "$src" "$(printf "%s/battle_%05d.png" "$FRAMES_DIR" "$n")"
        n=$((n + 1))
    done
    rm -rf "$BATTLE_TMP"
    if [ "$n" -ne 330 ]; then
        echo "Battle capture gave $n frames, expected 330. No video was built." >&2
        exit 1
    fi
fi

if [ "$BUILD_ONLY" -eq 0 ]; then
    command -v "$GODOT" >/dev/null || { echo "Godot not found: $GODOT (set GODOT=...)" >&2; exit 1; }
    echo "== 1c/2 Capturing the station interior shots at ${WIDTH}x${HEIGHT} =="
    INTERIOR_TMP="${TMPDIR:-/tmp}/byte_nova_interior_$$"
    rm -rf "$INTERIOR_TMP" && mkdir -p "$INTERIOR_TMP"
    rm -f "$FRAMES_DIR"/concourse_*.png "$FRAMES_DIR"/cantina_*.png
    set +e
    "$GODOT" --path "$ROOT" --disable-vsync --write-movie "$INTERIOR_TMP/i.png" --fixed-fps 30 -- --trailer-interior=9
    rc=$?
    set -e
    if [ "$rc" -ne 0 ]; then
        echo "Interior capture failed (exit $rc). No video was built." >&2
        exit "$rc"
    fi
    # skip the first 3 frames (camera setup): 135 frames concourse (4.5 s), then 105 frames cantina (3.5 s)
    n1=0
    for k in $(seq 0 134); do
        src=$(printf "%s/i%08d.png" "$INTERIOR_TMP" "$((k + 3))")
        [ -f "$src" ] || break
        cp "$src" "$(printf "%s/concourse_%05d.png" "$FRAMES_DIR" "$k")"
        n1=$((n1 + 1))
    done
    n2=0
    for k in $(seq 0 104); do
        src=$(printf "%s/i%08d.png" "$INTERIOR_TMP" "$((138 + k))")
        [ -f "$src" ] || break
        cp "$src" "$(printf "%s/cantina_%05d.png" "$FRAMES_DIR" "$k")"
        n2=$((n2 + 1))
    done
    rm -rf "$INTERIOR_TMP"
    if [ "$n1" -ne 135 ] || [ "$n2" -ne 105 ]; then
        echo "Interior capture gave $n1 concourse and $n2 cantina frames (expected 135 and 105). No video was built." >&2
        exit 1
    fi
fi

echo "== 2/2 Compositing, soundtrack and encode at ${WIDTH}x${HEIGHT} =="
python3 Tools/build_trailer.py "$FRAMES_DIR" "$OUT"

echo "Done: $OUT"
echo "Poster: $(dirname "$OUT")/ByteNOVA_trailer_poster.jpg"
echo "Preview GIF: $(dirname "$OUT")/ByteNOVA_trailer_preview.gif"
if command -v ffprobe >/dev/null; then
    ffprobe -v error -show_entries format=duration,size:stream=codec_name,width,height,r_frame_rate -of default=nw=1 "$OUT"
fi
