#!/usr/bin/env python3
"""Builds the ByteNOVA trailer from the raw shot frames rendered by Tools/trailer.gd.

Steps: build the soundtrack (procedural, numpy), composite titles and cuts on the frames, save a poster and encode
H.264/AAC MP4 with ffmpeg.  Run from the repo root after Tools/trailer.gd:

    python3 Tools/build_trailer.py [FRAMES_DIR] [OUT_MP4]

Defaults: FRAMES_DIR=/tmp/trailer_frames, OUT_MP4=Trailer/ByteNOVA_trailer.mp4.
Output size follows the input frames (4K 3840x2160, 1440p or 1080p); the card layout is drawn on a 1600x900
reference canvas and resampled, and the letterbox bars scale with the frame height.
"""
import glob
import math
import os
import subprocess
import sys
import wave

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FRAMES = sys.argv[1] if len(sys.argv) > 1 else "/tmp/trailer_frames"
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(ROOT, "Trailer", "ByteNOVA_trailer.mp4")
POSTER = os.path.join(os.path.dirname(OUT), "ByteNOVA_trailer_poster.jpg")

REF_W, REF_H, FPS = 1600, 900, 30   # card layout is drawn on this reference canvas, then scaled to the frames
REF_BAR = 104                       # letterbox bars on the reference canvas, 2.3:1 picture
W, H, BAR = REF_W, REF_H, REF_BAR   # set in main() from the frame size (1600x900, 2560x1440, 3840x2160, ...)
LOOK = os.environ.get("TRAILER_LOOK", "1") != "0"   # cinematic finish (bloom, grade, vignette, grain); 0 turns it off
XF = 9                         # crossfade frames at each cut
FADE_IN, FADE_OUT = 18, 27     # global frames
SR = 48000

SUNLIGHT = (242, 235, 221)
SHADOW = (152, 161, 172)
VEYRA = (90, 128, 160)
DIM = (122, 130, 140)

SANS = "/usr/share/fonts/Adwaita/AdwaitaSans-Regular.ttf"
MONO = "/usr/share/fonts/Adwaita/AdwaitaMono-Regular.ttf"
if not os.path.exists(MONO):
    MONO = "/usr/share/fonts/noto/NotoSansMono-Regular.ttf"
if not os.path.exists(SANS):
    SANS = "/usr/share/fonts/TTF/CaskaydiaCoveNerdFont-Light.ttf"

# shot order and lengths, same as Tools/trailer.gd
# ("battle" and the two station-interior shots are captured from the live game: Tools/make_trailer.sh runs godot with
# --trailer-battle and --trailer-interior under Movie Maker)
SHOTS = [("highport", 7.0), ("highport2", 4.5), ("ores", 5.0), ("kessin", 5.0), ("aurax", 5.0),
         ("kestrel", 2.4), ("petrel", 2.4), ("thel", 2.8), ("battle", 11.0), ("concourse", 4.5), ("cantina", 3.5),
         ("hangar", 6.0), ("space", 6.0)]

