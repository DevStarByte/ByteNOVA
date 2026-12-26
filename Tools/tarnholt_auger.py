#!/usr/bin/env python3
"""Generates Scenes/Ships/Auger.tscn: the Tarnholt Auger M-80 mining ship. Run from the repo root.

The Drover's crew module and stern, both 1.25 m higher, so that a jointed boom can run forward under the cab: it carries
the laser cutter and its jaws ahead of the nose and brings the ore back to a crusher under the spine walk, between four
tall bins. Main deck top at y = 0.75.
"""
import math

import tarnholt as th
import tarnholt_modules as mod
from tarnholt import ALONG_X, ALONG_Y, ALONG_Z, add, both, half, hoop, lerp, placed, side
from tarnholt_modules import CEIL, DECK, TUN, W, Y90

x, n = th.Model(), th.Model()      # outside, inside
s = th.Scene("Auger", "auger", "Data/Ships/tarnholt_auger.json")
LIFT, SHIFT = 1.25, 4.0            # deck height over the Drover's; the whole ship moved aft to balance the boom
PORTALS = (-3.2, -0.4, 2.4, 7.6)
LINE = ((0, 4.25), (3.4, 4.25), (4.5, 3.15), (4.5, -0.56), (3.7, -1.36), (0, -1.36))
BIN = [(1.22, -0.2), (1.9, -1.05), (3.0, -1.05), (4.0, -0.2), (4.0, 3.05), (3.28, 3.9), (1.22, 3.9)]


def frame(sx):
    for z0, z1 in zip(PORTALS, PORTALS[1:]):
        for (gx, gy), dy in (((4.1, 3.7), -1), ((4.18, -0.98), 1)):
            x.girder((gx, gy, z0 + 0.15), (gx, gy, z1 - 0.15), 0.26, 0.36)
            for za, zb in ((z0 + 0.14, z0 + 0.95), (z1 - 0.14, z1 - 0.95)):      # knee braces
                x.beam("frame2", (4.5, gy + dy * 1.2, za), (gx + 0.14, gy + dy * 0.16, zb), 0.12, 0.12)
    x.girder((4.1, 3.7, -3.35), (2.5, 3.3, -8.95), 0.26, 0.36)                   # jaws up to the cab collar
    x.girder((4.18, -0.98, -3.35), (2.52, 0.12, -9.0), 0.26, 0.40)
    x.beam("frame2", (3.35, 3.45, -5.9), (2.0, 3.45, -4.3), 0.1, 0.1)
    x.beam("frame", (3.05, -0.25, -7.2), (2.35, 0.2, -7.2), 0.16, 0.16)
    x.beam("frame", (3.9, -0.8, -4.3), (2.3, 0.1, -4.3), 0.16, 0.16)
    for z in PORTALS[:3]:                                                        # spokes from the spine to the ring
        x.girder((0.98, 1.7, z), (4.36, 1.7, z), 0.2, 0.24, holes=False)
        x.beam("frame", (0.85, 3.13, z), (2.0, 4.15, z), 0.16, 0.16)
        x.beam("frame", (0.9, 0.5, z), (2.6, -1.2, z), 0.18, 0.16)
        hoop(x, "frame", half(0, *TUN_UP), z - 0.1, z + 0.1, 0.06)
    th.skid(x, 2.93, -7.6, 1.3, -0.2)
    for z in (-2.95, 2.15, 7.35):
        th.skid(x, 3.55, z, 1.5, -1.25)
    for dy, m, r in ((0.32, "steel", 0.035), (0.26, "copper", 0.022), (0.38, "dark", 0.028)):
        x.tube(m, [(3.86, 3.7 - dy, -3.0), (3.86, 3.7 - dy, 2.2), (3.5, 3.35, 2.9), (3.3, 2.9, 3.4)], r, 8)
    x.girder((1.9, 4.25, 2.55), (1.9, 4.25, 7.45), 0.26, 0.34)                   # radiator root beam
    x.beam("frame2", (1.35, 3.45, 4.6), (1.85, 4.15, 4.6), 0.14, 0.14)
    x.box("green" if sx > 0 else "redlamp", (4.72, 1.6, -3.3), (4.77, 1.7, -3.1), 0.01)
    x.lathe("frame2", (4.65, 1.65, -3.2), ALONG_X, [(0, 0.12), (0.07, 0.12), (0.07, 0)], 16)
    # propellant drums under engineering
    x.tank("foil", (0.95, -0.72, 2.75), (0.95, -0.72, 7.25), 0.5, 20)
    for z in (3.3, 5.0, 6.7):
        x.lathe("frame", (0.95, -0.72, z - 0.06), ALONG_Z, [(0, 0.5), (0, 0.53), (0.12, 0.53), (0.12, 0.5)], 20)
        x.beam("frame", (0.95, -0.25, z), (0.95, 0.0, z), 0.3, 0.12, up=(0, 0, 1))


