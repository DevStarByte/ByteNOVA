#!/usr/bin/env python3
"""Builds the ByteNOVA trailer from the raw shot frames rendered by Tools/trailer.gd.

Steps: build the soundtrack (procedural, numpy), composite titles and cuts on the frames, save a poster and encode
H.264/AAC MP4 with ffmpeg.  Run from the repo root after Tools/trailer.gd:

    python3 Tools/build_trailer.py [FRAMES_DIR] [OUT_MP4]

Defaults: FRAMES_DIR=/tmp/trailer_frames, OUT_MP4=Trailer/ByteNOVA_trailer.mp4.
"""
import glob
import math
import os
import subprocess
import sys
import wave

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FRAMES = sys.argv[1] if len(sys.argv) > 1 else "/tmp/trailer_frames"
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(ROOT, "Trailer", "ByteNOVA_trailer.mp4")
POSTER = os.path.join(os.path.dirname(OUT), "ByteNOVA_trailer_poster.jpg")

W, H, FPS = 1600, 900, 30
BAR = 104                      # letterbox bars, 2.3:1 picture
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
SHOTS = [("highport", 7.0), ("highport2", 4.5), ("ores", 5.0), ("kessin", 5.0), ("aurax", 5.0),
         ("kestrel", 2.4), ("petrel", 2.4), ("thel", 2.8), ("hangar", 6.0), ("space", 6.0)]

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
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    center = card.get("center", False)

    def band(y0, y1, peak, ramp=70):
        for yy in range(y0, y1):
            t = min(1.0, min(yy - y0, y1 - yy) / ramp)
            d.line([(0, yy), (W, yy)], fill=(0, 0, 0, int(peak * t)))

    if center:
        # soft dark band so the text holds over stars
        band(286 if not card.get("icon") else 228, 590 if not card.get("icon") else 664, 135)
        if card.get("icon"):
            ic = Image.open(os.path.join(ROOT, "Assets", "Branding", "icon_1024.png")).convert("RGBA")
            ic.thumbnail((124, 124), Image.LANCZOS)
            layer.alpha_composite(ic, (W // 2 - ic.width // 2, 244))
    else:
        # lower-third: soft gradient behind the text and a thin Veyra bar
        for i in range(230):
            yy = H - BAR - 1 - i
            d.line([(0, yy), (W, yy)], fill=(0, 0, 0, int(175 * (1 - i / 230) ** 1.6)))
    for text, kind, y in card["items"]:
        yy = y
        if kind == "brand":
            f = font(SANS, 116)
            tr = 2.0
            wd = tracked_w(d, text, f, tr)
            draw_tracked(d, (W - wd) / 2, yy, text, f, SUNLIGHT + (255,), tr)
            yl = yy + 158 if not card.get("icon") else yy + 154
            d.rectangle([(W // 2 - 32, yl), (W // 2 + 32, yl + 2)], fill=VEYRA + (255,))
        elif kind == "title":
            f = font(SANS, 56)
            tr = 5.0
            wd = tracked_w(d, text, f, tr)
            x = (W - wd) / 2 if center else 110
            draw_tracked(d, x, yy, text, f, SUNLIGHT + (255,), tr)
        elif kind == "sub":
            f = font(MONO, 19)
            tr = 4.0
            wd = tracked_w(d, text, f, tr)
            x = (W - wd) / 2 if center else 112
            draw_tracked(d, x, yy, text, f, (196, 204, 214, 255), tr)
        elif kind == "tag":
            f = font(MONO, 17)
            tr = 3.0
            wd = tracked_w(d, text, f, tr)
            x = (W - wd) / 2 if center else 112
            draw_tracked(d, x, yy, text, f, (170, 180, 192, 255), tr)
        elif kind == "dim":
            f = font(MONO, 13)
            tr = 3.0
            wd = tracked_w(d, text, f, tr)
            x = (W - wd) / 2 if center else 112
            draw_tracked(d, x, yy, text, f, DIM + (255,), tr)
    arr = np.asarray(layer, dtype=np.float32)
    ys, xs = np.nonzero(arr[:, :, 3] > 0)
    if len(ys) == 0:
        return None
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    return {"box": (x0, y0, x1, y1), "rgb": arr[y0:y1, x0:x1, :3], "a": arr[y0:y1, x0:x1, 3:4] / 255.0,
            "t_in": card["t_in"], "t_out": card["t_out"], "fade": card["fade"]}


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
    dur = total / SR
    L = np.zeros(total, dtype=np.float32)
    R = np.zeros(total, dtype=np.float32)
    # chord per shot: (sub note, pad notes)
    chords = {
        "highport": (26, [50, 53, 57, 62]),       # Dm
        "highport2": (34, [46, 50, 53, 58]),      # Bb
        "ores": (29, [41, 45, 48, 53, 57]),       # F
        "kessin": (36, [48, 52, 55, 60]),         # C
        "aurax": (38, [50, 53, 57, 62, 65]),      # Dm
        "kestrel": (34, [46, 50, 53, 58]),        # Bb
        "petrel": (29, [41, 48, 53, 57, 60]),     # F
        "thel": (36, [48, 55, 60, 64, 67]),       # C
        "hangar": (34, [46, 50, 53, 58, 62]),     # Bb
        "space": (26, [50, 57, 62, 66, 64]),      # D add9
    }
    bounds = [(shot_start[n], shot_start[n] + d) for n, d in SHOTS]
    for (name, d), (t0, t1) in zip(SHOTS, bounds):
        sub, notes = chords[name]
        p = pad_chord([midi(n) for n in notes], t0, t1, total, 1.0 if name != "space" else 1.15)
        L += p * 0.62
        R += p * 0.62
        # sub bass
        a = max(0, int(t0 * SR)); b = min(total, int((t1 + 0.4) * SR))
        t = np.arange(b - a, dtype=np.float32) / SR
        env = np.minimum(1.0, t / 0.25) * np.minimum(1.0, (t[-1] - t) / 0.5)
        s = np.sin(2 * math.pi * midi(sub) * t) * env * 0.15
        L[a:b] += s; R[a:b] += s

    # pulse: soft kick + arpeggio in the ships and hangar section
    p0, p1 = shot_start["kestrel"], bounds[7][1]
    beat = 0.6
    kicks = np.zeros(total, dtype=np.float32)
    arp_l = np.zeros(total, dtype=np.float32)
    arp_r = np.zeros(total, dtype=np.float32)
    n = int((p1 - p0) / beat) + 1
    for k in range(n):
        tk = p0 + k * beat
        # kick
        at = int(tk * SR)
        m = int(0.36 * SR)
        if at + m < total:
            t = np.arange(m, dtype=np.float32) / SR
            f = 42 + 70 * np.exp(-t * 26)
            env = np.exp(-t * 15)
            kicks[at:at + m] += (np.sin(2 * math.pi * np.cumsum(f) / SR) * env * 0.32).astype(np.float32)
        # bass pulse on the beat
        if at + m < total:
            t = np.arange(int(0.3 * SR), dtype=np.float32) / SR
            note = chords["kestrel" if tk < shot_start["petrel"] else "petrel" if tk < shot_start["thel"] else "thel" if tk < shot_start["hangar"] else "hangar"][0]
            bp = np.sin(2 * math.pi * midi(note) * t) * np.exp(-t * 7) * 0.09
            L[at:at + len(bp)] += bp
            R[at:at + len(bp)] += bp
        # 16th arpeggio
        for q in range(4):
            tq = tk + q * beat / 4
            at = int(tq * SR)
            m = int(0.22 * SR)
            if at + m >= total:
                continue
            notes = chords["kestrel" if tk < shot_start["petrel"] else "petrel" if tk < shot_start["thel"] else "thel" if tk < shot_start["hangar"] else "hangar"][1]
            note = notes[(k * 4 + q) % len(notes)] + 12
            t = np.arange(m, dtype=np.float32) / SR
            v = (np.sin(2 * math.pi * midi(note) * t) + 0.35 * np.sin(4 * math.pi * midi(note) * t)) * np.exp(-t * 17) * 0.055
            if (k + q) % 2:
                arp_l[at:at + m] += v
            else:
                arp_r[at:at + m] += v
    L += kicks + arp_l
    R += kicks + arp_r

    # whooshes on every cut (and a soft one into the opening card)
    for i, tc in enumerate(cuts):
        at = int((tc - 0.45) * SR)
        m = int(0.9 * SR)
        if at < 0 or at + m >= total:
            continue
        nz = lowpass(noise(m, 100 + i), 14)
        nz /= max(1e-6, np.abs(nz).max())
        t = np.arange(m, dtype=np.float32) / SR
        env = np.exp(-((t - 0.45) / 0.16) ** 2)
        w = nz * env * 0.22
        pan = 0.25 if i % 2 else -0.25
        L[at:at + m] += w * (1 - pan)
        R[at:at + m] += w * (1 + pan)

    # opening hit and the end-card riser + boom
    for at_s, amp, seed in ((0.0, 0.35, 7), (shot_start["space"], 0.5, 8)):
        at = int(at_s * SR)
        m = int(1.5 * SR)
        t = np.arange(m, dtype=np.float32) / SR
        boom = np.sin(2 * math.pi * (38 + 34 * np.exp(-t * 8)) * t) * np.exp(-t * 3.2) * amp
        L[at:at + m] += boom; R[at:at + m] += boom
    r0, r1 = shot_start["thel"] + 0.3, shot_start["space"]
    at, m = int(r0 * SR), int((r1 - r0) * SR)
    t = np.arange(m, dtype=np.float32) / SR
    prog = t / t[-1]
    nz = lowpass(noise(m, 9), 10)
    nz /= np.abs(nz).max()
    sweep_f = 140 + 520 * prog ** 2
    sweep = np.sin(2 * math.pi * np.cumsum(sweep_f) / SR).astype(np.float32)
    riser = (sweep * 0.10 + nz * 0.16) * (prog ** 2.2)
    L[at:at + m] += riser; R[at:at + m] += riser
    # gentle opening shimmer on the highport shot
    at = int(0.8 * SR); m = int(2.2 * SR)
    if at + m < total:
        t = np.arange(m, dtype=np.float32) / SR
        sh = (np.sin(2 * math.pi * midi(86) * t) + 0.5 * np.sin(2 * math.pi * midi(93) * t)) * np.exp(-t * 1.6) * np.minimum(1.0, t / 0.2) * 0.035
        L[at:at + m] += sh
        R[at:at + m] += sh * 0.8

    stereo = np.stack([L, R], axis=1)
    # master envelopes
    t = np.arange(total, dtype=np.float32) / SR
    env = np.minimum(1.0, t / 0.6) * np.minimum(1.0, (t[-1] - t) / 2.2).clip(0, 1)
    stereo *= env[:, None]
    peak = np.abs(stereo).max()
    stereo = stereo / peak * 0.88
    # soft limiter
    stereo = np.tanh(stereo * 1.05) / 1.05
    stereo = stereo / np.abs(stereo).max() * 0.92
    return (stereo * 32767.0).astype(np.int16)


def write_wav(path, pcm):
    with wave.open(path, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


# ---------------------------------------------------------------------------------------------- compositing

def main():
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
        "-c:v", "libx264", "-preset", "slow", "-crf", "17", "-pix_fmt", "yuv420p",
        "-c:a", "aac", "-b:a", "192k", "-shortest", "-movflags", "+faststart", OUT,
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
            # title card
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