# title cards per shot: (text, kind, y) - kind: title | sub | tag ; t_in, t_out relative to shot start
CARDS = {
    "highport": {"t_in": 1.1, "t_out": 5.3, "fade": 0.55, "center": True, "items": [
        ("ByteNOVA", "brand", 318),
        ("A HARD SCI-FI SPACE SIMULATION", "sub", 502),
    ]},
    "ores": {"t_in": 0.45, "t_out": 4.35, "fade": 0.45, "items": [
        ("ORES MINING OUTPOST", "title", 618),
        ("ORE SILOS  ·  SMELTING HALL  ·  TRADING CONCOURSE", "sub", 692),
    ]},
    "kessin": {"t_in": 0.45, "t_out": 4.35, "fade": 0.45, "items": [
        ("KESSIN CLAIM", "title", 618),
        ("ASTEROID MINING CLAIM  ·  DRILL DERRICK  ·  CONVEYOR", "sub", 692),
    ]},
    "aurax": {"t_in": 0.45, "t_out": 4.35, "fade": 0.45, "items": [
        ("AURAX REFINERY", "title", 618),
        ("TANK FARM  ·  FRACTIONATION COLUMNS  ·  FLARE STACK", "sub", 692),
    ]},
    "kestrel": {"t_in": 0.3, "t_out": 2.15, "fade": 0.3, "items": [
        ("KESTREL MK I   ·   HALDEN ORBITAL WORKS", "tag", 666),
    ]},
    "petrel": {"t_in": 0.3, "t_out": 2.15, "fade": 0.3, "items": [
        ("PETREL GS-1   ·   HALDEN ORBITAL WORKS", "tag", 666),
    ]},
    "thel": {"t_in": 0.35, "t_out": 2.55, "fade": 0.3, "center": True, "items": [
        ("21 SHIPS. ONE UNIVERSE.", "title", 330),
        ("NYM  ·  VESH  ·  ORRU   —   THEL HIVE-FLEET", "sub", 408),
    ]},
    "battle": {"t_in": 0.6, "t_out": 9.9, "fade": 0.5, "items": [
        ("PIRATES IN THE BELT", "title", 618),
        ("REAL AI PILOTS  ·  GUNS AND PLASMA  ·  SHIELD HITS", "sub", 692),
    ]},
    "concourse": {"t_in": 0.5, "t_out": 3.9, "fade": 0.45, "items": [
        ("WALK THE STATION", "title", 618),
        ("CONCOURSE  ·  OPERATIONS BOARD  ·  TRADE TERMINAL", "sub", 692),
    ]},
    "cantina": {"t_in": 0.4, "t_out": 3.0, "fade": 0.4, "items": [
        ("THE LONG HAUL CANTINA   ·   VEYRA HIGHPORT", "tag", 666),
    ]},
    "hangar": {"t_in": 0.5, "t_out": 5.3, "fade": 0.45, "items": [
        ("MULTI-DOCK HANGARS", "title", 618),
        ("FIVE PADS PER HANGAR  ·  LAND  ·  STEP OUT  ·  WALK THE STATION", "sub", 692),
    ]},
    "space": {"t_in": 0.5, "t_out": 5.2, "fade": 0.6, "center": True, "icon": True, "items": [
        ("ByteNOVA", "brand", 386),
        ("A HARD SCI-FI SPACE SIMULATION", "sub", 552),
        ("LINUX  ·  WINDOWS  ·  STEAM CO-OP", "tag", 612),
        ("IN DEVELOPMENT  ·  BUILT WITH GODOT 4 AND .NET", "dim", 642),
    ]},
}


def font(path, size):
    return ImageFont.truetype(path, size)


def tracked_w(draw, text, fnt, tracking):
    w = 0.0
    for ch in text:
        w += draw.textlength(ch, font=fnt) + tracking
    return w - tracking if text else 0.0


def draw_tracked(draw, x, y, text, fnt, fill, tracking):
    for ch in text:
        draw.text((x, y), ch, font=fnt, fill=fill)
        x += draw.textlength(ch, font=fnt) + tracking