TUN_UP = tuple(v + (LIFT if i > 2 else 0) for i, v in enumerate(TUN))


def spine(_):
    """Tunnel shell (open over the crusher), hydraulic reservoirs, the survey array's feet."""
    zs = (2.55, CRUSH1, CRUSH0, -3.5)
    for i, (z1, z0) in enumerate(zip(zs, zs[1:])):
        a, b = half(z1, *TUN_UP), half(z0, *TUN_UP)
        for k in range(5):
            q = side(a, b, k)
            if i == 1 and k == 0:           # belly: leave the sight glass free
                q = [(0.4, *a[0][1:]), (0.4, *b[0][1:]), b[1], a[1]]
            x.quad("frame2", q)
    for z0, z1 in zip(PORTALS[:2], PORTALS[1:3]):
        x.tank("bone2", (0.46, 3.67, z0 + 0.25), (0.46, 3.67, z1 - 0.25), 0.40, 20)
        for t in (0.3, 0.7):
            z = z0 + (z1 - z0) * t
            x.lathe("frame", (0.46, 3.67, z - 0.05), ALONG_Z, [(0, 0.40), (0, 0.425), (0.1, 0.425), (0.1, 0.40)], 20)
            x.beam("frame", (0.46, 3.2, z), (0.46, 3.31, z), 0.5, 0.1, up=(0, 0, 1))


CRUSH0, CRUSH1 = -2.3, -1.1        # the crusher's sight glass in the spine floor


ROLLS, JAWS = [], []               # scene paths of the moving parts
roll, claw, barrel, rod = th.Model(), th.Model(), th.Model(), th.Model()      # each in its own frame
HINGE, PIN, EYE = (0, 0.8, 0.68), (0, 0.68, 0.05), (0, 0.4, 0.27)             # jaw frame: +Y out, +Z ahead; eye from the hinge


def crusher_roll():
    roll.drum("steel", (0, 0, -1.025), (0, 0, 1.025), 0.24, 16)
    for i in range(9):
        for k in range(8):
            a = 2 * math.pi * (k + 0.5 * (i % 2)) / 8
            r = (math.cos(a), math.sin(a), 0)
            p = add((0, 0, -0.895 + 0.225 * i), th.mul(r, 0.22))
            roll.beam("bell", p, add(p, th.mul(r, 0.13)), 0.08, 0.1, up=ALONG_Z, c=0)


def crusher():
    """Two toothed rolls in an open-topped housing under the sight glass, chutes to the first bins."""
    for sx in (-1, 1):
        x.box("ochre2", (sx * 1.0, -1.14, -2.85), (sx * 1.1, 0.36, -0.6), 0.02)
        for z in (-2.6, -2.05, -1.5, -0.95):
            x.box("frame", (sx * 1.09, -1.12, z - 0.05), (sx * 1.17, 0.34, z + 0.05), 0.012)
        x.beam("frame2", (sx * 1.1, -0.35, -1.75), (sx * 1.75, -0.75, -1.75), 0.8, 0.3)
        c = (sx * 0.36, -0.12)
        ROLLS.append(s.group("Roll" + ("Port" if sx < 0 else "Stbd"), s.on((*c, -1.725))))
        x.drum("frame2", (*c, -0.7), (*c, -0.35), 0.2, 18)      # gear motors
        x.box("lamp", (sx * 0.96, 0.18, -2.2), (sx * 1.0, 0.24, -1.2), 0.008)
    for z in (-2.85, -0.7):
        x.box("ochre2", (-1.05, -1.14, z), (1.05, 0.36, z + 0.1), 0.02)
    x.box("frame", (-1.1, -1.2, -2.85), (1.1, -1.12, -0.6), 0.02)
    for i in range(30):         # broken ore under and between the rolls
        a, b, c = (math.sin(i * 12.99) * 0.8, math.sin(i * 78.2) * 0.12, math.sin(i * 37.7) * 0.85)
        r = 0.08 + 0.06 * abs(math.sin(i * 5.1))
        y = -0.72 + b if i < 20 else 0.12 + b * 0.5
        u = a if i < 20 else a * 0.15
        x.lathe("ore", (u, y - r, -1.7 + c), th.unit((math.sin(i), 1, math.cos(i * 3))), [(0, 0.0), (r * 0.5, r), (r * 1.3, r * 0.85), (r * 1.8, 0)], 6)


