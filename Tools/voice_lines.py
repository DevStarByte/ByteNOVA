#!/usr/bin/env python3
"""Generate all ByteNOVA ship voice lines from Tools/voice_lines.json.

Uses the offline Piper TTS tool in ~/Develop/assets/tts.
Run from the project root:
    python3 Tools/voice_lines.py
"""
import json
import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "Tools" / "voice_lines.json"


def expand(path: str) -> str:
    return os.path.expanduser(path)


def synth(python: str, model: str, text: str, out: Path, length_scale: float) -> None:
    out.parent.mkdir(parents=True, exist_ok=True)
    cmd = [python, "-m", "piper", "-m", model, "-f", str(out), "--length-scale", str(length_scale)]
    subprocess.run(cmd, input=(text + "\n").encode("utf-8"), check=True)
    print(f"  {out.relative_to(ROOT)}  ({text})")


def main() -> int:
    spec = json.loads(DATA.read_text(encoding="utf-8"))
    python = expand(spec["piper_python"])
    voices_dir = expand(spec["voices_dir"])
    brands = spec["brands"]
    welcome = spec["welcome"]
    tutorial = spec.get("tutorial", [])
    npc = spec.get("npc", {})

    count = 0
    for brand, cfg in brands.items():
        model = os.path.join(voices_dir, cfg["voice"] + ".onnx")
        length_scale = float(cfg.get("length_scale", 1.0))
        for event, text in cfg["events"].items():
            out = ROOT / "Assets" / "Audio" / "Voice" / brand / f"{event}.wav"
            synth(python, model, text, out, length_scale)
            count += 1

    for ship_id, entry in welcome.items():
        brand = entry["brand"]
        cfg = brands[brand]
        model = os.path.join(voices_dir, cfg["voice"] + ".onnx")
        length_scale = float(cfg.get("length_scale", 1.0))
        out = ROOT / "Assets" / "Audio" / "Voice" / "welcome" / f"{ship_id}.wav"
        synth(python, model, entry["text"], out, length_scale)
        count += 1

    for entry in tutorial:
        model = os.path.join(voices_dir, entry["voice"] + ".onnx")
        length_scale = float(entry.get("length_scale", 1.0))
        out = ROOT / "Assets" / "Audio" / "Voice" / "tutorial" / f"{entry['file']}.wav"
        synth(python, model, entry["text"], out, length_scale)
        count += 1

    for npc_id, entry in npc.items():
        model = os.path.join(voices_dir, entry["voice"] + ".onnx")
        length_scale = float(entry.get("length_scale", 1.0))
        out = ROOT / "Assets" / "Audio" / "Voice" / "npc" / f"{npc_id}.wav"
        synth(python, model, entry["text"], out, length_scale)
        count += 1

    print(f"Generated {count} voice files.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
