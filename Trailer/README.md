# ByteNOVA trailer

`ByteNOVA_trailer.mp4` is built from the project's own scenes by two tools in `Tools/`.
Nothing in it is hand-edited footage. Rebuild it after scene or model changes.

## Files

- `ByteNOVA_trailer.mp4`: 1600x900, 30 fps, 46.1 s, H.264 + AAC stereo.
- `ByteNOVA_trailer_poster.jpg`: hangar shot with its title card.
- `ByteNOVA_trailer_preview.gif`: small silent looping preview (480 px, 8 fps) for the main README. The build makes it from the MP4.

## Rebuild

Run this one command from the repository root:

    Tools/make_trailer.sh

It renders all shot frames (about 9 minutes on the RTX 3070; needs a display) and then builds the video, poster and GIF preview
(about 1 minute; needs Python with numpy and Pillow, and ffmpeg). Options:

- `Tools/make_trailer.sh --no-clean`: keep the old frame files during the render.
- `Tools/make_trailer.sh --build-only`: skip the render and rebuild the video from the frames in `/tmp/trailer_frames`.
- `Tools/make_trailer.sh --help`: show usage and the environment variables (`GODOT`, `DISPLAY`, `FRAMES_DIR`, `OUT`, `WIDTH`, `HEIGHT`).

The two steps can also be run by hand:

    rm -rf /tmp/trailer_frames && mkdir -p /tmp/trailer_frames
    DISPLAY=:0 godot-mono --path . --disable-vsync --script Tools/trailer.gd -- /tmp/trailer_frames 1600 900 30
    python3 Tools/build_trailer.py /tmp/trailer_frames Trailer/ByteNOVA_trailer.mp4

To check one shot before a full render, add `stills` and a shot name at the end of the render command:

    DISPLAY=:0 godot-mono --path . --disable-vsync --script Tools/trailer.gd -- /tmp/trailer_frames 1600 900 30 stills shot=hangar

To re-render one changed shot into the existing frames folder, use `shot=<name>` without `stills`, then run step 2.
A full re-render is only needed when the shot length or order in `SHOTS` changes.

## Shots

| Shot       | Length | Content |
|------------|--------|---------|
| highport   | 7.0 s  | Veyra Highport orbit, opening title |
| highport2  | 4.5 s  | Highport rear side and west wing |
| ores       | 5.0 s  | Ores Mining Outpost |
| kessin     | 5.0 s  | Kessin Claim |
| aurax      | 5.0 s  | Aurax Refinery |
| kestrel    | 2.4 s  | Kestrel Mk I |
| petrel     | 2.4 s  | Petrel GS-1 |
| thel       | 2.8 s  | Nym, Vesh and Orru |
| hangar     | 6.0 s  | Highport hangar with Kestrel and Tinker on the pads |
| space      | 6.0 s  | Starfield end card |

Camera moves are in `Tools/trailer.gd`; title text and timing, the soundtrack and letterbox are in
`Tools/build_trailer.py`. `Tools/make_trailer.sh` runs both steps as one command. See TD-107 in `Documentation/TECHNICAL_DECISIONS.md`.
