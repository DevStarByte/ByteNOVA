#!/usr/bin/env python3
"""Generates Scenes/Ships/Barbican.tscn: the Isenmark IM-21 Barbican, a patrol gunboat for two or three.

Run from the repo root: python3 Tools/isenmark_barbican.py. Data in Data/Ships/im21_barbican.json. Deck top at y = -0.6.
Bridge (z -8.9..-4.25; the gunner sits above and behind the pilots under a dome), crew deck (..1.05), engineering (..4.7),
airlock in the port cheek. Guns, chine, cheeks and tail blades follow the Ravelin.
"""
import math

from isenmark_kit import Ship, add, block, centre, diff, mix, section, strings, unit

DECK, CEIL, W2 = -0.6, 1.5, 1.95      # W2 = half width of the main deck
s = Ship("Barbican", "im21_barbican", seed=21)
s.standard("glass", (0.45, 0.6, 0.62), 0.9, 0.04, alpha=0.1)
s.standard("strip", (0.9, 0.85, 0.7), emit=(1, 0.9, 0.75), energy=1.5, sid="strip_mat")
s.standard("glow", (0.05, 0.05, 0.05), 0.6, 0.4, emit=(0.5, 0.75, 1), energy=5)
s.standard("form", (0.3, 0.32, 0.22), emit=(0.75, 0.85, 0.45), energy=0.9)
s.standard("lamp_red", (0.5, 0.05, 0.03), emit=(1, 0.12, 0.08), energy=3)
s.standard("lamp_green", (0.05, 0.5, 0.15), emit=(0.15, 1, 0.35), energy=3)
s.standard("lamp_white", (0.9, 0.9, 0.9), emit=(1, 0.95, 0.85), energy=2.5)
s.standard("keys", (0.05, 0.05, 0.05), emit=(0.9, 0.65, 0.3), energy=0.6)
s.standard("mark", (0.55, 0.56, 0.51), 0.0, 0.75)
s.standard("mark_red", (0.42, 0.07, 0.035), 0.0, 0.7)
s.standard("lens", (0.02, 0.035, 0.04), 0.9, 0.08)
HATCH, LOCK = (-2.65, -1.65), (-3.0, -1.3)
hz = sum(HATCH) / 2

# ------------------------------------------------------------------ hull
NOSE = [section(-10.6, 2.1, -0.12, 1.15, 0.32, 1.35, -1.15), section(-12.4, 1.35, -0.35, 0.62, 0.02, 0.8, -1.0), section(-14.0, 0.55, -0.55, 0.22, -0.4, 0.3, -0.75, 0.05)]
TUB = [section(-6.7, 2.85, 0.1, 2.15, 0.32, 1.95, -1.2), section(-8.3, 2.65, 0.02, 2.15, 0.32, 1.9, -1.2), NOSE[0]]
BODY = [section(12.3, 2.1, 0.35, 1.0, 1.5, 1.2, -0.65), section(8.0, 3.0, 0.2, 1.6, 2.25, 1.95, -1.15), section(4.8, 3.05, 0.15, 1.75, 2.25, 2.0, -1.2),
        section(1.0, 3.0, 0.12, 1.85, 2.1, 2.0, -1.2), section(-1.1, 2.95, 0.1, 1.9, 2.0, 2.0, -1.2), section(-3.2, 2.9, 0.1, 1.9, 1.95, 2.0, -1.2),
        section(-4.15, 2.9, 0.1, 1.9, 1.9, 2.0, -1.2), section(-6.7, 2.85, 0.1, 1.85, 1.8, 1.95, -1.2)]
s.hull(NOSE, caps=(False, True))
s.hull(TUB, skip=(2,), caps=(False, False))
s.hull(BODY[:5], caps=(True, False))
s.hull(BODY[4:6], skip=(3, 4, 5), caps=(False, False))      # port: the airlock takes this stretch
s.hull(BODY[5:7], caps=(False, False))
s.hull(BODY[6:], skip=(2,), caps=(False, False))            # roof open under the gunner's dome
s.collar(BODY[-1], (-W2 - 0.02, DECK - 0.1), (W2 + 0.02, CEIL))
DOME = 0.9                                                  # half width of the dome's base
for sx in (-1, 1):
    a, b = BODY[6], BODY[7]
    i = 2 if sx > 0 else 3
    q = [a[i], b[i], (sx * DOME, 1.8, -6.7), (sx * DOME, 1.9, -4.15)]
    s.armour(q if sx > 0 else [q[1], q[0], q[3], q[2]])