# ------------------------------------------------------------------------------------------------ boom and cutter
ROOT, ELBOW, WRIST = (0, -0.92, -4.15), (0, -0.98, -13.7), (0, 0.1, -15.9)


def boom():
    x.box("frame", (-0.8, -1.5, -4.0), (0.8, -0.35, -3.0), 0.08)                 # root casting on the first portal
    for sx in (-1, 1):
        x.plate("frame", [(sx * 0.42, y, z) for y, z in ((-1.42, -3.9), (-0.42, -3.9), (-0.55, -4.45), (-0.92, -4.62), (-1.3, -4.45))][::sx], 0.12)
        x.beam("frame2", (sx * 0.75, -0.6, -3.9), (sx * 0.45, -0.75, -4.4), 0.1, 0.14)
    x.drum("steel", (-0.62, *ROOT[1:]), (0.62, *ROOT[1:]), 0.17, 24)
    x.girder(ROOT, ELBOW, 0.56, 0.72, m="ochre2", pitch=0.95)
    x.girder(ELBOW, WRIST, 0.46, 0.54, m="ochre2", pitch=0.6)
    for sx in (-1, 1):
        # elbow cheeks and pin, rams, stripes
        x.plate("frame", [(sx * 0.29, y, z) for y, z in ((-1.36, -13.0), (-0.6, -13.0), (-0.5, -13.75), (-0.62, -14.25), (-1.0, -14.2), (-1.36, -13.75))][::sx], 0.09)
        x.lathe("steel", (sx * 0.36, *ELBOW[1:]), (sx, 0, 0), [(0, 0.24), (0.08, 0.24), (0.1, 0.2), (0.1, 0.1), (0.05, 0.1), (0.05, 0)], 24)
        x.bolts("steel", [(sx * 0.46, ELBOW[1] + 0.16 * math.sin(a), ELBOW[2] + 0.16 * math.cos(a)) for a in (math.pi * k / 4 for k in range(8))], (sx, 0, 0), 0.022, 0.02)
        a, b = (sx * 0.40, -0.86, -10.7), (sx * 0.36, -0.2, -14.75)
        x.drum("frame2", a, lerp(a, b, 0.55), 0.105, 18)
        x.rod("steel", lerp(a, b, 0.5), b, 0.058, 14)
        x.drum("frame", (sx * 0.27, *a[1:]), (sx * 0.52, *a[1:]), 0.13, 16)
        x.drum("frame", (sx * 0.22, *b[1:]), (sx * 0.46, *b[1:]), 0.12, 16)
        x.stripes((sx * 0.283, -1.24, -12.95 if sx > 0 else -11.9), (0, 0, sx), ALONG_Y, 1.05, 0.5, 5, 0.012)
        x.tube("dark", [(sx * 0.33, -0.66, -4.6), (sx * 0.33, -0.66, -12.8), (sx * 0.42, -0.55, -13.7), (sx * 0.3, 0.05, -15.2), (sx * 0.3, 0.3, -15.9)], 0.028, 8)
        s.text("CL-2", (sx * 0.288, -0.98, -9.1), (sx, 0, 0), 0.34, (0.05, 0.05, 0.05))
        # work lights on the forearm
        x.beam("frame2", (sx * 0.2, -0.05, -15.2), (sx * 0.62, 0.18, -15.2), 0.07, 0.07)
        x.drum("frame2", (sx * 0.66, 0.22, -15.1), (sx * 0.66, 0.2, -15.36), 0.12, 18)
        x.lathe("lamp", (sx * 0.66, 0.2, -15.37), (0, -0.07, -1), [(0, 0.1), (0.004, 0)], 18)
    # ore duct: ribbed hose on the forearm, pipe along the boom
    hose = [(-0.52, -0.25, -16.25), (-0.56, -0.38, -15.5), (-0.58, -0.92, -14.4), (-0.6, -1.12, -13.6), (-0.6, -1.12, -12.6)]
    x.tube("rubber", hose, 0.125, 10)
    for p, q in zip(hose, hose[1:]):
        k = max(2, round(th.size(th.sub(q, p)) / 0.12))
        for i in range(k):
            x.lathe("dark", lerp(p, q, i / k), th.sub(q, p), [(0, 0.12), (0.012, 0.15), (0.035, 0.15), (0.047, 0.12)], 8)
    x.tube("steel", [(-0.6, -1.12, -12.7), (-0.6, -1.12, -5.0), (-0.95, -0.98, -4.0), (-0.95, -0.8, -3.0), (-0.8, -0.7, -2.8)], 0.13, 16)
    for z in (-12.4, -10.6, -8.8, -7.0, -5.2):
        x.lathe("frame", (-0.6, -1.12, z - 0.05), ALONG_Z, [(0, 0.13), (0, 0.17), (0.1, 0.17), (0.1, 0.13)], 16)
        x.beam("frame", (-0.6, -1.0, z), (-0.27, -0.9, z), 0.08, 0.1)
    head()


