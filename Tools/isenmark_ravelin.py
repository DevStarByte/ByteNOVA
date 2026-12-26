#!/usr/bin/env python3
"""Generates Scenes/Ships/Ravelin.tscn: the Isenmark IM-7 Ravelin, a single-seat interceptor.

Run from the repo root: python3 Tools/isenmark_ravelin.py. Data in Data/Ships/im7_ravelin.json. Deck top at y = -0.8.
Cockpit (z -5.65..-3.45), ready bay (..0.6), airlock in the port cheek; guns run through both cheeks, drives fill their aft ends.
"""
import math

from isenmark_kit import Ship, add, block, centre, cross, diff, mix, section, strings, unit

DECK, CEIL = -0.8, 1.2
s = Ship("Ravelin", "im7_ravelin")
s.standard("glass", (0.45, 0.6, 0.62), 0.9, 0.04, alpha=0.1)
s.standard("strip", (0.9, 0.85, 0.7), emit=(1, 0.9, 0.75), energy=1.5, sid="strip_mat")
s.standard("glow", (0.05, 0.05, 0.05), 0.6, 0.4, emit=(0.5, 0.75, 1), energy=5)
s.standard("form", (0.3, 0.32, 0.22), emit=(0.75, 0.85, 0.45), energy=0.9)     # low-visibility formation strips
s.standard("lamp_red", (0.5, 0.05, 0.03), emit=(1, 0.12, 0.08), energy=3)
s.standard("lamp_green", (0.05, 0.5, 0.15), emit=(0.15, 1, 0.35), energy=3)
s.standard("lamp_white", (0.9, 0.9, 0.9), emit=(1, 0.95, 0.85), energy=2.5)
s.standard("keys", (0.05, 0.05, 0.05), emit=(0.9, 0.65, 0.3), energy=0.6)
s.standard("mark", (0.55, 0.56, 0.51), 0.0, 0.75)
s.standard("mark_red", (0.42, 0.07, 0.035), 0.0, 0.7)
s.standard("lens", (0.02, 0.035, 0.04), 0.9, 0.08)

# ------------------------------------------------------------------ hull: nose, cockpit tub, body
NOSE = [section(-7.0, 1.5, -0.2, 0.7, 0.12, 0.95, -1.12), section(-8.6, 0.98, -0.36, 0.42, -0.1, 0.58, -0.98), section(-10.0, 0.4, -0.52, 0.16, -0.4, 0.22, -0.7, 0.04)]
TUB = [section(-3.55, 2.0, 0.0, 1.4, 0.12, 1.3, -1.2), section(-5.3, 1.85, -0.08, 1.4, 0.12, 1.25, -1.2), NOSE[0]]
BODY = [section(7.0, 1.5, 0.15, 0.75, 1.05, 0.9, -0.7), section(3.6, 2.2, 0.05, 1.05, 1.72, 1.35, -1.1), section(0.9, 2.2, 0.05, 1.2, 1.72, 1.35, -1.2),
        section(-1.0, 2.1, 0.0, 1.25, 1.6, 1.35, -1.2), section(-2.8, 2.0, 0.0, 1.25, 1.52, 1.35, -1.2), section(-3.55, 2.0, 0.0, 1.25, 1.5, 1.3, -1.2)]
s.hull(NOSE, caps=(False, True))
s.hull(TUB, skip=(2,), caps=(False, False))
s.hull(BODY[:4], caps=(True, False))
s.hull(BODY[3:5], skip=(3, 4, 5), caps=(False, False))          # port: the airlock takes this stretch
s.hull(BODY[4:], caps=(False, False))
s.collar(BODY[-1], (-1.28, -0.88), (1.28, 1.28))