def make_card(shot):
    card = CARDS.get(shot)
    if not card:
        return None
    layer = Image.new("RGBA", (REF_W, REF_H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    center = card.get("center", False)

    def band(y0, y1, peak, ramp=70):
        for yy in range(y0, y1):
            t = min(1.0, min(yy - y0, y1 - yy) / ramp)
            d.line([(0, yy), (REF_W, yy)], fill=(0, 0, 0, int(peak * t)))

    if center:
        # soft dark band so the text holds over stars
        band(286 if not card.get("icon") else 228, 590 if not card.get("icon") else 664, 135)
        if card.get("icon"):
            ic = Image.open(os.path.join(ROOT, "Assets", "Branding", "icon_1024.png")).convert("RGBA")
            ic.thumbnail((124, 124), Image.LANCZOS)
            layer.alpha_composite(ic, (REF_W // 2 - ic.width // 2, 244))
    else:
        # lower-third: soft gradient behind the text and a thin Veyra bar
        for i in range(230):
            yy = REF_H - REF_BAR - 1 - i
            d.line([(0, yy), (REF_W, yy)], fill=(0, 0, 0, int(175 * (1 - i / 230) ** 1.6)))
    for text, kind, y in card["items"]:
        yy = y
        if kind == "brand":
            f = font(SANS, 116)
            tr = 2.0
            wd = tracked_w(d, text, f, tr)
            draw_tracked(d, (REF_W - wd) / 2, yy, text, f, SUNLIGHT + (255,), tr)
            yl = yy + 158 if not card.get("icon") else yy + 154
            d.rectangle([(REF_W // 2 - 32, yl), (REF_W // 2 + 32, yl + 2)], fill=VEYRA + (255,))
        elif kind == "title":
            f = font(SANS, 56)
            tr = 5.0
            wd = tracked_w(d, text, f, tr)
            x = (REF_W - wd) / 2 if center else 110
            draw_tracked(d, x, yy, text, f, SUNLIGHT + (255,), tr)
        elif kind == "sub":
            f = font(MONO, 19)
            tr = 4.0
            wd = tracked_w(d, text, f, tr)
            x = (REF_W - wd) / 2 if center else 112
            draw_tracked(d, x, yy, text, f, (196, 204, 214, 255), tr)
        elif kind == "tag":
            f = font(MONO, 17)
            tr = 3.0
            wd = tracked_w(d, text, f, tr)
            x = (REF_W - wd) / 2 if center else 112
            draw_tracked(d, x, yy, text, f, (170, 180, 192, 255), tr)
        elif kind == "dim":
            f = font(MONO, 13)
            tr = 3.0
            wd = tracked_w(d, text, f, tr)
            x = (REF_W - wd) / 2 if center else 112
            draw_tracked(d, x, yy, text, f, DIM + (255,), tr)
    if layer.size != (W, H):
        # 1440p / 4K: resample the finished card layer so type, tracking and bands scale exactly
        layer = layer.resize((W, H), Image.LANCZOS)
    arr = np.asarray(layer, dtype=np.float32)
    ys, xs = np.nonzero(arr[:, :, 3] > 0)
    if len(ys) == 0:
        return None
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    return {"box": (x0, y0, x1, y1), "rgb": arr[y0:y1, x0:x1, :3], "a": arr[y0:y1, x0:x1, 3:4] / 255.0,
            "t_in": card["t_in"], "t_out": card["t_out"], "fade": card["fade"]}


# ---------------------------------------------------------------------------------------------- look
_LUMA = np.array([0.299, 0.587, 0.114], dtype=np.float32)
_NORM = np.array([-3.0, 0.5, 8.0], dtype=np.float32)     # cool push in the shadows
_WARM = np.array([4.0, 2.0, -3.0], dtype=np.float32)     # warm cream in the highlights
_VIG = {}
_RNG = np.random.default_rng(1077)


def _vignette(pw, ph):
    key = (pw, ph)
    if key not in _VIG:
        yy, xx = np.mgrid[0:ph, 0:pw].astype(np.float32)
        nx = (xx - (pw - 1) * 0.5) / (pw * 0.5)
        ny = (yy - (ph - 1) * 0.5) / (ph * 0.5)
        r = np.sqrt(nx * nx + ny * ny) * 0.70710678          # 0 at the centre, 1 at the corners
        m = np.clip((r - 0.42) / 0.58, 0.0, 1.0)
        m = m * m * (3.0 - 2.0 * m)
        _VIG[key] = (1.0 - 0.30 * m)[..., None].astype(np.float32)
    return _VIG[key]


def polish(pic):
    """Cinematic finish for the picture area (between the letterbox bars). Returns a new float32 RGB array.
    Highlights bloom softly (lights, engines, consoles), contrast and saturation lift a little, shadows turn cool and
    highlights turn warm, corners darken and a fine film grain (stronger in the shadows) ties the shots together."""
    ph, pw = pic.shape[:2]
    out = pic.astype(np.float32, copy=True)
    # bloom: bright areas blurred at quarter size, added back like a screen blend
    hi = np.clip((out - 168.0) * (255.0 / 88.0), 0.0, 255.0).astype(np.uint8)
    sm = Image.fromarray(hi).resize((max(1, pw // 4), max(1, ph // 4)), Image.BILINEAR).filter(ImageFilter.GaussianBlur(radius=5))
    glow = np.asarray(sm.resize((pw, ph), Image.BILINEAR), dtype=np.float32)
    out = out + glow * 0.40 * (1.0 - out / 255.0)
    # contrast + saturation
    luma = (out @ _LUMA)[..., None]
    out = luma + (out - luma) * 1.08
    out = 128.0 + (out - 128.0) * 1.06
    # split tone
    sh = np.clip(1.0 - luma / 255.0, 0.0, 1.0)
    hw = np.clip((luma - 140.0) / 115.0, 0.0, 1.0)
    out += sh * _NORM * 0.7 + hw * _WARM
    # vignette + fine grain (a little stronger in the shadows)
    out *= _vignette(pw, ph)
    grain = _RNG.standard_normal((ph, pw, 1), dtype=np.float32)
    out += grain * (2.0 + 2.8 * sh)
    return out


# ---------------------------------------------------------------------------------------------- soundtrack

def midi(n):
    return 440.0 * 2 ** ((n - 69) / 12)


def pad_chord(freqs, t0, t1, total, level=1.0):
    """Warm laminated pad: detuned additive voices with slow attack and release, above and below the cut."""
    out = np.zeros(total, dtype=np.float32)
    a = max(0, int((t0 - 0.35) * SR))
    b = min(total, int((t1 + 0.6) * SR))
    t = np.arange(b - a, dtype=np.float32) / SR
    env = np.minimum(1.0, np.minimum(t / 0.7, (t[-1] - t) / 0.9)).clip(0, 1)
    env = env ** 1.5
    for i, f in enumerate(freqs):
        for det in (-0.004, 0.004):
            ph = 2 * math.pi * f * (1 + det) * t + i * 1.7
            v = np.sin(ph) + 0.35 * np.sin(2 * ph) + 0.14 * np.sin(3 * ph) + 0.05 * np.sin(4 * ph)
            out[a:b] += (v * env).astype(np.float32) * (0.055 * level)
    return out


def noise(n, seed):
    return np.random.default_rng(seed).standard_normal(n).astype(np.float32)


def lowpass(x, k):
    if k <= 1:
        return x
    kernel = np.ones(k, dtype=np.float32) / k
    return np.convolve(x, kernel, mode="same").astype(np.float32)


def build_audio(total, cuts, shot_start):
    """Epic procedural score: pads, sub bass, taiko war drums, kick, snare, cymbals, 16th arpeggio, bass pulse, a lead
    motif over the ship showcase and battle, and big impact hits on the key cuts. 100 BPM (beat 0.6 s, 8th 0.3 s)."""
    dur = total / SR
    L = np.zeros(total, dtype=np.float32)
    R = np.zeros(total, dtype=np.float32)
    chords = {
        "highport": (26, [50, 53, 57, 62]),       # Dm
        "highport2": (34, [46, 50, 53, 58]),      # Bb
        "ores": (29, [41, 45, 48, 53, 57]),       # F
        "kessin": (36, [48, 52, 55, 60]),         # C
        "aurax": (38, [50, 53, 57, 62, 65]),      # Dm
        "kestrel": (34, [46, 50, 53, 58]),        # Bb
        "petrel": (29, [41, 48, 53, 57, 60]),     # F
        "thel": (36, [48, 55, 60, 64, 67]),       # C
        "battle": (31, [43, 50, 55, 58, 62]),     # Gm
        "concourse": (29, [41, 45, 48, 53, 57]),  # F
        "cantina": (38, [50, 53, 57, 62]),        # Dm
        "hangar": (34, [46, 50, 53, 58, 62]),     # Bb
        "space": (26, [50, 57, 62, 66, 64]),      # D add9
    }
    bounds = [(shot_start[n], shot_start[n] + d) for n, d in SHOTS]
    names = [n for n, _ in SHOTS]

    def shot_at(t):
        cur = names[0]
        for n, t0 in zip(names, [b[0] for b in bounds]):
            if t >= t0:
                cur = n
        return cur

    def add(buf_l, buf_r, at, sig, pan=0.0):
        if at < 0 or at >= total:
            return
        n = min(len(sig), total - at)
        buf_l[at:at + n] += sig[:n] * (1.0 - pan)
        buf_r[at:at + n] += sig[:n] * (1.0 + pan)

    # ---- pads + sub bass, one chord per shot, with an octave shimmer above in the louder shots
    energy = {"highport": 0.38, "highport2": 0.5, "ores": 0.62, "kessin": 0.66, "aurax": 0.68, "kestrel": 0.85,
              "petrel": 0.88, "thel": 0.9, "battle": 1.0, "concourse": 0.62, "cantina": 0.55, "hangar": 0.86, "space": 0.95}
    for (name, d), (t0, t1) in zip(SHOTS, bounds):
        sub, notes = chords[name]
        p = pad_chord([midi(n) for n in notes], t0, t1, total, 1.0 if name != "space" else 1.15)
        g = 0.5 + 0.25 * energy.get(name, 0.6)
        L += p * g
        R += p * g
        hi = pad_chord([midi(n + 12) for n in notes[:3]], t0, t1, total, 0.85) * (0.12 + 0.2 * energy.get(name, 0.6))
        L += hi * 0.8
        R += hi
        a = max(0, int(t0 * SR)); b = min(total, int((t1 + 0.4) * SR))
        if b > a:
            t = np.arange(b - a, dtype=np.float32) / SR
            env = np.minimum(1.0, t / 0.25) * np.minimum(1.0, (t[-1] - t) / 0.5)
            sb = (np.sin(2 * math.pi * midi(sub) * t) * env * 0.16).astype(np.float32)
            L[a:b] += sb; R[a:b] += sb

    # ---- drum and tone generators
    def taiko(freq, amp, seed=1, dur=0.75):
        n = int(dur * SR); t = np.arange(n, dtype=np.float32) / SR
        f = freq * (1.0 + 1.25 * np.exp(-t * 28))
        body = np.sin(2 * math.pi * np.cumsum(f) / SR) * np.exp(-t * 7.2)
        skin = lowpass(noise(n, seed), 26) * np.exp(-t * 30)
        skin = skin / max(1e-6, float(np.abs(skin).max()))
        return ((body + 0.45 * skin) * amp).astype(np.float32)

    def kick(amp, seed=3):
        n = int(0.4 * SR); t = np.arange(n, dtype=np.float32) / SR
        f = 44 + 78 * np.exp(-t * 26)
        env = np.exp(-t * 13)
        click = (noise(n, seed) * np.exp(-t * 90) * 0.25)
        return ((np.sin(2 * math.pi * np.cumsum(f) / SR) * env + click) * amp).astype(np.float32)

    def snare(amp, seed=4):
        n = int(0.28 * SR); t = np.arange(n, dtype=np.float32) / SR
        nz = noise(n, seed)
        hi = nz - lowpass(nz, 12)
        hi /= max(1e-6, float(np.abs(hi).max()))
        body = np.sin(2 * math.pi * 185 * t) * np.exp(-t * 32) * 0.5
        return ((hi * 0.85 + body) * np.exp(-t * 22) * amp).astype(np.float32)

    def cymbal(amp, seed=5, dur=2.2, decay=2.6):
        n = int(dur * SR); t = np.arange(n, dtype=np.float32) / SR
        nz = noise(n, seed)
        bright = nz - lowpass(nz, 5)
        bright /= max(1e-6, float(np.abs(bright).max()))
        env = np.minimum(1.0, t / 0.01) * np.exp(-t * decay)
        return (bright * env * amp).astype(np.float32)

    def bass_note(freq, dur_s, amp):
        n = int(dur_s * SR); t = np.arange(n, dtype=np.float32) / SR
        saw = np.zeros(n, dtype=np.float32)
        for k in range(1, 7):
            saw += np.sin(2 * math.pi * k * freq * t) / k
        env = np.minimum(1.0, t / 0.004) * np.exp(-t * 5.5)
        return (lowpass(saw, 3) * env * amp).astype(np.float32)

    def stab(freq, amp, dur_s=0.42):
        n = int(dur_s * SR); t = np.arange(n, dtype=np.float32) / SR
        tone = np.zeros(n, dtype=np.float32)
        for k in range(1, 6):
            tone += np.sin(2 * math.pi * k * freq * t) / (k ** 1.3)
        env = np.minimum(1.0, t / 0.012) * np.exp(-t * 7.5)
        return (tone * env * amp).astype(np.float32)

    def arp_note(freq, amp, dur_s=0.24, bright=0.3):
        n = int(dur_s * SR); t = np.arange(n, dtype=np.float32) / SR
        v = (np.sin(2 * math.pi * freq * t) + bright * np.sin(4 * math.pi * freq * t)
             + 0.6 * bright * np.sin(6 * math.pi * freq * t))
        return (v * np.exp(-t * 15.0) * amp).astype(np.float32)

    def lead_note(freq, amp, dur_s=0.34):
        n = int(dur_s * SR); t = np.arange(n, dtype=np.float32) / SR
        tone = (np.sin(2 * math.pi * freq * t) + 0.45 * np.sin(4 * math.pi * freq * t)
                + 0.22 * np.sin(6 * math.pi * freq * t) + 0.1 * np.sin(8 * math.pi * freq * t))
        env = np.minimum(1.0, t / 0.035) * np.exp(-t * 2.8)
        return (tone * env * amp).astype(np.float32)

    # ---- beat grid: 100 BPM, eighth notes at 0.3 s
    beat = 0.6
    steps = int(dur / (beat / 2)) + 1
    for i in range(steps):
        t = i * beat / 2
        name = shot_at(t)
        e = energy.get(name, 0.6)
        sub, notes = chords[name]
        eighth = i % 2
        in_bar = (i // 2) % 4  # beat index in a 4/4 bar: 0..3
        at = int(t * SR)
        quiet = name in ("highport",)
        # --- drums
        if not quiet:
            if name in ("kestrel", "petrel", "thel", "battle", "hangar"):
                if eighth == 0:
                    add(L, R, at, kick(0.16 + 0.14 * e, 3 + i))
                    if in_bar in (0, 2):
                        add(L, R, at, taiko(58, 0.22 + 0.2 * e, 10 + i))
                    else:
                        add(L, R, at, taiko(76, 0.10 + 0.1 * e, 40 + i))
                if in_bar in (1, 3) and eighth == 0 and name != "battle":
                    add(L, R, at, snare(0.08 + 0.06 * e, 60 + i), pan=0.12)
            elif name == "battle":
                # war drums every eighth, alternating accent; snare on 2 and 4; tom pickup at bar end
                freq = 56 if eighth == 0 else 84
                amp = (0.30 if in_bar in (0, 2) else 0.20) if eighth == 0 else 0.16
                add(L, R, at, taiko(freq, amp, 100 + i), pan=-0.18 if eighth else 0.18)
                if eighth == 0:
                    add(L, R, at, kick(0.24, 200 + i))
                    if in_bar in (1, 3):
                        add(L, R, at, snare(0.14, 220 + i), pan=0.1)
                if in_bar == 3 and eighth == 1:
                    add(L, R, at, taiko(96, 0.1, 250 + i), pan=0.25)
            elif name in ("ores", "kessin", "aurax"):
                if eighth == 0 and in_bar in (0, 2):
                    add(L, R, at, kick(0.10, 300 + i))
                if in_bar == 0 and eighth == 0:
                    add(L, R, at, taiko(62, 0.12, 320 + i))
            else:  # concourse, cantina: half-time, warm
                if eighth == 0 and in_bar in (0, 2):
                    add(L, R, at, taiko(60, 0.20 + 0.08 * e, 400 + i))
                    add(L, R, at, kick(0.12, 420 + i))
        # --- bass pulse (8ths), from the ship showcase through the hangar
        if name in ("kestrel", "petrel", "thel", "battle", "concourse", "cantina", "hangar"):
            bf = midi(sub + 12)
            add(L, R, at, bass_note(bf, 0.26, 0.10 + 0.07 * e))
        # --- 16th arpeggio (the 8th grid holds two 16ths)
        if name in ("ores", "kessin", "aurax", "kestrel", "petrel", "thel", "battle", "hangar", "space"):
            for q in range(2):
                tq = t + q * beat / 4
                pat = [0, 2, 1, 3, 2, 4, 3, 1]
                deg = notes[pat[(i * 2 + q) % len(pat)] % len(notes)] + 12
                if name == "battle":
                    deg += 12
                v = arp_note(midi(deg), (0.05 + 0.035 * e) * (1.2 if name == "battle" else 1.0), 0.22,
                             bright=0.38 if name == "battle" else 0.25)
                pan = 0.3 if (i + q) % 2 else -0.3
                add(L, R, int(tq * SR), v, pan)
        # --- lead motif: a short heroic phrase over the ship showcase, the battle and the hangar
        if name in ("kestrel", "petrel", "thel", "battle", "hangar") and eighth == 0:
            motif = [3, 4, 2, 4, 3, 1, 2, 0]
            step_s = 0.3
            note_i = int((t - shot_start["kestrel"]) / step_s) % len(motif)
            deg = notes[motif[note_i] % len(notes)] + 24
            if name == "battle":
                deg += 0
            amp = 0.055 if name != "battle" else 0.075
            v = lead_note(midi(deg), amp, 0.42)
            add(L, R, at, v, pan=-0.12 if name != "battle" else 0.0)
        # --- brass-like stabs on the battle downbeats and the hangar downbeat
        if eighth == 0 and in_bar == 0 and name in ("battle", "hangar"):
            for n in notes[:4]:
                add(L, R, at, stab(midi(n + 12), 0.055 if name == "battle" else 0.04, 0.5))

    # ---- crash cymbals / impact hits on the key cuts
    for nm, amp in (("kestrel", 0.5), ("battle", 0.85), ("hangar", 0.55), ("space", 0.7)):
        tc = shot_start[nm]
        at = int(tc * SR)
        add(L, R, at, cymbal(0.28 * amp, 700 + int(tc), 2.6, 2.4))
        add(L, R, at, taiko(48, 0.42 * amp, 800 + int(tc), 1.1))
        n = int(1.6 * SR)
        if at + n < total:
            t = np.arange(n, dtype=np.float32) / SR
            boom = np.sin(2 * math.pi * (40 + 36 * np.exp(-t * 8)) * t) * np.exp(-t * 3.0) * (0.3 * amp)
            add(L, R, at, boom.astype(np.float32))

    # ---- opening hit
    n = int(1.5 * SR)
    t = np.arange(n, dtype=np.float32) / SR
    boom = np.sin(2 * math.pi * (38 + 34 * np.exp(-t * 8)) * t) * np.exp(-t * 3.2) * 0.32
    add(L, R, 0, boom.astype(np.float32))

    # ---- risers: into the battle (from the Thel shot) and into the end card (from the hangar shot)
    for r_from, r_to, seed, amp in ((shot_start["thel"] + 0.2, shot_start["battle"], 9, 1.0),
                                    (shot_start["hangar"] + 1.6, shot_start["space"], 11, 1.25)):
        at, m = int(r_from * SR), int((r_to - r_from) * SR)
        if at >= 0 and m > 0 and at + m < total:
            t = np.arange(m, dtype=np.float32) / SR
            prog = t / t[-1]
            nz = lowpass(noise(m, seed), 10)
            nz /= max(1e-6, float(np.abs(nz).max()))
            sweep_f = 130 + 620 * prog ** 2
            sweep = np.sin(2 * math.pi * np.cumsum(sweep_f) / SR).astype(np.float32)
            riser = ((sweep * 0.09 + nz * 0.15) * (prog ** 2.2) * amp).astype(np.float32)
            add(L, R, at, riser)
            add(L, R, at + m - int(0.5 * SR), cymbal(0.14 * amp, seed + 100, 0.9, 2.0), 0.0)

    # ---- whooshes on every cut
    for i, tc in enumerate(cuts):
        at = int((tc - 0.45) * SR)
        m = int(0.9 * SR)
        if at < 0 or at + m >= total:
            continue
        nz = lowpass(noise(m, 100 + i), 14)
        nz /= max(1e-6, float(np.abs(nz).max()))
        t = np.arange(m, dtype=np.float32) / SR
        env = np.exp(-((t - 0.45) / 0.16) ** 2)
        w = (nz * env * 0.2).astype(np.float32)
        pan = 0.25 if i % 2 else -0.25
        add(L, R, at, w, pan)

    # ---- opening shimmer on the highport shot
    at = int(0.8 * SR); m = int(2.2 * SR)
    if at + m < total:
        t = np.arange(m, dtype=np.float32) / SR
        sh = (np.sin(2 * math.pi * midi(86) * t) + 0.5 * np.sin(2 * math.pi * midi(93) * t)) * np.exp(-t * 1.6) * np.minimum(1.0, t / 0.2) * 0.03
        add(L, R, at, sh.astype(np.float32), -0.1)

    stereo = np.stack([L, R], axis=1)
    t = np.arange(total, dtype=np.float32) / SR
    env = np.minimum(1.0, t / 0.6) * np.minimum(1.0, (t[-1] - t) / 2.2).clip(0, 1)
    stereo *= env[:, None]
    peak = np.abs(stereo).max()
    stereo = stereo / max(1e-6, peak) * 0.9
    stereo = np.tanh(stereo * 1.15) / 1.15
    stereo = stereo / np.abs(stereo).max() * 0.94
    return (stereo * 32767.0).astype(np.int16)


def write_wav(path, pcm):
    with wave.open(path, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


# ---------------------------------------------------------------------------------------------- compositing

def main():
    global W, H, BAR
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    # gather shot frames
    shots = []
    for name, dur in SHOTS:
        files = sorted(glob.glob(os.path.join(FRAMES, "%s_*.png" % name)))
        if not files:
            raise SystemExit("missing frames for shot %r in %s (run Tools/trailer.gd first)" % (name, FRAMES))
        shots.append((name, files))
    counts = [len(f) for _, f in shots]
    total = sum(counts)
    total_s = total / FPS
    # output resolution follows the rendered frames; every shot is scaled to the first shot's size
    with Image.open(shots[0][1][0]) as probe:
        W, H = probe.size
    BAR = int(round(REF_BAR * H / REF_H))
    print("resolution: %dx%d" % (W, H))
    print("shots:", ", ".join("%s=%d" % (n, c) for (n, _), c in zip(shots, counts)), "total frames", total, "%.1fs" % total_s)

    starts = {}
    acc = 0
    for (name, _), c in zip(shots, counts):
        starts[name] = acc / FPS
        acc += c
    cuts = [starts[n] for n, _ in shots[1:]]

    wav_path = os.path.join(FRAMES, "trailer_audio.wav")
    pcm = build_audio(int(round(total_s * SR)), cuts, starts)
    write_wav(wav_path, pcm)
    print("audio:", wav_path, "%.1fs" % (len(pcm) / SR))

    # cards
    cards = {name: make_card(name) for name, _ in shots}
    poster_frame = None

    ff = subprocess.Popen([
        "ffmpeg", "-y", "-loglevel", "error",
        "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", "%dx%d" % (W, H), "-r", str(FPS), "-i", "-",
        "-i", wav_path,
        "-c:v", "libx264", "-preset", "slow" if H <= 1080 else "fast", "-crf", "17" if H <= 1080 else "16",
        "-pix_fmt", "yuv420p", "-movflags", "+faststart",
        "-c:a", "aac", "-b:a", "256k" if H > 1080 else "192k", "-shortest", OUT,
    ], stdin=subprocess.PIPE)

    prev_last = None
    idx = 0
    poster_at = starts["hangar"] + 2.2  # poster: hangar with title
    poster_idx = int(poster_at * FPS)
    for (name, files), c in zip(shots, counts):
        card = cards[name]
        for fi, fpath in enumerate(files):
            im = Image.open(fpath).convert("RGB")
            if im.size != (W, H):
                im = im.resize((W, H), Image.LANCZOS)
            arr = np.asarray(im, dtype=np.float32)
            # crossfade from the previous shot
            if prev_last is not None and fi < XF:
                a = (fi + 0.5) / XF
                a = a * a * (3 - 2 * a)
                arr = prev_last * (1 - a) + arr * a
            # letterbox
            arr[:BAR] = 0
            arr[H - BAR:] = 0
            if LOOK:
                arr[BAR:H - BAR] = polish(arr[BAR:H - BAR])
            # title card (kept crisp on top of the graded picture)
            if card is not None:
                t = fi / FPS
                t_in, t_out, fd = card["t_in"], card["t_out"], card["fade"]
                env = min(1.0, max(0.0, (t - t_in) / fd)) * min(1.0, max(0.0, (t_out - t) / fd))
                env = env * env * (3 - 2 * env)
                if env > 0.001:
                    x0, y0, x1, y1 = card["box"]
                    reg = arr[y0:y1, x0:x1]
                    al = card["a"] * env
                    arr[y0:y1, x0:x1] = reg * (1 - al) + card["rgb"] * al
            # global fade in / out
            g = 1.0
            if idx < FADE_IN:
                g = (idx + 0.5) / FADE_IN
            if idx >= total - FADE_OUT:
                g = min(g, (total - idx - 0.5) / FADE_OUT)
            if g < 1.0:
                arr *= max(0.0, g)
            out = np.clip(arr, 0, 255).astype(np.uint8)
            if idx == poster_idx:
                poster_frame = Image.fromarray(out)
            ff.stdin.write(out.tobytes())
            if fi == len(files) - 1:
                prev_last = out.astype(np.float32)
            idx += 1
        print(" composited", name, c)
    ff.stdin.close()
    rc = ff.wait()
    if rc != 0:
        raise SystemExit("ffmpeg failed with %d" % rc)
    if poster_frame is not None:
        poster_frame.save(POSTER, quality=92)
        print("poster:", POSTER)
    # small looping GIF preview for the README (no sound)
    gif = os.path.join(os.path.dirname(OUT), "ByteNOVA_trailer_preview.gif")
    pal = os.path.join(FRAMES, "trailer_pal.png")
    steps = [
        ["ffmpeg", "-y", "-loglevel", "error", "-i", OUT, "-vf",
         "fps=8,scale=480:-1:flags=lanczos,palettegen=max_colors=64:stats_mode=diff", pal],
        ["ffmpeg", "-y", "-loglevel", "error", "-i", OUT, "-i", pal, "-lavfi",
         "fps=8,scale=480:-1:flags=lanczos[x];[x][1:v]paletteuse=dither=bayer:bayer_scale=5:diff_mode=rectangle",
         "-loop", "0", gif],
    ]
    for cmd in steps:
        if subprocess.run(cmd).returncode != 0:
            print("warning: could not build the GIF preview", file=sys.stderr)
            break
    else:
        print("preview gif: %s (%.1f MB)" % (gif, os.path.getsize(gif) / 1e6))
    print("trailer:", OUT)


if __name__ == "__main__":
    main()