def head():
    """The CL-2 cutter: main lens, four pre-heaters, dust shroud, three toothed jaws. Local Z points ahead."""
    s.group("CutterHead", s.on((WRIST[0], WRIST[1], WRIST[2] - 0.1)), (0, math.pi, 0))
    with x.at((WRIST[0], WRIST[1], WRIST[2] - 0.1), (-1, 0, 0), (0, 1, 0), (0, 0, -1)):
        x.lathe("frame", (0, 0, 0), ALONG_Z, [(-0.3, 0), (-0.3, 0.3), (-0.2, 0.40), (0.12, 0.40), (0.12, 0.47), (0.24, 0.47)], 32)
        x.bolts("steel", [(0.435 * math.cos(a), 0.435 * math.sin(a), 0.24) for a in (math.pi * k / 6 for k in range(12))], ALONG_Z, 0.02, 0.02)
        x.lathe("ochre2", (0, 0, 0), ALONG_Z, [(0.24, 0.40), (0.34, 0.60), (0.95, 0.64), (1.0, 0.60)], 36)
        x.lathe("frame2", (0, 0, 0), ALONG_Z, [(0.55, 0.62), (0.57, 0.68), (0.73, 0.69), (0.75, 0.63)], 36)
        x.lathe("bell", (0, 0, 0), ALONG_Z, [(1.0, 0.60), (1.3, 0.70), (1.3, 0.655), (1.02, 0.55), (1.02, 0.0)], 36)            # shroud
        x.lathe("dark", (0, 0, 0), ALONG_Z, [(1.02, 0.25), (1.1, 0.25), (1.12, 0.21), (1.62, 0.21), (1.66, 0.25), (1.76, 0.25), (1.76, 0.19), (1.6, 0.17)], 28)
        for t in (1.2, 1.3, 1.4, 1.5):
            x.torus("copper", (0, 0, t), ALONG_Z, 0.22, 0.03, 16, 5)
        x.lathe("green", (0, 0, 1.63), ALONG_Z, [(0, 0.175), (0.04, 0.09), (0.05, 0)], 24)
        for k in range(4):
            a = math.pi / 4 + math.pi / 2 * k
            c = (0.43 * math.cos(a), 0.43 * math.sin(a), 0)
            x.lathe("steel", c, ALONG_Z, [(1.02, 0.1), (1.35, 0.09), (1.5, 0.065), (1.5, 0.045), (1.4, 0.04)], 14)
            x.lathe("amber", add(c, (0, 0, 1.41)), ALONG_Z, [(0, 0.042), (0.003, 0)], 12)
            x.torus("copper", add(c, (0, 0, 1.2)), ALONG_Z, 0.1, 0.018, 12, 5)
        for k in range(3):
            a = math.pi / 2 + 2 * math.pi / 3 * k
            r, t = (math.cos(a), math.sin(a), 0), (-math.sin(a), math.cos(a), 0)
            def at(rad, z, off=0.0): return add(add(th.mul(r, rad), th.mul(t, off)), (0, 0, z))
            for off in (-0.13, 0.13):
                x.beam("frame", at(0.6, 0.65, off), at(0.86, 0.68, off), 0.05, 0.22, up=ALONG_Z)
            x.drum("steel", at(0.8, 0.68, -0.19), at(0.8, 0.68, 0.19), 0.055, 14)
            for off in (-0.1, 0.1):
                x.beam("frame", at(0.42, 0.05, off), at(0.72, 0.05, off), 0.05, 0.14, up=ALONG_Z)
            jaw = s.group(f"Jaw{k + 1}", (0, 0, 0), (0, 0, a - math.pi / 2), "Fittings/CutterHead")
            JAWS.append([s.group(name, p, parent=jaw) for name, p in (("Claw", HINGE), ("Barrel", PIN), ("Rod", add(HINGE, EYE)))])
        for k in range(8):                      # coolant lines round the body
            a = 2 * math.pi * (k + 0.25) / 8
            x.tube("copper", [(math.cos(a) * q, math.sin(a) * q, z) for z, q in ((0.2, 0.46), (0.36, 0.63), (0.95, 0.665), (1.05, 0.62))], 0.016, 6)