# ------------------------------------------------------------------ cheeks: gun forward, airlock (port) or shield bay (starboard), drive aft
HATCH = (-2.37, -1.47)
for sx in (-1, 1):
    def cheek(z, cx, cy, hw, hh, ch):
        return block(z, sx * cx, cy, hw, hh, ch)
    full = (2.0, 0.2, 0.72, 1.3, 0.35)
    aft = [cheek(6.6, 1.95, 0.1, 0.74, 0.76, 0.28), cheek(3.2, 2.08, 0.15, 0.82, 1.05, 0.35), cheek(0.4, *full), cheek(HATCH[1], *full)]
    mid = [aft[-1], cheek(HATCH[0], *full)]
    fwd = [mid[-1], cheek(-2.9, *full), cheek(-4.5, 1.95, 0.02, 0.52, 0.8, 0.3), cheek(-5.5, 1.85, -0.1, 0.3, 0.36, 0.16)]
    inner = 4 if sx > 0 else 0
    s.hull(aft, skip=(inner,), caps=(True, False))
    s.hull(mid, skip=(inner,) if sx > 0 else (0, 4), caps=(False, False))
    s.hull(fwd, skip=(inner,), caps=(False, True))
    # Gun: shrouded rotary barrels out of the blunt cheek
    gx, gy = sx * 1.85, -0.1
    s.cyl("steel", (gx, gy, -5.49), (gx, gy, -5.62), 0.25, 0.22, 8)
    s.cyl("gun", (gx, gy, -5.6), (gx, gy, -6.15), 0.16, 0.15, 12)
    for k in range(5):
        a = 2 * math.pi * k / 5
        p = (gx + 0.075 * math.cos(a), gy + 0.075 * math.sin(a))
        s.cyl("gun", (*p, -6.1), (*p, -7.28), 0.03, n=8)
        s.cyl("under", (*p, -7.281), (*p, -7.285), 0.016, n=8)
    for z in (-6.45, -6.85, -7.2):
        s.cyl("steel", (gx, gy, z), (gx, gy, z - 0.05), 0.125, n=12)
    for k in range(6):          # gas vents beside the breech, cut into the outer sloped plate
        s.box("under", (sx * (2.475 + 0.0345 * k * 1.55), 0.02, -4.42 + 0.17 * k), (0.03, 0.5, 0.07), 0.006)
    # Drive: four armoured petals round a square throat
    o0, o1 = cheek(6.6, 1.95, 0.1, 0.72, 0.74, 0.27), cheek(7.55, 1.95, 0.1, 0.56, 0.58, 0.2)
    i0, i1 = cheek(6.7, 1.95, 0.1, 0.44, 0.46, 0.16), cheek(7.55, 1.95, 0.1, 0.49, 0.51, 0.17)
    for i in range(8):
        j = (i + 1) % 8
        s.armour((o1[i], o0[i], o0[j], o1[j]), (2, 0.5), ("steel",), 0.012, 0.018)
        s.faces("copper", [(i1[j], i0[j], i0[i], i1[i])])
        s.faces("steel", [(o1[j], i1[j], i1[i], o1[i])])
    s.faces("glow", [tuple(cheek(6.9, 1.95, 0.1, 0.34, 0.36, 0.13))])
    s.faces("copper", [tuple(i0)])
    for k in (-0.22, 0, 0.22):
        s.box("gun", (sx * 1.95, 0.1 + k, 7.05), (0.88, 0.035, 0.12), 0.01)
        s.box("gun", (sx * 1.95 + k, 0.1, 7.1), (0.035, 0.9, 0.12), 0.01)
    # Cooling grilles in the cheek roof
    for k in range(12):
        t = (0.9 + 0.17 * k - 0.4) / 2.8
        s.box("copper", (sx * (2.0 + 0.08 * t), 1.5 - 0.3 * t + 0.03, 0.9 + 0.17 * k), (0.62, 0.05, 0.05), 0.01)
    s.span("steel", (sx * 2.0 - 0.38, 1.38, 0.72), (sx * 2.0 + 0.38, 1.53, 0.8)) if sx > 0 else s.span("steel", (-2.38, 1.38, 0.72), (-1.62, 1.53, 0.8))

    # Wings: short, drooped, radiators inlaid top and bottom
    root, tip = ((sx * 2.55, -0.1, -0.9), (sx * 2.7, -0.1, 5.5)), ((sx * 6.05, -0.72, 3.6), (sx * 6.05, -0.72, 5.75))
    at, n = s.blade(root, tip, 0.4, 0.1)
    for side in (-1, 1):
        def on(k, c, h):
            return add(at(k, c, side), n, side * h)
        for k0, k1 in ((0.13, 0.42), (0.46, 0.80)):
            s.solid("under", [on(k0, 0.25, 0.002), on(k1, 0.25, 0.002), on(k1, 0.70, 0.002), on(k0, 0.70, 0.002)], [on(k0, 0.25, 0.016), on(k1, 0.25, 0.016), on(k1, 0.70, 0.016), on(k0, 0.70, 0.016)])
            for j in range(13):
                c = 0.27 + 0.41 * j / 12
                s.strut("copper", on(k0 + 0.01, c, 0.03), on(k1 - 0.01, c, 0.03), 0.045, 0.035, n, 0.008)
        s.strut("plate2", on(0.10, 0.74, 0.012), on(0.84, 0.74, 0.012), 0.05, 0.03, n)
        for k in (0.2, 0.45, 0.7):
            s.strut("steel", on(k, 0.72, 0.03), on(k, 0.97, 0.02), 0.07, 0.07, n)
    s.strut("form", on(0.87, 0.3, 0.004), on(0.87, 0.65, 0.004), 0.05, 0.012, n, 0.003)
    s.box("lamp_red" if sx < 0 else "lamp_green", (sx * 6.06, -0.72, 3.72), (0.05, 0.05, 0.22))
    s.strut("plate2", (sx * 2.72, -0.1, -0.5), (sx * 2.86, -0.1, 5.4), 0.22, 0.5, ch=0.1)

    # Tail blades: canted outward, swept
    root, tip = ((sx * 2.1, 0.95, 3.7), (sx * 1.98, 0.75, 6.5)), ((sx * 3.05, 3.0, 5.9), (sx * 3.05, 3.0, 7.25))
    at, n = s.blade(root, tip, 0.24, 0.07, tipmat="plate2")
    for side in (-1, 1):
        def on(k, c, h):
            return add(at(k, c, side), n, side * h)
        s.strut("steel", on(0.05, 0.725, 0.0), on(0.84, 0.725, 0.0), 0.035, 0.02, n)
        s.solid("red", [on(0.62, 0.24, 0.001), on(0.72, 0.24, 0.001), on(0.72, 0.7, 0.001), on(0.62, 0.7, 0.001)], [on(0.62, 0.24, 0.006), on(0.72, 0.24, 0.006), on(0.72, 0.7, 0.006), on(0.62, 0.7, 0.006)])
        s.strut("form", on(0.3, 0.3, 0.004), on(0.3, 0.6, 0.004), 0.06, 0.012, n, 0.003)
    s.strut("plate2", (sx * 2.08, 1.0, 3.5), (sx * 1.96, 0.86, 6.55), 0.34, 0.2, ch=0.05)
    s.box("lamp_white", (sx * 3.05, 2.98, 7.2), (0.05, 0.06, 0.1))

    # Nose strakes along the chine
    s.blade(((sx * 0.8, -0.38, -9.0), (sx * 1.45, -0.22, -6.9)), ((sx * 1.85, -0.44, -7.55), (sx * 1.95, -0.42, -6.95)), 0.12, 0.05, "plate2", "plate2", 0.8)
    # Landing skids
    for z0, z1, x in ((1.4, 3.4, 1.55),):
        s.box("gun", (sx * x, -1.6, (z0 + z1) / 2), (0.34, 0.09, z1 - z0), 0.03)
        for z in (z0 + 0.4, z1 - 0.4):
            s.strut("steel", (sx * (x - 0.35), -1.05, z), (sx * x, -1.57, z), 0.13, 0.16)
            s.cyl("steel", (sx * (x - 0.1), -1.0, z + 0.2), (sx * x, -1.55, z), 0.045, n=10)
