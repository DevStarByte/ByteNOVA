#!/usr/bin/env bash
# Builds Trailer/ByteNOVA_trailer.mp4 and Trailer/ByteNOVA_trailer_poster.jpg from the project scenes.
#
#   Tools/make_trailer.sh              # full rebuild: render all shot frames, then build the video
#   Tools/make_trailer.sh --build-only # skip the render and rebuild the video from the frames in FRAMES_DIR
#   Tools/make_trailer.sh --no-clean   # keep the old frame files during the render (reuses unchanged shots)
#
# Environment overrides: GODOT (default: godot-mono), DISPLAY (default: :0), FRAMES_DIR (default: /tmp/trailer_frames),
#                        OUT (default: Trailer/ByteNOVA_trailer.mp4), WIDTH, HEIGHT.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

GODOT="${GODOT:-godot-mono}"
export DISPLAY="${DISPLAY:-:0}"
FRAMES_DIR="${FRAMES_DIR:-/tmp/trailer_frames}"
OUT="${OUT:-Trailer/ByteNOVA_trailer.mp4}"
WIDTH="${WIDTH:-1600}"
HEIGHT="${HEIGHT:-900}"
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

if [ "$BUILD_ONLY" -eq 0 ]; then
    command -v "$GODOT" >/dev/null || { echo "Godot not found: $GODOT (set GODOT=...)" >&2; exit 1; }
    if [ "$CLEAN" -eq 1 ]; then
        rm -rf "$FRAMES_DIR"
    fi
    mkdir -p "$FRAMES_DIR"
    echo "== 1/2 Rendering shot frames to $FRAMES_DIR (this takes about 9 minutes) =="
    set +e
    "$GODOT" --path "$ROOT" --disable-vsync --script Tools/trailer.gd -- "$FRAMES_DIR" "$WIDTH" "$HEIGHT" "$FPS"
    rc=$?
    set -e
    if [ "$rc" -ne 0 ]; then
        echo "Frame render failed (exit $rc). No video was built." >&2
        exit "$rc"
    fi
fi

echo "== 2/2 Compositing, soundtrack and encode =="
python3 Tools/build_trailer.py "$FRAMES_DIR" "$OUT"

echo "Done: $OUT"
echo "Poster: $(dirname "$OUT")/ByteNOVA_trailer_poster.jpg"
echo "Preview GIF: $(dirname "$OUT")/ByteNOVA_trailer_preview.gif"
if command -v ffprobe >/dev/null; then
    ffprobe -v error -show_entries format=duration,size:stream=codec_name,width,height,r_frame_rate -of default=nw=1 "$OUT"
fi