def jaw_parts():
    pts = [th.sub((0, r, z), HINGE) for r, z in ((0.8, 0.68), (1.12, 1.15), (1.2, 1.65), (1.02, 2.1))]
    for (p, q), wide in zip(zip(pts, pts[1:]), (0.2, 0.26, 0.24)):
        claw.beam("frame2", p, add(q, th.mul(th.unit(th.sub(q, p)), 0.04)), wide, 0.13, up=ALONG_Y, c=0.03)
        claw.beam("ochre2", add(lerp(p, q, 0.15), (0, 0.07, 0)), add(lerp(p, q, 0.85), (0, 0.07, 0)), wide * 0.6, 0.03, up=ALONG_Y, c=0.012)
    for off in (-0.1, 0.0, 0.1):        # teeth
        p, q = th.sub((off, 1.05, 2.0), HINGE), th.sub((off * 1.15, 0.74, 2.42), HINGE)
        size = th.size(th.sub(q, p))
        claw.lathe("steel", p, th.sub(q, p), [(0, 0.055), (0.22, 0.05), (size, 0.008), (size, 0)], 8)
    for off in (-0.06, 0.06):           # lugs for the ram
        claw.beam("frame2", (off, 0.2, 0.3), (off, 0.43, 0.27), 0.035, 0.12, up=ALONG_Z)
    claw.drum("steel", (-0.09, *EYE[1:]), (0.09, *EYE[1:]), 0.03, 10)
    barrel.drum("frame", (0, 0, -0.06), (0, 0, 0.72), 0.055, 14)
    barrel.drum("frame", (-0.09, 0, 0), (0.09, 0, 0), 0.07, 12)
    rod.rod("steel", (0, 0, -0.62), (0, 0, 0), 0.03, 10)
    rod.drum("steel", (-0.04, 0, 0), (0.04, 0, 0), 0.05, 12)