s.box("gun", (0, -1.6, -6.6), (0.36, 0.09, 1.2), 0.03)
for z in (-6.9, -6.3):
    s.strut("steel", (0, -1.0, z), (0, -1.57, z), 0.15, 0.13, (0, 0, 1))

# ------------------------------------------------------------------ dorsal spine, tail, belly
SPINE = [block(6.9, 0, 1.15, 0.28, 0.14, 0.09), block(4.0, 0, 1.8, 0.42, 0.24, 0.14), block(0.4, 0, 1.78, 0.46, 0.22, 0.14), block(-2.6, 0, 1.55, 0.3, 0.12, 0.07)]
s.hull(SPINE, skip=(6,), cell=(1.3, 0.5), mats=("plate2",))
for k in range(9):
    s.box("under", (0, 2.03 + 0.0023 * k, 1.0 + 0.24 * k), (0.5, 0.05, 0.12), 0.01)
s.cyl("gun", (0, 0.2, 6.95), (0, 0.2, 7.2), 0.52, 0.46, 20)      # long-range drive emitter
s.cyl("glow", (0, 0.2, 7.2), (0, 0.2, 7.215), 0.2, n=20)
for k in range(10):
    a = 2 * math.pi * k / 10
    s.strut("copper", (0.33 * math.cos(a), 0.2 + 0.33 * math.sin(a), 7.0), (0.3 * math.cos(a), 0.2 + 0.3 * math.sin(a), 7.3), 0.07, 0.07)