# ------------------------------------------------------------------ cheeks, guns, drives, wings, tail
for sx in (-1, 1):
    def cheek(z, cx, cy, hw, hh, ch):
        return block(z, sx * cx, cy, hw, hh, ch)
    full = (2.85, 0.35, 0.85, 1.6, 0.42)
    aft = [cheek(11.8, 2.85, 0.2, 0.95, 1.0, 0.36), cheek(6.8, 3.0, 0.25, 1.0, 1.4, 0.46), cheek(1.6, *full), cheek(HATCH[1], *full)]
    mid = [aft[-1], cheek(HATCH[0], *full)]
    fwd = [mid[-1], cheek(-3.3, *full), cheek(-5.6, 2.75, 0.08, 0.62, 1.0, 0.36), cheek(-7.1, 2.6, -0.05, 0.36, 0.44, 0.19)]
    inner = 4 if sx > 0 else 0
    s.hull(aft, skip=(inner,), caps=(True, False))
    s.hull(mid, skip=(inner,) if sx > 0 else (0, 4), caps=(False, False))
    s.hull(fwd, skip=(inner,), caps=(False, True))
    s.rotary_cannon(sx * 2.6, -0.05, -7.09, 2.2, 1.25)
    for k in range(7):                                      # breech vents in the sloped cheek
        z = -5.35 + 0.22 * k
        s.box("under", (sx * (3.395 + (z + 5.6) * 0.1435), 0.18, z), (0.035, 0.6, 0.09), 0.008)
    s.drive([cheek(11.8, 2.85, 0.2, 0.93, 0.98, 0.35), cheek(13.2, 2.85, 0.2, 0.72, 0.76, 0.26)],
            [cheek(11.95, 2.85, 0.2, 0.58, 0.61, 0.2), cheek(13.2, 2.85, 0.2, 0.64, 0.68, 0.22)], cheek(12.2, 2.85, 0.2, 0.45, 0.48, 0.16), (sx * 2.85, 0.2, 12.4))
    for k in range(16):                                     # drive cooling grilles
        t = (2.4 + 0.2 * k - 1.6) / 5.2
        s.box("copper", (sx * (2.85 + 0.15 * t), 1.98 - 0.3 * t, 2.4 + 0.2 * k), (0.8, 0.05, 0.06), 0.01)
    for z in (2.2, 5.6):
        t = (z - 1.6) / 5.2
        s.box("steel", (sx * (2.85 + 0.15 * t), 1.97 - 0.3 * t, z), (0.98, 0.1, 0.1), 0.02)

    # Wing with inlaid radiators
    at, n = s.blade(((sx * 3.7, -0.05, 1.0), (sx * 3.85, -0.05, 10.4)), ((sx * 8.2, -0.75, 7.4), (sx * 8.2, -0.75, 10.7)), 0.5, 0.14)
    for side in (-1, 1):
        def on(k, c, h):
            return add(at(k, c, side), n, side * h)
        for k0, k1 in ((0.10, 0.31), (0.34, 0.56), (0.59, 0.81)):
            s.solid("under", [on(k0, 0.25, 0.002), on(k1, 0.25, 0.002), on(k1, 0.70, 0.002), on(k0, 0.70, 0.002)], [on(k0, 0.25, 0.016), on(k1, 0.25, 0.016), on(k1, 0.70, 0.016), on(k0, 0.70, 0.016)])
            for j in range(17):
                c = 0.265 + 0.42 * j / 16
                s.strut("copper", on(k0 + 0.008, c, 0.035), on(k1 - 0.008, c, 0.035), 0.055, 0.045, n, 0.01)
        s.strut("plate2", on(0.07, 0.745, 0.014), on(0.84, 0.745, 0.014), 0.06, 0.035, n)
        for k in (0.2, 0.45, 0.7):
            s.strut("steel", on(k, 0.72, 0.04), on(k, 0.97, 0.03), 0.09, 0.09, n)
    s.strut("form", on(0.87, 0.3, 0.004), on(0.87, 0.65, 0.004), 0.06, 0.012, n, 0.003)
    s.box("lamp_red" if sx < 0 else "lamp_green", (sx * 8.22, -0.75, 7.55), (0.06, 0.07, 0.3))
    s.strut("plate2", (sx * 3.82, -0.05, 1.4), (sx * 3.98, -0.05, 10.3), 0.28, 0.66, ch=0.13)

    # Tail blade
    at, n = s.blade(((sx * 3.05, 1.35, 6.9), (sx * 2.85, 1.0, 11.6)), ((sx * 4.35, 4.3, 10.4), (sx * 4.35, 4.3, 12.5)), 0.34, 0.1, tipmat="plate2")
    for side in (-1, 1):
        def on(k, c, h):
            return add(at(k, c, side), n, side * h)
        s.strut("steel", on(0.05, 0.725, 0.0), on(0.84, 0.725, 0.0), 0.045, 0.025, n)
        s.solid("red", [on(0.66, 0.24, 0.001), on(0.75, 0.24, 0.001), on(0.75, 0.7, 0.001), on(0.66, 0.7, 0.001)], [on(0.66, 0.24, 0.006), on(0.75, 0.24, 0.006), on(0.75, 0.7, 0.006), on(0.66, 0.7, 0.006)])
        s.strut("form", on(0.25, 0.3, 0.004), on(0.25, 0.6, 0.004), 0.07, 0.012, n, 0.003)
    s.strut("plate2", (sx * 3.0, 1.45, 6.6), (sx * 2.85, 1.12, 11.75), 0.46, 0.26, ch=0.07)
    s.box("lamp_white", (sx * 4.35, 4.28, 12.45), (0.06, 0.07, 0.12))
    # Chine strakes on the nose
    s.blade(((sx * 1.15, -0.4, -12.6), (sx * 1.95, -0.16, -10.4)), ((sx * 2.4, -0.48, -11.2), (sx * 2.5, -0.44, -10.4)), 0.15, 0.06, "plate2", "plate2", 0.8)
    # Landing skids
    s.box("gun", (sx * 2.2, -1.6, 5.2), (0.44, 0.1, 3.4), 0.03)
    for z in (4.2, 6.2):
        s.strut("steel", (sx * 1.75, -1.05, z), (sx * 2.2, -1.57, z), 0.18, 0.22)
        s.cyl("steel", (sx * 2.05, -1.0, z + 0.28), (sx * 2.2, -1.55, z), 0.055, n=10)
    for x, y, z in ((1.55, 0.06, -11.0), (1.28, -1.02, -11.0), (2.3, 1.35, 11.0), (2.3, -0.86, 11.0)):
        s.rcs(sx, sx * x, y, z, 1 if y > -0.5 else -1)
    # Missile bays: hatches in the belly, hinges, warning bar
    s.box("plate2", (sx * 1.0, -1.235, 3.6), (1.5, 0.05, 3.0), 0.02)
    for z in (2.4, 3.6, 4.8):
        s.box("steel", (sx * 0.22, -1.24, z), (0.12, 0.06, 0.34), 0.015)
    s.box("red", (sx * 1.0, -1.265, 2.2), (1.4, 0.01, 0.07), 0.002)
s.box("gun", (0, -1.6, -9.0), (0.5, 0.1, 1.8), 0.03)
for z in (-9.5, -8.5):
    s.strut("steel", (0, -1.05, z), (0, -1.57, z), 0.2, 0.17, (0, 0, 1))

# ------------------------------------------------------------------ dorsal spine, turret ring, tail, chin
s.hull([block(12.1, 0, 1.6, 0.36, 0.18, 0.11), block(8.0, 0, 2.35, 0.55, 0.3, 0.17), block(4.3, 0, 2.4, 0.6, 0.3, 0.17)], skip=(6,), cell=(1.4, 0.6), mats=("plate2",))
s.hull([block(1.6, 0, 2.2, 0.6, 0.25, 0.15), block(-2.2, 0, 2.05, 0.55, 0.2, 0.12), block(-3.9, 0, 1.93, 0.45, 0.1, 0.06)], skip=(6,), cell=(1.4, 0.6), mats=("plate2",))
for k in range(11):
    s.box("under", (0, 2.67 - 0.0035 * k, 5.0 + 0.27 * k), (0.66, 0.06, 0.14), 0.01)
PIVOT = (0, 3.2, 3.0)
s.cyl("plate2", (0, 2.05, 3.0), (0, 2.62, 3.0), 1.35, 1.2, 12)
s.cyl("steel", (0, 2.62, 3.0), (0, 2.72, 3.0), 1.08, n=32)
s.bolts("gun", [(1.14 * math.cos(math.pi * k / 12), 2.62, 3.0 + 1.14 * math.sin(math.pi * k / 12)) for k in range(24)], (0, 1, 0), 0.03, 0.025)
s.cyl("gun", (0, 0.45, 12.25), (0, 0.45, 12.6), 0.72, 0.62, 24)
s.cyl("glow", (0, 0.45, 12.6), (0, 0.45, 12.62), 0.3, n=24)
for k in range(12):
    a = 2 * math.pi * k / 12
    s.strut("copper", (0.47 * math.cos(a), 0.45 + 0.47 * math.sin(a), 12.35), (0.42 * math.cos(a), 0.45 + 0.42 * math.sin(a), 12.75), 0.09, 0.09)