def survey_array():
    """The ore scanner on the spine: a slab antenna on a slewing mast."""
    x.lathe("frame", (0, 4.05, -1.8), ALONG_Y, [(0, 0.3), (0.12, 0.3), (0.16, 0.14), (0.62, 0.11), (0.62, 0)], 24)
    x.box("frame", (-0.5, 3.98, -2.1), (0.5, 4.07, -1.5), 0.02)
    with x.at((0, 4.98, -1.85), (1, 0, 0), (0, 0.94, 0.34), (0, -0.34, 0.94)):
        x.box("bone2", (-0.95, -0.4, -0.09), (0.95, 0.4, 0.03), 0.04)
        x.box("frame2", (-0.6, -0.25, 0.02), (0.6, 0.25, 0.2), 0.05)
        x.box("dark", (-0.88, -0.34, -0.1), (0.88, 0.34, -0.088), 0.004)
        for i in range(12):
            for k in range(5):
                x.box("copper", (-0.84 + 0.143 * i, -0.3 + 0.125 * k, -0.108), (-0.735 + 0.143 * i, -0.21 + 0.125 * k, -0.098), 0)
    x.tube("dark", [(0.2, 4.85, -1.6), (0.35, 4.4, -1.45), (0.25, 4.02, -1.5)], 0.025, 8)


def spine_walk():
    """Inside, in the crew module's coordinates: glass over the crusher, hatches to the four bins."""
    s.solid("FloorSpineFwd", (-0.8, DECK - 0.1, -3.6), (0.8, DECK, CRUSH0), "deck")
    s.solid("FloorSpineAft", (-0.8, DECK - 0.1, CRUSH1), (0.8, DECK, 2.6), "deck")
    s.solid("SightGlass", (-0.4, DECK - 0.06, CRUSH0), (0.4, DECK, CRUSH1))
    n.box("glass", (-0.36, DECK - 0.05, CRUSH0 + 0.04), (0.36, DECK - 0.012, CRUSH1 - 0.04), 0)
    for sx in (-1, 1):
        s.solid("FloorSpineEdge", (sx * 0.4, DECK - 0.1, CRUSH0), (sx * 0.8, DECK, CRUSH1), "deck")
        n.box("frame", (sx * 0.36, DECK - 0.16, CRUSH0), (sx * 0.41, DECK + 0.006, CRUSH1), 0.004)
        n.stripes((sx * 0.42, DECK + 0.001, CRUSH0 if sx < 0 else CRUSH1), (0, 0, -sx), (-sx * -1 * -1, 0, 0), 1.2, 0.09, 10, 0.002)
        s.solid("SpineWall", (sx * 0.75, DECK, -3.5), (sx * 0.83, CEIL, 2.5), W)
        for z0, z1 in ((-3.45, -2.5), (-2.4, -1.1), (-1.0, 0.3), (0.4, 1.7), (1.8, 2.45)):
            th.wall_dress(n, sx * 0.75, -sx, z0, z1, pitch=1.3, rail=False)
        for k, z in enumerate((-1.75, 1.05)):
            mod.bin_hatch(n, s, sx, z, 2 * k + (1 if sx < 0 else 2), 2)
    for z in (CRUSH0, CRUSH1):
        n.box("frame", (-0.4, DECK - 0.16, z - 0.03), (0.4, DECK + 0.006, z + 0.03), 0.004)
    for t in (-1.9, -1.5):
        n.box("frame", (-0.36, DECK - 0.055, t - 0.015), (0.36, DECK - 0.002, t + 0.015), 0.004)
    s.solid("CeilingSpine", (-0.83, CEIL, -3.5), (0.83, CEIL + 0.06, 2.5), W)
    for z in (-2.45, -1.05, 0.35, 1.75):
        th.rib(n, 0.75, z, d=0.06, w=0.1)
    for z in (-3.0, -1.75, -0.35, 1.05, 2.2):
        n.box("frame2", (-0.2, CEIL - 0.05, z - 0.14), (0.2, CEIL, z + 0.14), 0.012)
        n.box("strip", (-0.16, CEIL - 0.056, z - 0.1), (0.16, CEIL - 0.049, z + 0.1), 0)
    n.box("grating", (-0.36, DECK, CRUSH1 + 0.05), (0.36, DECK + 0.008, 2.4), 0)
    s.text("CRUSHER  KEEP CLEAR WHEN AMBER", (0, DECK + 0.004, CRUSH0 - 0.14), (0, 1, 0), 0.045, (0.75, 0.5, 0.05), up=(0, 0, 1))
    s.panel("SpinePanel", (0.69, 0.72, -0.35), -Y90, "Cutter, bin and thruster access", ["mining_laser", "cargo", "rcs"])
    s.node("CargoAccess", "cargo", (0.6, 0.55, 1.05), {})
    s.node("CargoAccessPort", "cargo", (-0.6, 0.55, 1.05), {})
    s.cabin_light("SpineLight", (0, 1.4, -2.2), 3.8, 0.9)
    s.cabin_light("SpineLightAft", (0, 1.4, 1.0), 3.8, 0.9)
    s.lamp("CrusherGlow", (0, -1.05, -1.7), 2.2, 1.6, (1, 0.62, 0.25))
    s.probe("ProbeSpine", (-0.8, -0.6, -3.6), (0.8, 1.86, 2.6))