s.box("plate2", (0, -0.5, 7.0), (1.0, 0.3, 0.2), 0.04)            # decoy tubes
for k in range(8):
    p = (-0.33 + 0.22 * (k % 4), -0.43 - 0.14 * (k // 4))
    s.cyl("under", (*p, 7.09), (*p, 7.115), 0.05, n=10)
for sx in (-1, 1):                                                # missile bay doors and their hinges
    s.box("plate2", (sx * 0.36, -1.235, 1.6), (0.68, 0.05, 2.9), 0.02)
    for z in (0.5, 1.6, 2.7):
        s.box("steel", (sx * 0.72, -1.24, z), (0.1, 0.06, 0.3), 0.015)
s.box("red", (0, -1.265, 0.2), (1.4, 0.01, 0.06), 0.002)
# Chin sensor: a faceted window block
s.solid("lens", [(-0.3, -0.98, -8.2), (0.3, -0.98, -8.2), (0.24, -0.9, -9.0), (-0.24, -0.9, -9.0)], [(-0.2, -1.22, -8.3), (0.2, -1.22, -8.3), (0.14, -1.16, -8.75), (-0.14, -1.16, -8.75)])
s.box("steel", (0, -0.98, -8.6), (0.66, 0.05, 0.95), 0.015)
s.cyl("steel", (0, -0.55, -10.0), (0, -0.56, -10.55), 0.035, 0.012, 8)     # air-data probe
for x, z, h in ((0.55, 0.2, 0.5), (-0.55, 4.6, 0.62)):            # blade antennas
    s.solid("gun", [(x - 0.02, 1.55, z), (x + 0.02, 1.55, z), (x + 0.02, 1.55, z + 0.4), (x - 0.02, 1.55, z + 0.4)],
            [(x - 0.008, 1.7 + h * 0.6, z + 0.3), (x + 0.008, 1.7 + h * 0.6, z + 0.3), (x + 0.008, 1.7 + h * 0.6, z + 0.45), (x - 0.008, 1.7 + h * 0.6, z + 0.45)])
# RCS quads: nose and tail corners
for sx in (-1, 1):
    for x, y, z in ((1.02, -0.05, -7.75), (0.9, -0.93, -7.6), (1.62, 0.93, 6.1), (1.62, -0.72, 6.1)):
        up = 1 if y > -0.5 else -1
        s.box("plate2", (sx * x, y, z), (0.3, 0.2, 0.5), 0.04)
        for d, o in (((sx, 0, 0), 0.14), ((0, up, 0), 0.09)):
            for dz in (-0.11, 0.11):
                a = add((sx * x, y, z + dz), d, o)
                s.cyl("steel", a, add(a, d, 0.045), 0.045, 0.06, 10)
                s.cyl("under", add(a, d, 0.046), add(a, d, 0.05), 0.045, n=10)
# Formation strips and crew steps
for sx in (-1, 1):
    s.box("form", (sx * 2.75, 0.85, 0.0 if sx > 0 else -0.55), (0.012, 0.05, 0.6), 0.003)
s.box("form", (0, 1.555, -3.1), (0.5, 0.012, 0.05), 0.003)
for z in (-0.6, 0.6, 1.8, 3.0):                                   # EVA handholds
    for sx in (-1, 1):
        s.strut("red", (sx * 0.82, 1.83, z - 0.16), (sx * 0.82, 1.83, z + 0.16), 0.03, 0.03)
        for e in (-0.15, 0.15):
            s.strut("red", (sx * 0.82, 1.6, z + e), (sx * 0.82, 1.83, z + e), 0.03, 0.03)

# ------------------------------------------------------------------ canopy: flat panes in heavy frames
F, H, R = -7.0, -5.3, -3.52
top, base = 1.45, 0.13
A, B, C, D = (0.7, base, F), (1.4, base, H), (0.8, top, H), (0.8, top, R)
E1 = (1.4, base, R)
inside = (0, 0.3, -5.0)


def port(p):
    return (-p[0], p[1], p[2])


s.pane("glass_front", [port(A), A, C, port(C)], inside)
s.pane("glass_roof", [port(C), C, D, port(D)], inside)
for m, sd in ((lambda p: p, "r"), (port, "l")):
    s.pane(f"glass_quarter_{sd}", [m(A), m(B), m(C)], inside)
    s.pane(f"glass_side_{sd}", [m(B), m(E1), m(D), m(C)], inside)
    for a, b, w in ((A, C, 0.07), (A, B, 0.08), (B, C, 0.1), (C, D, 0.08), (B, E1, 0.1), (E1, D, 0.14)):
        out = unit(diff(centre((m(a), m(b))), inside))
        s.strut("plate2" if w >= 0.1 else "gun", m(a), m(b), w, 0.07, out, 0.015)
    k = 0.52
    s.strut("gun", mix(m(B), m(E1), k), mix(m(C), m(D), k), 0.05, 0.05, (1, 0, 0))
s.strut("gun", port(A), A, 0.08, 0.08)
s.strut("plate2", port(C), C, 0.12, 0.08)
s.strut("plate2", port(D), D, 0.2, 0.12)
s.strut("gun", mix(port(C), port(D), 0.52), mix(C, D, 0.52), 0.05, 0.05)

# ------------------------------------------------------------------ port hatch surround: frame, rails for the sliding panel, step, lights
hz = sum(HATCH) / 2
for z in (HATCH[0] - 0.1, HATCH[1] + 0.1):
    s.span("red", (-2.8, -0.85, z - 0.05), (-2.7, 1.25, z + 0.05), 0.02)
for y in (-0.86, 1.22):
    s.span("steel", (-2.86, y - 0.03, HATCH[0] - 0.12), (-2.7, y + 0.03, 0.05), 0.012)      # the panel runs aft on these
s.span("gun", (-3.0, -1.0, HATCH[0]), (-2.68, -0.93, HATCH[1]), 0.02)
for z in (HATCH[0] - 0.3,):
    s.strut("red", (-2.86, -0.3, z), (-2.86, 0.9, z), 0.035, 0.035)
    for y in (-0.28, 0.88):
        s.strut("red", (-2.7, y, z), (-2.86, y, z), 0.035, 0.035)
s.box("lamp_white", (-2.6, 1.33, hz), (0.12, 0.06, 0.4))

# ------------------------------------------------------------------ walkable structure
W = s.wall
W("FloorCockpit", (-1.2, DECK - 0.08, -5.7), (1.2, DECK, -3.45), "deck")
W("FloorBay", (-1.2, DECK - 0.08, -3.45), (1.2, DECK, 0.7), "deck")
W("FloorAirlock", (-2.68, DECK - 0.08, -2.75), (-1.2, DECK, -1.1), "deck")
W("CeilingBay", (-1.3, CEIL, -3.4), (1.3, CEIL + 0.06, 0.7))
W("CeilingAirlock", (-2.6, CEIL, -2.75), (-1.3, CEIL + 0.05, -1.1))
W("HatchSill", (-2.76, DECK - 0.08, HATCH[0] - 0.05), (-2.68, DECK, HATCH[1] + 0.05), "wall_dark")
W("HatchLintel", (-2.76, 1.16, HATCH[0] - 0.05), (-2.6, CEIL + 0.05, HATCH[1] + 0.05), "wall_dark")
for sx in (-1, 1):
    a, b = sorted((sx * 1.2, sx * 1.3))
    W("CockpitWall", (a, DECK, -5.7), (b, 0.02, -3.5))
    W("CockpitSill", (a, 0.02, -5.3), (b + 0.08 * (sx > 0), 0.1, -3.5), "wall_dark") if sx > 0 else W("CockpitSill", (a - 0.08, 0.02, -5.3), (b, 0.1, -3.5), "wall_dark")
    W("DashSide", tuple(sorted((sx * 0.4, sx * 1.2)))[:1] + (DECK, -6.05), tuple(sorted((sx * 0.4, sx * 1.2)))[1:] + (0.0, -5.62), "wall_dark")
    W("SideConsole", (min(sx * 0.72, sx * 1.2), DECK, -5.62), (max(sx * 0.72, sx * 1.2), -0.02, -4.25), "wall_dark")
W("DashCentre", (-0.4, -0.35, -6.05), (0.4, 0.0, -5.62), "wall_dark")
W("Footwell", (-0.4, DECK, -6.05), (0.4, -0.35, -5.95), "wall_dark")
W("Pedestal", (-0.09, DECK, -5.62), (0.09, -0.42, -5.33), "wall_dark")
W("BulkheadL", (-1.3, DECK, -3.5), (-0.45, 1.28, -3.4))
W("BulkheadR", (0.45, DECK, -3.5), (1.3, 1.28, -3.4))
W("BulkheadHeader", (-0.45, 1.1, -3.5), (0.45, 1.28, -3.4))
W("BulkheadBow", (-0.8, 1.28, -3.5), (0.8, 1.42, -3.4))
W("BayWallStbd", (1.2, DECK, -3.4), (1.3, CEIL, 0.7))
W("BayWallPortFwd", (-1.3, DECK, -3.4), (-1.2, CEIL, HATCH[0]))
W("BayWallPortAft", (-1.3, DECK, HATCH[1]), (-1.2, CEIL, 0.7))
W("BayWallPortHeader", (-1.3, 1.1, HATCH[0]), (-1.2, CEIL, HATCH[1]))
W("BayAft", (-1.3, DECK, 0.6), (1.3, CEIL, 0.7))
W("AirlockFwd", (-2.68, DECK, -2.75), (-1.3, CEIL, -2.65))
W("AirlockAft", (-2.68, DECK, -1.2), (-1.3, CEIL, -1.1))
W("AirlockOuterFwd", (-2.68, DECK, -2.65), (-2.6, CEIL, HATCH[0]))
W("AirlockOuterAft", (-2.68, DECK, HATCH[1]), (-2.6, CEIL, -1.2))
W("SeatBase", (-0.27, -0.5, -4.85), (0.27, -0.36, -4.36), "wall_dark")
W("SeatBack", (-0.27, -0.36, -4.42), (0.27, 0.6, -4.28), "wall_dark")
W("RackStbd", (0.85, DECK, -2.5), (1.2, 1.1, -1.25), "wall_dark")
W("SuitLockerBody", (0.8, DECK, -3.38), (1.2, 1.1, -2.6))
W("CotBase", (0.55, DECK, -1.15), (1.2, -0.42, 0.58))
W("Galley", (-1.2, DECK, -1.0), (-0.88, 0.05, 0.58))
W("GalleyUpper", (-1.2, 0.72, -1.0), (-0.92, 1.12, 0.58))
W("Extinguisher", (-1.18, -0.02, 0.3), (-1.04, 0.42, 0.44), "wall")
s.walls[-1] = s.walls[-1].replace(s.sub_ids[("BoxMesh", tuple(sorted({"material": s.mat("wall"), "size": "Vector3(0.14, 0.44, 0.14)"}.items())))],
                                  s.sub("BoxMesh", {"material": s.mat("mark_red"), "size": "Vector3(0.14, 0.44, 0.14)"}))

# ------------------------------------------------------------------ cockpit fittings
s.group = "Interior"
s.faces("in_dark", [((-0.68, 0.1, -6.95), (-1.25, 0.1, -5.6), (1.25, 0.1, -5.6), (0.68, 0.1, -6.95))])      # glare deck
s.box("rubber", (0, 0.1, -5.6), (2.4, 0.05, 0.07), 0.022)
for sx in (-1, 1):
    s.span("in_dark", (min(sx * 1.16, sx * 1.42), 0.02, -5.65), (max(sx * 1.16, sx * 1.42), 0.11, -3.5), 0.02)      # canopy sill
    s.strut("in_dark", (sx * 1.33, 0.12, H + 0.08), (sx * 0.74, 1.38, H + 0.08), 0.05, 0.05)
    # side console: sloped panel, key rows, grip post
    s.box("in_panel", (sx * 0.96, 0.0, -4.95), (0.44, 0.03, 1.25), 0.01)
    for r in range(3):
        for c in range(5):
            s.box("keys" if (r + c) % 4 == 0 else "gun", (sx * (0.86 + 0.09 * r), 0.022, -4.42 + -0.045 * c - (0.5 if sx < 0 else 0.55)), (0.05, 0.016, 0.028), 0.004)
    for k in range(3):
        s.cyl("steel", (sx * (0.86 + 0.1 * k), 0.015, -5.42), (sx * (0.86 + 0.1 * k), 0.05, -5.42), 0.022, 0.018, 10)
    s.cyl("rubber", (sx * 0.85, 0.0, -4.62), (sx * 0.85, 0.09, -4.62), 0.055, 0.03, 12)
    s.strut("rubber", (sx * 0.85, 0.07, -4.62), (sx * 0.85, 0.2, -4.64), 0.045, 0.055, (0, 0, 1), 0.015)
    s.box("red", (sx * 0.85, 0.205, -4.655), (0.02, 0.012, 0.02), 0.003)
    # seat: bolsters, harness, rails
    s.box("seat", (sx * 0.23, -0.31, -4.62), (0.11, 0.12, 0.48), 0.035)
    s.box("seat", (sx * 0.23, 0.05, -4.44), (0.11, 0.7, 0.12), 0.035)
    s.strut("fabric", (sx * 0.1, 0.5, -4.44), (sx * 0.12, -0.2, -4.47), 0.05, 0.012, (0, 0, 1), 0.003)
    s.box("steel", (sx * 0.1, 0.02, -4.475), (0.06, 0.05, 0.012), 0.004)
    s.box("steel", (sx * 0.2, DECK + 0.03, -4.5), (0.06, 0.05, 1.1), 0.012)
    s.cyl("steel", (sx * 0.2, DECK, -4.75), (sx * 0.2, -0.48, -4.45), 0.028, n=10)
    # conduits along the cockpit wall and the bulkhead's frame
    for y in (-0.18, -0.26):
        s.cyl("gun", (sx * 1.175, y, -4.2), (sx * 1.175, y, -3.52), 0.022, n=8)
    s.strut("in_light", (sx * 0.5, DECK, -3.52), (sx * 0.5, 1.12, -3.52), 0.08, 0.05, (1, 0, 0))
s.box("seat", (0, -0.31, -4.62), (0.36, 0.1, 0.48), 0.035)
for k in range(4):
    s.box("seat", (0, -0.17 + 0.17 * k, -4.44), (0.36, 0.155, 0.1), 0.03)
s.box("seat", (0, 0.62, -4.37), (0.27, 0.2, 0.14), 0.04)
s.box("in_dark", (0, 0.62, -4.28), (0.34, 0.26, 0.05), 0.02)
s.box("in_light", (0, 1.14, -3.52), (1.08, 0.08, 0.05), 0.012)
# instrument hoods behind the displays
for x, rot in ((-0.62, 0.52), (0.62, -0.52)):
    ax = ((math.cos(rot), 0, -math.sin(rot)), (0, 1, 0), (math.sin(rot), 0, math.cos(rot)))
    s.box("in_dark", (x - ax[2][0] * 0.07, 0.17, -5.55 - ax[2][2] * 0.07), (0.6, 0.48, 0.07), 0.02, ax)
s.box("in_panel", (0, -0.17, -5.5), (1.4, 0.36, 0.08), 0.02)
for k in range(9):
    s.box("keys" if k % 3 == 1 else "gun", (-0.36 + 0.09 * k, 0.045, -5.47), (0.05, 0.028, 0.03), 0.005)

# ------------------------------------------------------------------ ready bay and airlock fittings
for z in (-3.32, -0.98, 0.52):                                    # ribs with a light strip between them
    s.box("in_light", (0, CEIL - 0.03, z), (2.4, 0.06, 0.08), 0.015)
    for sx in (-1, 1):
        s.box("in_light", (sx * 1.17, 0.2, z), (0.06, 2.0, 0.08), 0.015)
for sx in (-1, 1):
    s.box("in_dark", (sx * 0.5, CEIL - 0.02, -1.5), (0.13, 0.04, 3.4), 0.01)
    s.box("strip", (sx * 0.5, CEIL - 0.043, -1.5), (0.07, 0.012, 3.3), 0.003)
    s.box("in_dark", (sx * 1.18, 0.1, -3.0), (0.03, 0.1, 0.5), 0.01)
s.cyl("copper", (0, CEIL - 0.07, -3.3), (0, CEIL - 0.07, 0.5), 0.03, n=8)
s.cyl("steel", (0.1, CEIL - 0.06, -3.3), (0.1, CEIL - 0.06, 0.5), 0.022, n=8)
s.cyl("steel", (-0.1, CEIL - 0.06, -3.3), (-0.1, CEIL - 0.06, 0.5), 0.022, n=8)
# weapon rack: shield emitter and capacitor drawers
for k, y in enumerate((-0.6, -0.24, 0.72)):
    s.box("in_panel", (0.84, y, -1.88), (0.03, 0.32, 1.2), 0.01)
    for z in (-2.3, -1.46):
        s.box("steel", (0.815, y, z), (0.03, 0.18, 0.025), 0.008)
    s.box("keys", (0.822, y + 0.1, -1.9), (0.008, 0.02, 0.12), 0.002)
for z in (-2.32, -1.44):
    s.cyl("copper", (0.95, 1.1, z), (0.95, CEIL, z), 0.05, n=10)
# rack ends: cooling fins, breaker column, cable trunks; the gap above it takes the capacitor bus
s.box("in_panel", (1.02, 0.15, -1.235), (0.3, 1.75, 0.02), 0.008)
for k in range(8):
    s.box("steel", (1.02, -0.5 + 0.06 * k, -1.215), (0.24, 0.02, 0.03), 0.005)
for k in range(5):
    s.box("keys" if k == 1 else "gun", (0.96, 0.25 + 0.1 * k, -1.22), (0.05, 0.05, 0.02), 0.006)
    s.box("in_light", (1.06, 0.25 + 0.1 * k, -1.222), (0.09, 0.03, 0.006), 0.001)
for y in (0.98, 1.05):
    s.cyl("copper", (1.1, y, -1.25), (1.1, y, 0.55), 0.022, n=8)
for z in (-0.8, -0.1):
    s.box("steel", (1.15, 1.015, z), (0.11, 0.14, 0.04), 0.01)
s.box("in_panel", (0.79, 0.15, -2.99), (0.02, 1.8, 0.7), 0.008)   # suit locker door
s.box("steel", (0.77, 0.15, -2.72), (0.03, 0.22, 0.03), 0.01)
for k in range(5):
    s.box("under", (0.778, 0.86 - 0.04 * k, -2.99), (0.01, 0.015, 0.4), 0.003)
# fold-down cot
s.box("fabric", (0.88, -0.37, -0.28), (0.58, 0.1, 1.66), 0.03)
s.box("seat", (0.88, -0.3, -0.98), (0.44, 0.08, 0.26), 0.03)
for z in (-0.6, 0.1):
    s.box("gun", (0.88, -0.315, z), (0.6, 0.012, 0.05), 0.003)
for z in (-0.72, 0.16):
    s.box("in_panel", (0.54, -0.61, z), (0.02, 0.28, 0.8), 0.008)
    s.box("steel", (0.525, -0.55, z), (0.02, 0.025, 0.2), 0.006)
s.box("strip", (1.185, 0.35, -0.95), (0.015, 0.05, 0.25), 0.004)
s.box("in_dark", (1.17, 0.62, -0.2), (0.05, 0.3, 1.2), 0.015)     # stowage net rail
for k in range(9):
    s.strut("fabric", (1.13, 0.5, -0.72 + 0.13 * k), (1.13, 0.76, -0.72 + 0.13 * k), 0.012, 0.012)
# galley
s.box("in_dark", (-1.03, 0.065, -0.21), (0.36, 0.03, 1.58), 0.01)
s.box("steel", (-1.05, 0.2, -0.75), (0.22, 0.26, 0.24), 0.02)
s.box("keys", (-0.935, 0.26, -0.75), (0.01, 0.05, 0.12), 0.002)
s.cyl("steel", (-1.02, 0.08, -0.45), (-1.02, 0.17, -0.45), 0.04, 0.045, 12)
for z in (-0.6, 0.18):
    s.box("in_panel", (-0.87, -0.38, z), (0.02, 0.74, 0.74), 0.008)
    s.box("steel", (-0.85, -0.12, z), (0.02, 0.025, 0.2), 0.006)
    s.box("in_panel", (-0.91, 0.92, z), (0.02, 0.36, 0.74), 0.008)
    s.box("steel", (-0.895, 0.79, z), (0.02, 0.02, 0.2), 0.006)
s.box("steel", (-1.11, 0.2, 0.37), (0.17, 0.05, 0.19), 0.01)
# reactor bulkhead
s.box("in_dark", (0, 0.2, 0.58), (1.0, 1.7, 0.05), 0.02)
for x in (-0.42, 0.42):
    for y in (-0.5, 0.0, 0.5, 0.9):
        s.cyl("steel", (x, y, 0.56), (x, y, 0.535), 0.025, n=6)
s.box("red", (0, -0.35, 0.553), (0.8, 0.04, 0.006), 0.001)
for x in (-0.72, -0.62):
    s.cyl("copper", (x, 0.1, 0.55), (x, CEIL, 0.55), 0.03, n=10)
for k in range(3):                                                # lower wall: kick plates and conduits
    s.box("in_dark", (-1.185, -0.68, -3.22 + 0.27 * k), (0.02, 0.2, 0.25), 0.006)
s.cyl("gun", (-1.17, 0.95, -3.36), (-1.17, 0.95, HATCH[0] - 0.08), 0.02, n=8)
# airlock: grab rails, vents, bench, lamp
s.box("in_dark", (-1.95, CEIL - 0.02, hz), (0.5, 0.04, 0.3), 0.01)
s.box("strip", (-1.95, CEIL - 0.045, hz), (0.4, 0.012, 0.2), 0.003)
for z, d in ((-2.61, 1), (-1.24, -1)):
    s.strut("red", (-2.35, 0.1, z + d * 0.05), (-1.55, 0.1, z + d * 0.05), 0.03, 0.03)
    for x in (-2.33, -1.57):
        s.box("steel", (x, 0.1, z), (0.05, 0.05, 0.09), 0.01)
    for k in range(6):
        s.box("under", (-1.95, -0.62 + 0.04 * k, z - d * 0.03), (0.6, 0.018, 0.02), 0.004)
for z in (HATCH[0] - 0.04, HATCH[1] + 0.04):
    s.box("red", (-2.58, 0.2, z), (0.04, 1.98, 0.05), 0.01)
    s.box("in_light", (-1.18, 0.15, z), (0.05, 1.9, 0.07), 0.012)
s.box("in_light", (-1.18, 1.13, hz), (0.05, 0.07, 1.05), 0.012)
s.group = "Exterior"

# ------------------------------------------------------------------ markings
s.logo("mark", (2.747, 0.35, -2.0), (0, 0, -1), (0, 1, 0), 0.95)
s.logo("mark", (-2.747, 0.3, -0.75), (0, 0, 1), (0, 1, 0), 0.62)
Y90 = math.pi / 2
s.text("NameStbd", "IM-7 RAVELIN", (2.75, 0.45, -0.55), (0, Y90, 0), 0.24)
s.text("MakerStbd", "ISENMARK ARSENAL", (2.75, 0.2, -0.55), (0, Y90, 0), 0.12)
s.text("NamePort", "IM-7", (-2.75, 0.55, 0.1), (0, -Y90, 0), 0.24)
s.text("MakerPort", "ISENMARK", (-2.75, 0.32, 0.1), (0, -Y90, 0), 0.1)
s.text("Rescue", "RESCUE\\nOPENS AT VACUUM ONLY", (-2.75, -0.45, -2.68), (0, -Y90, 0), 0.05, (0.8, 0.2, 0.12))
for name, text, pos, rot, h in (("LabelLock", "AIRLOCK", (-1.193, 0.72, -2.78), (0, Y90, 0), 0.05), ("LabelRack", "CAPACITOR / SHIELD", (0.822, 0.98, -1.88), (0, -Y90, 0), 0.045),
                                ("LabelReactor", "FR-2 REACTOR\\nNO ENTRY UNDER POWER", (0, -0.2, 0.55), (0, math.pi, 0), 0.045), ("LabelSuit", "SUIT", (0.776, 0.6, -2.99), (0, -Y90, 0), 0.05)):
    s.text(name, text, pos, rot, h)
s.group = "Interior"
s.logo("mark", (0, 0.86, 0.55), (-1, 0, 0), (0, 1, 0), 0.26)
s.group = "Exterior"

# ------------------------------------------------------------------ scripted nodes
s.script("PilotSeat", "seat", (0, -0.3, -4.6), {"EyeOffset": "Vector3(0, 0.8, 0.1)", "ExitOffset": "Vector3(0, -0.5, 0.75)"})
for name, pos, rot, page, size in (("MfdLeft", (-0.62, 0.2, -5.52), (-0.2, 0.52, 0), 0, (0.5, 0.4)), ("MfdRight", (0.62, 0.2, -5.52), (-0.2, -0.52, 0), 1, (0.5, 0.4)),
                                   ("MfdCenter", (0, -0.2, -5.3), (-0.35, 0, 0), 2, (0.42, 0.32)), ("MfdPower", (0.46, -0.2, -5.27), (-0.35, -0.25, 0), 4, (0.4, 0.32)),
                                   ("MfdNav", (-0.46, -0.2, -5.27), (-0.35, 0.25, 0), 3, (0.4, 0.32))):
    s.script(name, "mfd", pos, {"Page": page, "SizeM": f"Vector2({size[0]}, {size[1]})"}, rot)
s.script("MfdCaution", "mfd", (0.03, 0.12, -5.4), {"Page": 5, "SizeM": "Vector2(0.3, 0.12)", "Resolution": "Vector2i(640, 256)"}, (-0.35, 0, 0))
s.script("MasterCaution", "caution", (-0.17, 0.12, -5.4), rot=(-0.35, 0, 0))
s.script("CanopyHud", "hud", (0, 0.53, -5.05), rot=(0.12, 0, 0))
s.script("FleetConsole", "fleet", (-0.9, 0.4, 0.0), {"SizeM": "Vector2(0.4, 0.26)"}, (0, Y90, 0), paths=())
PANELS = [("AvionicsPanel", (-0.85, 0.3, -3.53), (0, math.pi, 0), "Avionics access", ["sensors", "life_support", "cargo"]),
          ("WeaponsPanel", (0.82, 0.24, -1.88), (0, -Y90, 0), "Weapons and shield access", ["capacitor", "shield", "hardpoint_port", "hardpoint_starboard", "weapon_port", "weapon_starboard", "missile_bay"]),
          ("EngineeringPanel", (0, 0.3, 0.52), (0, math.pi, 0), "Reactor and drive access", ["reactor", "main_engine_port", "main_engine_starboard", "rcs", "radiator_port", "radiator_starboard", "decoy_dispenser", "long_range_drive"])]
for name, pos, rot, title, slots in PANELS:
    s.script(name, "repair", pos, {"Title": f'"{title}"', "Slots": strings(slots)}, rot)
assert sorted(x for p in PANELS for x in p[4]) == sorted(c["slot"] for c in s.data["components"]), "a component no panel reaches"
s.script("CabinBreaches", "breaches", (0, 0, 0))
s.script("ExtinguisherStation", "extinguisher", (-1.11, 0.2, 0.37), {"Mesh": 'NodePath("../Hull/Interior/Extinguisher")'}, paths=("Ship", "Mesh"))
s.script("CabinFires", "fires", (0, 0, 0), {"Extinguisher": 'NodePath("../ExtinguisherStation")'}, paths=("Ship", "Extinguisher"))
s.lamp("CockpitLight", (0, 1.2, -4.0), 3.4, 0.9)
s.lamp("DashLight", (0, -0.35, -5.2), 1.3, 0.35)
s.lamp("BayLight", (0, 0.95, -2.2), 4.0, 1.1)
s.lamp("BayLightAft", (0, 0.95, -0.4), 3.6, 1.0)
s.lamp("AirlockLight", (-1.95, 0.95, hz), 2.6, 1.0)
s.probe("BayProbe", (-1.2, DECK, -3.4), (1.2, CEIL, 0.6))
s.script("Airlock", "airlock", (-2.54, 0.35, HATCH[1] + 0.13), {"OuterOffset": f"Vector3(-3.95, -0.05, {hz})", "InnerStandPoint": f"Vector3(-1.95, {DECK}, {hz})", "AirlockId": '"port_airlock"',
         "Prompt": '"Open the outer hatch"', "OpeningCenter": f"Vector3(-2.79, 0.19, {hz})", "OpeningNormal": "Vector3(-1, 0, 0)", "OpeningSize": "Vector2(0.9, 1.94)"})
s.script("AirlockPanel", "airlock_panel", (-1.95, 0.45, -2.63), {"AirlockId": '"port_airlock"'})
s.script("AirlockPanelBay", "airlock_panel", (-1.17, 0.4, -2.62), {"AirlockId": '"port_airlock"'}, (0, Y90, 0))
s.script("AirlockInnerDoor", "door", (-1.25, 0.15, hz), {"Size": "Vector3(0.94, 1.94, 0.05)", "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": '"airlock_inner"'}, (0, Y90, 0), ("Grid", "Ship"))
s.script("CockpitDoor", "door", (0, 0.15, -3.45), {"Size": "Vector3(0.94, 1.94, 0.05)", "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": '"cockpit_door"'}, None, ("Grid", "Ship"))
s.script("CargoAccess", "cargo", (0, DECK + 0.05, -0.5), {"Prompt": '"Kit locker"'})
plate = s.sub("BoxMesh", {"material": s.mat("wall_dark"), "size": "Vector3(0.6, 0.02, 0.6)"})
handle = s.sub("BoxMesh", {"material": s.mat("mark_red"), "size": "Vector3(0.18, 0.02, 0.03)"})
s.tail.append(f'[node name="Plate" type="MeshInstance3D" parent="CargoAccess"]\nposition = Vector3(0, -0.045, 0)\nmesh = SubResource("{plate}")\n')
s.tail.append(f'[node name="Handle" type="MeshInstance3D" parent="CargoAccess"]\nposition = Vector3(0, -0.03, 0.24)\nmesh = SubResource("{handle}")\n')
s.script("SuitLocker", "locker", (0.75, 0.2, -2.95), paths=())

for name, lo, hi in (("Body", (-1.35, -1.25, -7.0), (1.35, 1.5, 7.2)), ("Spine", (-0.5, 1.5, -2.6), (0.5, 2.05, 5.0)), ("Nose", (-0.8, -1.2, -10.2), (0.8, 0.1, -7.0)),
                     ("CheekPort", (-2.75, -1.1, -4.5), (-1.35, 1.5, 7.5)), ("CheekStbd", (1.35, -1.1, -4.5), (2.75, 1.5, 7.5)),
                     ("GunPort", (-2.1, -0.4, -7.3), (-1.55, 0.2, -4.5)), ("GunStbd", (1.55, -0.4, -7.3), (2.1, 0.2, -4.5)),
                     ("WingPort", (-6.05, -0.8, 1.5), (-2.75, 0.05, 5.7)), ("WingStbd", (2.75, -0.8, 1.5), (6.05, 0.05, 5.7)),
                     ("FinPort", (-3.1, 1.2, 4.6), (-2.0, 3.0, 7.2)), ("FinStbd", (2.0, 1.2, 4.6), (3.1, 3.0, 7.2)),
                     ("Skids", (-1.75, -1.65, 1.4), (1.75, -1.2, 3.4)), ("NoseSkid", (-0.2, -1.65, -7.2), (0.2, -1.2, -6.0))):
    s.collider(name, lo, hi)
s.check(open_zones=(("cockpit", 0.1),))
s.write(spawn=(0, DECK, -0.6))