for sx in (-1, 1):
    s.box("plate2", (sx * 0.72, -0.42, 12.3), (0.85, 0.36, 0.25), 0.05)
    for k in range(8):
        p = (sx * 0.72 - 0.27 + 0.18 * (k % 4), -0.34 - 0.16 * (k // 4))
        s.cyl("under", (*p, 12.42), (*p, 12.45), 0.055, n=10)
s.solid("lens", [(-0.4, -1.0, -11.6), (0.4, -1.0, -11.6), (0.32, -0.88, -12.8), (-0.32, -0.88, -12.8)], [(-0.27, -1.36, -11.75), (0.27, -1.36, -11.75), (0.18, -1.26, -12.45), (-0.18, -1.26, -12.45)])
s.box("steel", (0, -1.02, -12.2), (0.88, 0.06, 1.35), 0.02)
for x in (-0.1, 0.1):
    s.cyl("steel", (x, -0.56, -14.0), (x, -0.57, -14.5 - x), 0.035, 0.012, 8)
for x, y, z, h in ((0.9, 1.9, 9.2, 0.9), (-0.9, 1.9, 9.8, 0.7), (1.2, 2.0, 0.2, 0.45)):
    s.solid("gun", [(x - 0.025, y, z), (x + 0.025, y, z), (x + 0.025, y, z + 0.5), (x - 0.025, y, z + 0.5)],
            [(x - 0.01, y + h, z + 0.4), (x + 0.01, y + h, z + 0.4), (x + 0.01, y + h, z + 0.58), (x - 0.01, y + h, z + 0.58)])
s.cyl("steel", (-1.2, 2.0, 0.3), (-1.2, 2.3, 0.3), 0.07, n=10)        # comms dish, stowed
s.cyl("plate2", (-1.2, 2.3, 0.3), (-1.2, 2.42, 0.3), 0.15, 0.48, 20)
for sx in (-1, 1):
    for z in (-3.6, -2.4, -1.2, 0.0):                                # EVA handholds along the roof
        y = 2.0 + 0.03 * (z + 1.1) if z > -1.1 else 2.0 + 0.024 * (z + 1.1)
        s.strut("red", (sx * 1.5, y + 0.2, z - 0.2), (sx * 1.5, y + 0.2, z + 0.2), 0.035, 0.035)
        for e in (-0.18, 0.18):
            s.strut("red", (sx * 1.5, y - 0.02, z + e), (sx * 1.5, y + 0.2, z + e), 0.035, 0.035)
    s.box("form", (sx * 3.735, 1.15, 0.2 if sx > 0 else -0.55), (0.012, 0.06, 0.8), 0.003)

# ------------------------------------------------------------------ bridge canopy and gunner's dome
inside = (0, 0.6, -7.8)


def port(p):
    return (-p[0], p[1], p[2])


def frame(edges, look):
    for a, b, w, mat in edges:
        for m in (lambda p: p, port):
            s.strut(mat, m(a), m(b), w, 0.08, unit(diff(centre((m(a), m(b))), look)), 0.018)


A, B, C, D, E1 = (1.15, 0.33, -10.6), (2.15, 0.33, -8.3), (1.3, 1.62, -8.3), (1.3, 1.62, -6.68), (2.15, 0.33, -6.68)
s.pane("glass_front", [port(A), A, C, port(C)], inside)
s.pane("glass_roof", [port(C), C, D, port(D)], inside)
for m, sd in ((lambda p: p, "r"), (port, "l")):
    s.pane(f"glass_quarter_{sd}", [m(A), m(B), m(C)], inside)
    s.pane(f"glass_side_{sd}", [m(B), m(E1), m(D), m(C)], inside)
frame([(A, C, 0.08, "gun"), (A, B, 0.1, "plate2"), (B, C, 0.12, "plate2"), (C, D, 0.1, "plate2"), (B, E1, 0.12, "plate2"), (E1, D, 0.16, "plate2")], inside)
s.strut("gun", (0, 0.36, -10.56), (0, 1.63, -8.3), 0.07, 0.08, (0, 1, 0))
s.strut("gun", (0, 1.63, -8.3), (0, 1.63, -6.7), 0.07, 0.07)
s.strut("gun", port(A), A, 0.1, 0.1)
s.strut("plate2", port(C), C, 0.14, 0.1)
s.strut("plate2", port(D), D, 0.3, 0.16)
eye = (0, 2.1, -5.7)
P, Q, P2, Q2 = (DOME, 1.84, -6.7), (DOME, 1.92, -4.2), (0.62, 2.8, -6.25), (0.62, 2.8, -4.32)
s.pane("dome_front", [port(P), P, P2, port(P2)], eye)
s.pane("dome_back", [port(Q), Q, Q2, port(Q2)], eye)
s.pane("dome_top", [port(P2), P2, Q2, port(Q2)], eye)
for m, sd in ((lambda p: p, "r"), (port, "l")):
    s.pane(f"dome_side_{sd}", [m(P), m(Q), m(Q2), m(P2)], eye)
frame([(P, P2, 0.08, "gun"), (Q, Q2, 0.1, "plate2"), (P, Q, 0.12, "plate2"), (P2, Q2, 0.07, "gun"), (mix(P, Q, 0.55), mix(P2, Q2, 0.55), 0.05, "gun")], eye)
for a, w in ((P, 0.12), (Q, 0.14), (P2, 0.07), (Q2, 0.09)):
    s.strut("plate2" if w > 0.1 else "gun", port(a), a, w, 0.09)

# ------------------------------------------------------------------ port hatch surround
for z in (HATCH[0] - 0.1, HATCH[1] + 0.1):
    s.span("red", (-3.8, -0.7, z - 0.05), (-3.68, 1.56, z + 0.05), 0.02)
for y in (-0.7, 1.52):
    s.span("steel", (-3.86, y - 0.035, HATCH[0] - 0.12), (-3.68, y + 0.035, -0.45), 0.012)
s.span("plate2", (-3.715, -0.84, HATCH[0]), (-3.62, -0.69, HATCH[1]), 0.01)
s.span("gun", (-4.0, -0.86, HATCH[0]), (-3.68, -0.79, HATCH[1]), 0.02)
s.strut("red", (-3.86, -0.2, HATCH[0] - 0.32), (-3.86, 1.1, HATCH[0] - 0.32), 0.035, 0.035)
for y in (-0.18, 1.08):
    s.strut("red", (-3.69, y, HATCH[0] - 0.32), (-3.86, y, HATCH[0] - 0.32), 0.035, 0.035)
s.box("lamp_white", (-3.56, 1.8, hz), (0.14, 0.07, 0.5))

# ------------------------------------------------------------------ the turret head (turns about PIVOT)
s.group = "Turret"
s.solid("plate", [(-0.95, 2.74, 2.1), (0.95, 2.74, 2.1), (1.0, 2.74, 4.1), (-1.0, 2.74, 4.1)], [(-0.55, 3.62, 2.75), (0.55, 3.62, 2.75), (0.62, 3.62, 3.95), (-0.62, 3.62, 3.95)])
s.solid("plate2", [(-0.72, 2.76, 1.7), (0.72, 2.76, 1.7), (0.8, 2.76, 2.2), (-0.8, 2.76, 2.2)], [(-0.5, 3.38, 1.9), (0.5, 3.38, 1.9), (0.6, 3.5, 2.6), (-0.6, 3.5, 2.6)])
s.box("plate2", (0, 3.12, 4.2), (1.3, 0.62, 0.4), 0.08)
for sx in (-1, 1):
    x = sx * 0.34
    s.box("gun", (x, 3.22, 1.68), (0.3, 0.34, 0.5), 0.05)
    s.cyl("gun", (x, 3.22, 1.5), (x, 3.22, 0.55), 0.11, 0.095, 12)
    s.cyl("gun", (x, 3.22, 0.6), (x, 3.22, -0.75), 0.055, 0.05, 12)
    s.box("steel", (x, 3.22, -0.85), (0.17, 0.15, 0.3), 0.03)
    for dz in (-0.78, -0.88):
        s.box("under", (x, 3.22, dz), (0.175, 0.07, 0.04), 0.004)
    s.cyl("under", (x, 3.22, -1.0), (x, 3.22, -1.004), 0.042, n=10)
    for z in (1.3, 1.1, 0.9, 0.7):
        s.cyl("steel", (x, 3.22, z), (x, 3.22, z - 0.05), 0.122, n=12)
    s.box("steel", (sx * 0.92, 3.0, 3.1), (0.18, 0.3, 1.1), 0.05)       # ammunition feeds
    s.box("red", (sx * 0.6, 3.63, 3.3), (0.05, 0.012, 0.8), 0.003)
s.box("gun", (0.32, 3.76, 2.95), (0.3, 0.26, 0.42), 0.05)
s.box("lens", (0.32, 3.78, 2.735), (0.2, 0.14, 0.02), 0.006)
s.group = "Exterior"

# ------------------------------------------------------------------ walkable structure
W = s.wall


def pairs(name, lo, hi, mat="wall"):
    W(name + "R", lo, hi, mat)
    W(name + "L", (-hi[0], lo[1], lo[2]), (-lo[0], hi[1], hi[2]), mat)


W("FloorBridge", (-W2, DECK - 0.08, -9.0), (W2, DECK, -4.25), "deck")
W("FloorCrew", (-W2, DECK - 0.08, -4.25), (W2, DECK, 1.05), "deck")
W("FloorEng", (-W2, DECK - 0.08, 1.05), (W2, DECK, 4.8), "deck")
W("FloorAirlock", (-3.64, DECK - 0.08, -3.1), (-W2, DECK, -1.2), "deck")
W("CeilingCrew", (-W2 - 0.05, CEIL, -4.2), (W2 + 0.05, CEIL + 0.06, 4.8))
W("CeilingAirlock", (-3.6, CEIL, -3.1), (-W2 - 0.1, CEIL + 0.06, -1.2))
pairs("CeilingBridge", (0.85, CEIL, -6.7), (W2 + 0.05, CEIL + 0.06, -4.2))
W("DomeWellFwd", (-0.85, CEIL, -6.75), (0.85, 1.84, -6.65))
W("DomeWellAft", (-0.85, CEIL, -4.3), (0.85, 1.92, -4.2))
pairs("DomeWell", (0.85, CEIL, -6.7), (0.93, 1.9, -4.2))
pairs("BridgeWall", (W2, DECK, -6.7), (W2 + 0.1, CEIL, -4.2))
pairs("PilotWall", (W2, DECK, -8.9), (W2 + 0.1, 0.24, -6.7))
pairs("PilotSill", (W2, 0.24, -8.3), (W2 + 0.22, 0.32, -6.7), "wall_dark")
pairs("DashSide", (1.35, DECK, -9.3), (W2, 0.28, -8.87), "wall_dark")
pairs("DashOver", (0.55, -0.15, -9.3), (1.35, 0.28, -8.87), "wall_dark")
W("DashMid", (-0.55, DECK, -9.3), (0.55, 0.28, -8.87), "wall_dark")
pairs("FootwellEnd", (0.55, DECK, -9.3), (1.35, -0.15, -9.2), "wall_dark")
pairs("SideConsole", (1.6, DECK, -8.87), (W2, 0.18, -7.4), "wall_dark")
W("CentreConsole", (-0.24, DECK, -8.87), (0.24, 0.18, -7.5), "wall_dark")
for sx in (-1, 1):
    W("SeatBase", (sx * 0.92 - 0.27, -0.3, -8.1), (sx * 0.92 + 0.27, -0.16, -7.61), "wall_dark")
    W("SeatBack", (sx * 0.92 - 0.27, -0.16, -7.67), (sx * 0.92 + 0.27, 0.8, -7.53), "wall_dark")
W("GunnerPlatform", (-0.6, 0.57, -6.6), (0.6, 0.65, -5.1), "deck")
W("GunnerBase", (-0.56, DECK, -6.55), (0.56, 0.57, -5.14))
W("GunnerRest", (-0.35, 0.65, -6.58), (0.35, 0.9, -6.2), "wall_dark")
W("GunnerSeatBase", (-0.27, 1.05, -6.12), (0.27, 1.19, -5.68), "wall_dark")
W("GunnerSeatBack", (-0.27, 1.19, -5.76), (0.27, 2.0, -5.66), "wall_dark")
BD = (0.72, 1.66)                                            # bridge door: starboard of the ladder
W("BulkheadBridgeL", (-W2 - 0.05, DECK, -4.3), (BD[0], CEIL, -4.2))
W("BulkheadBridgeR", (BD[1], DECK, -4.3), (W2 + 0.05, CEIL, -4.2))
W("BulkheadBridgeTop", (BD[0], 1.32, -4.3), (BD[1], CEIL, -4.2))
W("CrewWallStbd", (W2, DECK, -4.2), (W2 + 0.1, CEIL, 1.0))
W("CrewWallPortFwd", (-W2 - 0.1, DECK, -4.2), (-W2, CEIL, HATCH[0]))
W("CrewWallPortAft", (-W2 - 0.1, DECK, HATCH[1]), (-W2, CEIL, 1.0))
W("CrewWallPortTop", (-W2 - 0.1, 1.38, HATCH[0]), (-W2, CEIL, HATCH[1]))
W("BulkheadEngL", (-W2 - 0.05, DECK, 1.0), (-0.47, CEIL, 1.1))
W("BulkheadEngR", (0.47, DECK, 1.0), (W2 + 0.05, CEIL, 1.1))
W("BulkheadEngTop", (-0.47, 1.32, 1.0), (0.47, CEIL, 1.1))
pairs("EngWall", (W2, DECK, 1.1), (W2 + 0.1, CEIL, 4.7))
W("EngAft", (-W2 - 0.05, DECK, 4.7), (W2 + 0.05, CEIL, 4.8))
W("AirlockFwd", (-3.64, DECK, -3.1), (-W2 - 0.1, CEIL, -3.0))
W("AirlockAft", (-3.64, DECK, -1.3), (-W2 - 0.1, CEIL, -1.2))
W("AirlockOuterFwd", (-3.64, DECK, -3.0), (-3.55, CEIL, HATCH[0]))
W("AirlockOuterAft", (-3.64, DECK, HATCH[1]), (-3.55, CEIL, -1.3))
W("HatchSill", (-3.76, DECK - 0.08, HATCH[0] - 0.05), (-3.64, DECK, HATCH[1] + 0.05), "wall_dark")
W("HatchLintel", (-3.76, 1.44, HATCH[0] - 0.05), (-3.55, CEIL + 0.05, HATCH[1] + 0.05), "wall_dark")
# furniture crew walk round
W("SuitLockerBody", (-W2, DECK, -4.15), (-1.5, 1.35, -3.35))
for y in (DECK + 0.3, DECK + 1.25):
    W("Bunk", (-W2, y, -1.1), (-1.2, y + 0.08, 0.92), "wall_dark")
W("BunkEnd", (-W2, DECK, -1.2), (-1.2, CEIL, -1.1))
W("Galley", (1.4, DECK, -3.3), (W2, 0.32, -2.0))
W("GalleyUpper", (1.6, 0.95, -3.3), (W2, 1.42, -2.0))
W("Table", (1.05, 0.12, -1.15), (W2, 0.17, -0.45), "wall_dark")
W("BenchFwd", (1.05, DECK, -1.85), (W2, -0.13, -1.45))
W("BenchAft", (1.05, DECK, -0.15), (W2, -0.13, 0.25))
W("Lockers", (1.5, DECK, 0.35), (W2, 1.3, 0.95))
W("EngConsole", (-W2, DECK, 1.6), (-1.45, 0.3, 3.2), "wall_dark")
W("EngConsoleUpper", (-W2, 0.3, 1.6), (-1.78, 1.25, 3.2), "wall_dark")
W("LifeSupport", (-W2, DECK, 3.5), (-1.4, 1.1, 4.6), "wall_dark")
W("ShieldRack", (1.42, DECK, 1.5), (W2, 1.3, 2.9), "wall_dark")
W("CapacitorRack", (1.42, DECK, 3.05), (W2, 1.3, 4.5), "wall_dark")
W("Extinguisher", (-0.72, 0.1, 0.83), (-0.58, 0.55, 0.98), "mark_red", merge=False)

# ------------------------------------------------------------------ bridge fittings
s.group = "Interior"
s.faces("in_dark", [((-1.13, 0.3, -10.55), (-2.0, 0.3, -8.85), (2.0, 0.3, -8.85), (1.13, 0.3, -10.55))])
s.box("rubber", (0, 0.3, -8.85), (3.8, 0.05, 0.07), 0.022)
s.box("in_panel", (0, 0.02, -8.8), (2.6, 0.3, 0.06), 0.02)
for x in (-0.92, 0.92):
    s.seat(x, DECK, -7.85, (-0.85, 0.85))
    for k in range(9):
        s.box("keys" if k % 3 == 1 else "gun", (x - 0.36 + 0.09 * k, 0.245, -8.73), (0.05, 0.028, 0.03), 0.005)
    for dx, rot in ((-0.33, 0.25), (0.33, -0.25)):
        ax = ((math.cos(rot), 0, -math.sin(rot)), (0, 1, 0), (math.sin(rot), 0, math.cos(rot)))
        s.box("in_dark", (x + dx - ax[2][0] * 0.08, 0.32, -8.72 - ax[2][2] * 0.08), (0.56, 0.44, 0.07), 0.02, ax)
for sx in (-1, 1):
    s.box("in_panel", (sx * 1.775, 0.19, -8.1), (0.33, 0.03, 1.4), 0.01)
    s.box("in_panel", (sx * 0.13, 0.19, -8.18), (0.24, 0.03, 1.3), 0.01)
    s.strut("in_dark", (sx * 2.04, 0.34, -8.2), (sx * 1.24, 1.55, -8.2), 0.06, 0.06)
    s.box("in_dark", (sx * 2.03, 0.33, -7.5), (0.2, 0.05, 1.6), 0.02)
    for r in range(3):
        for c in range(5):
            s.box("keys" if (r + c) % 4 == 0 else "gun", (sx * (1.7 + 0.085 * r), 0.212, -8.62 + 0.05 * c), (0.05, 0.016, 0.03), 0.004)
            s.box("keys" if (2 * r + c) % 5 == 0 else "gun", (sx * (0.05 + 0.075 * r), 0.212, -8.7 + 0.05 * c), (0.045, 0.016, 0.03), 0.004)
    for z in (-6.55, -4.4):
        s.box("in_light", (sx * (W2 - 0.03), 0.45, z), (0.06, 2.1, 0.09), 0.015)
    for y in (0.95, 1.05, 1.15):
        s.cyl("copper" if y == 1.05 else "steel", (sx * (W2 - 0.04), y, -6.5), (sx * (W2 - 0.04), y, -4.4), 0.022, n=8)
    s.box("in_dark", (sx * 1.4, CEIL - 0.02, -5.45), (0.16, 0.04, 2.1), 0.01)
    s.box("strip", (sx * 1.4, CEIL - 0.043, -5.45), (0.09, 0.012, 2.0), 0.003)
    # gunner's grips and rails
    s.strut("rubber", (sx * 0.28, 1.35, -6.32), (sx * 0.28, 1.5, -6.34), 0.045, 0.05, (0, 0, 1), 0.015)
    s.strut("steel", (sx * 0.28, 1.36, -6.32), (sx * 0.12, 1.2, -6.48), 0.035, 0.035)
    s.box("seat", (sx * 0.23, 1.23, -5.9), (0.1, 0.1, 0.42), 0.03)
    s.strut("red", (sx * 0.72, 1.62, -6.3), (sx * 0.72, 1.62, -4.6), 0.03, 0.03)
    for z in (-6.2, -4.7):
        s.box("steel", (sx * 0.78, 1.62, z), (0.13, 0.05, 0.05), 0.01)
s.box("in_dark", (0, 1.12, -6.5), (0.6, 0.4, 0.12), 0.03)
s.cyl("steel", (0, 0.65, -5.88), (0, 1.06, -5.88), 0.07, n=12)
s.box("seat", (0, 1.23, -5.9), (0.36, 0.09, 0.42), 0.03)
for k in range(4):
    s.box("seat", (0, 1.38 + 0.17 * k, -5.79), (0.44, 0.155, 0.08), 0.025)
for z in (-6.2, -5.7, -5.3):                                         # stowage drawers under the platform
    for sx in (-1, 1):
        s.box("in_panel", (sx * 0.57, 0.0, z + 0.02), (0.02, 1.0, 0.4), 0.008)
        s.box("steel", (sx * 0.59, 0.36, z + 0.02), (0.02, 0.025, 0.2), 0.006)
s.box("red", (0, 0.655, -5.12), (1.18, 0.012, 0.05), 0.003)
for x, y0, y1 in ((BD[0] - 0.05, DECK, 1.36), (BD[1] + 0.05, DECK, 1.36)):
    for z in (-4.32, -4.18):
        s.strut("in_light", (x, y0, z), (x, y1, z), 0.05, 0.08, (0, 0, 1))
for z in (-4.32, -4.18):
    s.box("in_light", (sum(BD) / 2, 1.36, z), (1.06, 0.08, 0.05), 0.012)

# ------------------------------------------------------------------ crew deck, engineering, airlock fittings
for z in (-4.05, -1.4, 0.88, 1.2, 4.55):
    s.box("in_light", (0, CEIL - 0.035, z), (2 * W2, 0.07, 0.1), 0.015)
    for sx in (-1, 1):
        s.box("in_light", (sx * (W2 - 0.03), 0.45, z), (0.06, 2.1, 0.09), 0.015)
for sx in (-1, 1):
    for z0, z1 in ((-3.9, 0.8), (1.3, 4.4)):
        s.box("in_dark", (sx * 0.75, CEIL - 0.02, (z0 + z1) / 2), (0.16, 0.04, z1 - z0), 0.01)
        s.box("strip", (sx * 0.75, CEIL - 0.043, (z0 + z1) / 2), (0.09, 0.012, z1 - z0 - 0.1), 0.003)
for x, r, mat in ((0, 0.045, "copper"), (0.12, 0.028, "steel"), (-0.12, 0.028, "steel"), (0.21, 0.02, "gun")):
    s.cyl(mat, (x, CEIL - 0.08, -4.15), (x, CEIL - 0.08, 0.98), r, n=10)
    s.cyl(mat, (x, CEIL - 0.08, 1.12), (x, CEIL - 0.08, 4.65), r, n=10)
for y in (DECK + 0.3, DECK + 1.25):                                  # bunks: mattress, pillow, straps, lamp, curtain rail
    s.box("fabric", (-1.57, y + 0.14, -0.09), (0.68, 0.12, 1.94), 0.035)
    s.box("seat", (-1.57, y + 0.23, -0.88), (0.46, 0.09, 0.3), 0.035)
    s.box("strip", (-W2 + 0.02, y + 0.55, -0.85), (0.02, 0.06, 0.26), 0.004)
    s.box("in_light", (-1.2, y + 0.1, 0.1), (0.03, 0.2, 1.1), 0.01)
    for z in (-0.35, 0.45):
        s.box("gun", (-1.57, y + 0.205, z), (0.7, 0.012, 0.05), 0.003)
s.box("in_panel", (-1.21, DECK + 0.14, -0.09), (0.02, 0.26, 1.9), 0.008)
for y in (-0.35, 0.05, 0.45, 0.85):                                  # rungs to the upper bunk
    s.box("steel", (-1.185, y, 0.8), (0.03, 0.03, 0.24), 0.008)
for z in (-2.97, -2.33):                                             # galley fronts, counter, heater, cups
    s.box("in_panel", (1.39, -0.16, z), (0.02, 0.8, 0.6), 0.008)
    s.box("steel", (1.37, 0.16, z), (0.02, 0.025, 0.2), 0.006)
    s.box("in_panel", (1.59, 1.18, z), (0.02, 0.42, 0.6), 0.008)
    s.box("steel", (1.575, 1.02, z), (0.02, 0.02, 0.2), 0.006)
s.box("in_dark", (1.66, 0.335, -2.65), (0.58, 0.03, 1.32), 0.01)
s.box("steel", (1.74, 0.5, -2.95), (0.3, 0.3, 0.34), 0.03)
s.box("keys", (1.587, 0.58, -2.95), (0.01, 0.05, 0.16), 0.002)
s.cyl("steel", (1.62, 0.35, -2.4), (1.62, 0.44, -2.4), 0.04, 0.045, 12)
s.cyl("steel", (1.72, 0.35, -2.28), (1.72, 0.44, -2.28), 0.04, 0.045, 12)
s.cyl("steel", (1.3, DECK, -0.8), (1.3, 0.12, -0.8), 0.045, n=12)
for z in (-1.65, 0.05):
    s.box("seat", (1.5, -0.09, z), (0.88, 0.08, 0.38), 0.03)
    s.box("seat", (1.9, 0.3, z), (0.07, 0.5, 0.38), 0.03)
s.box("in_panel", (1.49, 0.35, 0.65), (0.02, 1.75, 0.54), 0.008)
s.box("steel", (1.47, 0.4, 0.45), (0.03, 0.22, 0.03), 0.01)
s.box("in_panel", (-1.49, 0.38, -3.75), (0.02, 1.8, 0.7), 0.008)
s.box("steel", (-1.47, 0.38, -3.48), (0.03, 0.22, 0.03), 0.01)
for k in range(5):
    s.box("under", (-1.478, 1.1 - 0.04 * k, -3.75), (0.01, 0.015, 0.4), 0.003)
s.box("in_dark", (-1.1, -0.05, -4.17), (0.62, 0.8, 0.06), 0.02)      # crew side of the bridge bulkhead: cable trunk, breaker box, kick plate
for k in range(6):
    s.box("keys" if k == 4 else "gun", (-1.32 + 0.088 * k, 0.18, -4.13), (0.05, 0.08, 0.03), 0.008)
    s.box("in_light", (-1.32 + 0.088 * k, 0.05, -4.135), (0.06, 0.03, 0.01), 0.002)
for x in (-0.98, -1.1, -1.22):
    s.cyl("copper" if x == -1.1 else "steel", (x, 0.35, -4.16), (x, CEIL, -4.16), 0.022, n=8)
s.box("in_dark", (-0.4, DECK + 0.1, -4.185), (2.1, 0.2, 0.03), 0.01)
for z in (0.97, 1.13):                                               # engineering door frame
    for sx in (-1, 1):
        s.strut("in_light", (sx * 0.52, DECK, z), (sx * 0.52, 1.36, z), 0.08, 0.05, (1, 0, 0))
    s.box("in_light", (0, 1.36, z), (1.12, 0.08, 0.05), 0.012)
s.box("in_panel", (-1.69, 0.315, 2.4), (0.52, 0.03, 1.6), 0.01)     # engineering console keys
for r in range(3):
    for c in range(12):
        s.box("keys" if (r * 5 + c) % 7 == 0 else "gun", (-1.52 - 0.07 * r, 0.336, 1.85 + 0.1 * c), (0.045, 0.016, 0.06), 0.004)
for x0, zs, mat in ((1.41, (1.85, 2.55), "in_panel"), (1.41, (3.4, 4.15), "in_panel")):
    for z in zs:
        for y in (-0.36, 0.04, 1.0):
            s.box(mat, (x0, y, z), (0.03, 0.34, 0.62), 0.01)
            s.box("steel", (x0 - 0.025, y, z - 0.22), (0.03, 0.18, 0.025), 0.008)
            s.box("keys", (x0 - 0.018, y + 0.1, z + 0.1), (0.008, 0.02, 0.1), 0.002)
    s.cyl("copper", (1.7, 1.3, zs[0]), (1.7, CEIL, zs[0]), 0.06, n=10)
for k in range(10):
    s.box("steel", (-1.385, -0.45 + 0.06 * k, 4.05), (0.03, 0.02, 0.9), 0.005)
s.cyl("in_light", (-1.68, 1.27, 3.6), (-1.68, 1.27, 4.5), 0.16, n=16)
for z in (3.75, 4.35):
    s.cyl("steel", (-1.68, 1.27, z), (-1.68, 1.27, z + 0.05), 0.168, n=16)
s.box("in_dark", (0, 0.45, 4.68), (1.3, 1.8, 0.05), 0.02)            # reactor hatch
for x in (-0.55, 0.55):
    for y in (-0.3, 0.2, 0.7, 1.2):
        s.cyl("steel", (x, y, 4.66), (x, y, 4.63), 0.03, n=6)
s.box("red", (0, -0.15, 4.653), (1.0, 0.05, 0.006), 0.001)
for x in (-1.0, -0.86, 0.9, 1.04):
    s.cyl("copper", (x, DECK, 4.64), (x, CEIL, 4.64), 0.045, n=10)
s.box("in_dark", (-2.8, CEIL - 0.02, hz), (0.7, 0.04, 0.34), 0.01)   # airlock
s.box("strip", (-2.8, CEIL - 0.045, hz), (0.58, 0.012, 0.22), 0.003)
for z, d in ((-2.96, 1), (-1.34, -1)):
    s.strut("red", (-3.3, 0.35, z + d * 0.05), (-2.3, 0.35, z + d * 0.05), 0.03, 0.03)
    for x in (-3.28, -2.32):
        s.box("steel", (x, 0.35, z), (0.05, 0.05, 0.09), 0.01)
    for k in range(6):
        s.box("under", (-2.8, -0.42 + 0.04 * k, z - d * 0.03), (0.7, 0.018, 0.02), 0.004)
for z in (HATCH[0] - 0.04, HATCH[1] + 0.04):
    s.box("red", (-3.53, 0.42, z), (0.04, 2.04, 0.05), 0.01)
    s.box("in_light", (-W2 + 0.02, 0.4, z), (0.05, 2.0, 0.07), 0.012)
s.box("in_light", (-W2 + 0.02, 1.41, hz), (0.05, 0.07, 1.15), 0.012)
s.box("in_dark", (-1.94, 0.4, -3.0), (0.02, 1.9, 0.6), 0.008)
s.logo("mark", (0, 1.05, 4.654), (-1, 0, 0), (0, 1, 0), 0.34)
s.logo("mark", (-0.6, 0.75, -4.196), (1, 0, 0), (0, 1, 0), 0.4)
s.group = "Exterior"

# ------------------------------------------------------------------ markings
Y90 = math.pi / 2
s.logo("mark", (3.727, 0.55, -2.35), (0, 0, -1), (0, 1, 0), 1.3)
s.logo("mark", (-3.727, 0.5, -0.65), (0, 0, 1), (0, 1, 0), 0.95)
s.text("NameStbd", "IM-21 BARBICAN", (3.73, 0.7, -0.2), (0, Y90, 0), 0.34)
s.text("MakerStbd", "ISENMARK ARSENAL", (3.73, 0.32, -0.2), (0, Y90, 0), 0.17)
s.text("NamePort", "IM-21", (-3.73, 0.7, 0.55), (0, -Y90, 0), 0.34)
s.text("MakerPort", "ISENMARK", (-3.73, 0.36, 0.55), (0, -Y90, 0), 0.15)
s.text("Rescue", "RESCUE\\nOPENS AT VACUUM ONLY", (-3.73, -0.4, -3.05), (0, -Y90, 0), 0.05, (0.8, 0.2, 0.12))
for name, text, pos, rot, h in (("LabelLock", "AIRLOCK", (-1.925, 1.05, -3.0), (0, Y90, 0), 0.07), ("LabelShield", "SHIELD", (1.39, 1.24, 2.2), (0, -Y90, 0), 0.05),
                                ("LabelCap", "CAPACITOR", (1.39, 1.24, 3.78), (0, -Y90, 0), 0.05), ("LabelReactor", "FR-5 REACTOR\\nNO ENTRY UNDER POWER", (0, 0.0, 4.652), (0, math.pi, 0), 0.05),
                                ("LabelEng", "ENGINEERING", (0, 1.44, 0.96), (0, math.pi, 0), 0.05), ("LabelBridge", "BRIDGE", (1.19, 1.45, -4.19), (0, 0, 0), 0.05),
                                ("LabelGunner", "GUNNER", (0, 0.45, -5.135), (0, 0, 0), 0.07), ("LabelSuit", "SUITS", (-1.476, 0.8, -3.75), (0, Y90, 0), 0.05)):
    s.text(name, text, pos, rot, h)

# ------------------------------------------------------------------ scripted nodes (seats in index order: pilot, co-pilot, gunner)
s.script("PilotSeat", "seat", (-0.92, -0.1, -7.85), {"EyeOffset": "Vector3(0, 0.8, 0.1)", "ExitOffset": "Vector3(0, -0.5, 0.82)", "Role": 0})
s.script("CoPilotSeat", "seat", (0.92, -0.1, -7.85), {"EyeOffset": "Vector3(0, 0.8, 0.1)", "ExitOffset": "Vector3(0, -0.5, 0.82)", "Role": 1, "Prompt": '"Sit in co-pilot seat"'})
s.script("TurretSeat", "turret_seat", (0, 1.25, -5.9), {"EyeOffset": "Vector3(0, 0.85, 0.05)", "ExitOffset": "Vector3(0, -0.6, 0.56)", "Role": 2, "Prompt": '"Man the turret"',
                                                         "GripL": "Vector3(-0.28, 0.2, -0.43)", "GripR": "Vector3(0.28, 0.2, -0.43)"})
for name, pos, rot, page in (("MfdPilotSystems", (-1.25, 0.34, -8.7), (-0.2, 0.25, 0), 0), ("MfdPilotRadar", (-0.59, 0.34, -8.7), (-0.2, -0.25, 0), 1),
                             ("MfdCoPilotRadar", (0.59, 0.34, -8.7), (-0.2, 0.25, 0), 1), ("MfdCoPilotNav", (1.25, 0.34, -8.7), (-0.2, -0.25, 0), 3),
                             ("MfdPilotDamage", (-0.92, 0.02, -8.62), (-0.45, 0, 0), 2), ("MfdCoPilotPower", (0.92, 0.02, -8.62), (-0.45, 0, 0), 4)):
    s.script(name, "mfd", pos, {"Page": page, "SizeM": "Vector2(0.44, 0.34)"}, rot)
s.script("MfdTurretRadar", "mfd", (0, 1.16, -6.42), {"Page": 1, "SizeM": "Vector2(0.4, 0.3)"}, (-0.5, 0, 0))
for name, z, page in (("MfdEngPower", 1.9, 4), ("MfdEngDamage", 2.4, 2), ("MfdEngSystems", 2.9, 0)):
    s.script(name, "mfd", (-1.75, 0.8, z), {"Page": page, "SizeM": "Vector2(0.44, 0.34)"}, (0, Y90, 0))
s.script("MfdCaution", "mfd", (0.03, 0.42, -8.8), {"Page": 5, "SizeM": "Vector2(0.3, 0.12)", "Resolution": "Vector2i(640, 256)"}, (-0.35, 0, 0))
s.script("MasterCaution", "caution", (-0.17, 0.42, -8.8), rot=(-0.35, 0, 0))
s.script("CanopyHud", "hud", (-0.92, 0.79, -8.3), rot=(0.12, 0, 0))
s.script("FleetConsole", "fleet", (-1.2, 0.62, -4.32), {"SizeM": "Vector2(0.5, 0.32)"}, (0, math.pi, 0), paths=())
PANELS = [("AvionicsPanel", (1.93, 0.4, -5.5), (0, -Y90, 0), "Avionics and gun access", ["sensors", "hardpoint_port", "hardpoint_starboard", "weapon_port", "weapon_starboard"]),
          ("StoresPanel", (-1.0, 0.7, 0.98), (0, math.pi, 0), "Stores access", ["cargo", "missile_bay_port", "missile_bay_starboard"]),
          ("ShieldPanel", (1.39, 0.55, 2.2), (0, -Y90, 0), "Shield and turret access", ["shield", "turret", "weapon_turret"]),
          ("CapacitorPanel", (1.39, 0.55, 3.78), (0, -Y90, 0), "Capacitor and decoy access", ["capacitor", "decoy_port", "decoy_starboard"]),
          ("LifeSupportPanel", (-1.37, 0.55, 4.05), (0, Y90, 0), "Life support and radiator access", ["life_support", "radiator_port", "radiator_starboard"]),
          ("EngineeringPanel", (0, 0.5, 4.62), (0, math.pi, 0), "Reactor and drive access", ["reactor", "main_engine_port", "main_engine_starboard", "rcs", "long_range_drive"])]
for name, pos, rot, title, slots in PANELS:
    s.script(name, "repair", pos, {"Title": f'"{title}"', "Slots": strings(slots)}, rot)
assert sorted(x for p in PANELS for x in p[4]) == sorted(c["slot"] for c in s.data["components"]), "a component no panel reaches"
s.script("CabinBreaches", "breaches", (0, 0, 0))
s.script("ExtinguisherStation", "extinguisher", (-0.65, 0.32, 0.9), {"Mesh": 'NodePath("../Hull/Interior/Extinguisher")'}, paths=("Ship", "Mesh"))
s.script("CabinFires", "fires", (0, 0, 0), {"Extinguisher": 'NodePath("../ExtinguisherStation")'}, paths=("Ship", "Extinguisher"))
s.lamp("PilotLight", (0, 1.35, -7.2), 4.0, 0.9)
s.lamp("DashLight", (0, 0.75, -8.3), 2.0, 0.3)
s.lamp("BridgeLight", (1.2, 1.2, -5.3), 3.6, 0.8)
s.lamp("CrewLightFwd", (0, 1.2, -3.0), 4.5, 1.2)
s.lamp("CrewLightAft", (0, 1.2, -0.4), 4.2, 1.1)
s.lamp("EngineeringLight", (0, 1.2, 2.9), 4.6, 1.2)
s.lamp("AirlockLight", (-2.8, 1.2, hz), 2.8, 1.0)
s.lamp("DomeLight", (0, 2.55, -5.0), 1.6, 0.35)
s.probe("CrewProbe", (-W2, DECK, -4.2), (W2, CEIL, 1.0))
s.probe("EngineeringProbe", (-W2, DECK, 1.1), (W2, CEIL, 4.7))
s.script("Airlock", "airlock", (-3.49, 0.6, HATCH[1] + 0.13), {"OuterOffset": f"Vector3(-4.95, 0.2, {hz})", "InnerStandPoint": f"Vector3(-2.8, {DECK}, {hz})", "AirlockId": '"port_airlock"',
         "Prompt": '"Open the outer hatch"', "OpeningCenter": f"Vector3(-3.79, 0.42, {hz})", "OpeningNormal": "Vector3(-1, 0, 0)", "OpeningSize": "Vector2(1.0, 2.04)"})
s.script("AirlockPanel", "airlock_panel", (-2.8, 0.75, -2.98), {"AirlockId": '"port_airlock"'})
s.script("AirlockPanelCrew", "airlock_panel", (-1.92, 0.7, -3.0), {"AirlockId": '"port_airlock"'}, (0, Y90, 0))
s.script("AirlockInnerDoor", "door", (-W2 - 0.05, 0.4, hz), {"Size": "Vector3(1.04, 2.02, 0.05)", "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": '"airlock_inner"'}, (0, Y90, 0), ("Grid", "Ship"))
s.script("BridgeDoor", "door", (sum(BD) / 2, 0.37, -4.25), {"Size": "Vector3(0.98, 1.96, 0.05)", "SlideAxis": "Vector3(-1, 0, 0)", "PressureDoorId": '"bridge_door"'}, None, ("Grid", "Ship"))
s.script("EngineeringDoor", "door", (0, 0.37, 1.05), {"Size": "Vector3(0.98, 1.96, 0.05)", "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": '"engineering_door"'}, None, ("Grid", "Ship"))
# The ladder's box starts 15 cm aft of the platform's edge, so a body stepping off slides onto it instead of standing on the lip.
s.script("GunnerLadder", "ladder", (0, 0.95, -4.67), {"Size": "Vector3(0.8, 3.1, 0.56)"}, paths=())
s.script("CargoAccess", "cargo", (0, DECK + 0.05, 0.2), {"Prompt": '"Patrol stores"'})
plate = s.sub("BoxMesh", {"material": s.mat("wall_dark"), "size": "Vector3(0.9, 0.02, 0.9)"})
handle = s.sub("BoxMesh", {"material": s.mat("mark_red"), "size": "Vector3(0.22, 0.02, 0.03)"})
s.tail.append(f'[node name="Plate" type="MeshInstance3D" parent="CargoAccess"]\ncast_shadow = 0\nposition = Vector3(0, -0.045, 0)\nmesh = SubResource("{plate}")\n')
s.tail.append(f'[node name="Handle" type="MeshInstance3D" parent="CargoAccess"]\ncast_shadow = 0\nposition = Vector3(0, -0.03, 0.36)\nmesh = SubResource("{handle}")\n')
s.script("SuitLocker", "locker", (-1.45, 0.5, -3.75), paths=())
s.script("TurretHead", "turret_view", PIVOT)

for name, lo, hi in (("Body", (-2.05, -1.25, -10.6), (2.05, 2.0, 12.5)), ("Spine", (-0.7, 2.0, -4.0), (0.7, 2.65, 9.0)), ("Nose", (-1.1, -1.2, -14.2), (1.1, 0.2, -10.6)), ("Dome", (-0.9, 2.0, -6.7), (0.9, 2.8, -4.2)),
                     ("CheekPort", (-3.75, -1.25, -5.6), (-2.05, 1.95, 13.1)), ("CheekStbd", (2.05, -1.25, -5.6), (3.75, 1.95, 13.1)),
                     ("GunPort", (-2.95, -0.5, -9.3), (-2.05, 0.4, -5.6)), ("GunStbd", (2.05, -0.5, -9.3), (2.95, 0.4, -5.6)),
                     ("WingPort", (-8.2, -0.85, 4.8), (-3.75, 0.1, 10.7)), ("WingStbd", (3.75, -0.85, 4.8), (8.2, 0.1, 10.7)),
                     ("FinPort", (-4.4, 1.95, 8.6), (-3.0, 4.3, 12.4)), ("FinStbd", (3.0, 1.95, 8.6), (4.4, 4.3, 12.4)), ("Turret", (-0.95, 2.65, 2.0), (0.95, 3.7, 4.2)),
                     ("Skids", (-2.4, -1.65, 3.5), (2.4, -1.25, 6.9)), ("NoseSkid", (-0.25, -1.65, -9.9), (0.25, -1.25, -8.1))):
    s.collider(name, lo, hi)
s.check(open_zones=(("bridge", 0.3), ("gunner", 1.85)))
s.write(spawn=(0, DECK, -2.6), moving={"Turret": ("TurretHead", PIVOT)})