with placed((x, n), s, (0, 0, SHIFT)):
    with placed((x, n), s, (0, LIFT, 0)):
        mod.crew_module(x, n, s, "AUGER\nM-80", "THW-0552")
        spine_walk()
    with placed((x, n), s, (0, LIFT, PORTALS[2] - 5.2)):
        mod.stern_module(x, n, s, reach={20: 1.28, 70: 2.3, 200: 1.15, 290: 2.8, 340: 1.28})
        mod.sails_module(x, s, 50)
    mod.bins_module(x, s, PORTALS[:3], "OB-20   20 m³\nMAX 50 t ORE", BIN)
    for z in PORTALS:
        th.portal(x, z, line=LINE)
    both(x, frame)
    both(x, spine)
    crusher_roll()
    jaw_parts()
    crusher()
    boom()
    def to(paths): return "[" + ", ".join(f'NodePath("../{p}")' for p in paths) + "]"
    s.node("CutterRig", "cutter", (0, 0, -16), {"Claws": to(j[0] for j in JAWS), "Barrels": to(j[1] for j in JAWS), "Rods": to(j[2] for j in JAWS), "Eye": th.vec(EYE), "ClosedRad": 0.355,
                                                "Rolls": to(ROLLS), "CrusherLight": 'NodePath("../Fittings/CrusherGlow")'}, paths=("Ship", "Claws", "Barrels", "Rods", "Rolls", "CrusherLight"))
    survey_array()
    for sx, side_name in ((-1, "Port"), (1, "Stbd")):       # name boards
        x.box("bone2", (sx * 4.56, 3.43, -2.85), (sx * 4.61, 3.97, 2.05), 0.012)
        for z in (-2.2, -0.9, 0.3, 1.5):                    # stand-offs, clear of the portal corners
            x.beam("frame", (sx * 4.2, 3.7, z), (sx * 4.57, 3.7, z), 0.06, 0.1)
        s.text("TARNHOLT", (sx * 4.615, 3.69, -0.4), (sx, 0, 0), 0.4, (0.045, 0.045, 0.048))
        for z in (-2.45, 1.65):
            th.emblem(x, (sx * 4.613, 3.7, z), (0, 0, -sx), ALONG_Y, 0.46, "black")
        s.lamp(f"BinLight{side_name}", (sx * 5.4, 4.6, -0.4), 6.5, 1.2)
    s.lamp("BoomLight", (1.6, 0.9, -15.2), 5.0, 1.0)
    for name, lo, hi in (("Boom", (-0.75, -1.5, -13.6), (0.75, -0.4, -3.4)), ("Forearm", (-0.7, -1.4, -16.2), (0.7, 0.5, -13.6)), ("Cutter", (-1.2, -1.1, -18.3), (1.2, 1.35, -16.2)),
                         ("Frame", (-4.65, -1.66, -3.4), (4.65, 4.45, 2.6)), ("Stern", (-4.65, -1.66, 2.6), (4.65, 4.45, 7.8))):
        s.hull_shape(name, lo, hi)

if __name__ == "__main__":
    s.write({"ext_": x, "int_": n}, (0, DECK + LIFT, SHIFT - 6.3),
            {"roll_": (roll, ROLLS), "claw_": (claw, [j[0] for j in JAWS]), "barrel_": (barrel, [j[1] for j in JAWS]), "rod_": (rod, [j[2] for j in JAWS])})
