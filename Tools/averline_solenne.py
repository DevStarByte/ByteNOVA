#!/usr/bin/env python3
"""Generates Scenes/Ships/Solenne.tscn and its meshes: Averline's personal tourer.

Run from the repo root: python3 Tools/averline_solenne.py ; then godot-mono --headless --path . --import
Ship frame: +X starboard, +Y up, -Z forward, floor top at y = -0.5; data in Data/Ships/averline_solenne.json.
"""
import json
import math

from averline_common import (TAU, Body, Meshes, Scene, check_clear, cross, curve, frame, lerp, subv, unit, vec)

ID, FOLDER = "averline_solenne", "Assets/Models/averline_solenne"
FLOOR = -0.5
M, S = Meshes(), Scene("Solenne", ID)
PI = math.pi

# ------------------------------------------------------------------------------------------------------ the lines
HULL = Body(half_w=curve((-9.6, 0.22), (-9.2, 0.62), (-8.3, 1.08), (-7, 1.56), (-5, 2.06), (-3, 2.30), (0, 2.42), (2.4, 2.40), (4.5, 2.12), (6.5, 1.56), (8, 1.05), (9.2, 0.80)),
            top=curve((-9.6, 0.03), (-9.2, 0.24), (-8.3, 0.52), (-7, 1.08), (-5.8, 1.60), (-4.6, 2.0), (-3, 2.26), (0, 2.40), (3, 2.30), (5, 2.02), (7, 1.58), (9.2, 1.20)),
            bottom=curve((-9.6, -0.32), (-9.2, -0.52), (-8.3, -0.78), (-7, -1.05), (-5, -1.32), (-2, -1.50), (2, -1.50), (4.5, -1.24), (6.5, -0.80), (8, -0.46), (9.2, -0.36)),
            waist=curve((-9.6, -0.14), (-7, 0.05), (-3, 0.32), (2, 0.38), (9.2, 0.42)),
            n=curve((-9.6, 2.0), (-5, 2.3), (0, 2.55), (4, 2.4), (9.2, 2.0)))
SHEER = curve((-9.6, -0.20), (-7, -0.42), (-3, -0.60), (1.5, -0.66), (4.5, -0.46), (7, -0.10), (9.2, 0.16))
# Half angle of the dark arc along the crown: canopy glass forward, a tapering spine aft
ARC = curve((-9.1, 0.10), (-8.3, 0.66), (-7, 1.02), (-5, 1.20), (-3.2, 1.05), (0, 0.50), (4, 0.30), (9.2, 0.16))
LINER = Body(half_w=curve((-3.2, 1.98), (0, 2.10), (2.95, 2.05), (4.75, 1.80)), top=curve((-3.2, 1.86), (0, 1.90), (2.95, 1.88), (4.75, 1.72)),
             bottom=lambda z: -1.0, waist=lambda z: 0.40, n=2.7)
NOSE, TAIL, CANOPY = -9.2, 9.2, (-8.3, -3.2)
DOOR = (0.95, 2.05, -0.55, 1.55)          # outer hatch cut-out: z0, z1, y0, y1
WINDOW = (-2.75, -0.55, 0.52, 1.06)
BULK_FWD, BULK_AFT, STERN = -3.2, 2.95, 4.72


def low(z): return HULL.t_at(z, SHEER(z), 1) - TAU     # sheer line, starboard, as an angle just below 0
def low_port(z): return HULL.t_at(z, SHEER(z), -1)
def at_y(y, side, body=HULL):
    line = body.t_line(y, side)
    return (lambda z: line(z) if line(z) < PI * 1.5 or side < 0 else line(z) - TAU)


def skin(mat, z0, z1, t0, t1, nz=None, nt=6):
    """A hull panel with its dark backing behind the joints."""
    nz = nz or max(2, round((z1 - z0) / 0.28))
    M.panel(mat, HULL.at, z0, z1, t0, t1, nz, nt, depth=0.03)
    M.panel("void", HULL.at, z0, z1, t0, t1, nz, nt, gap=0, depth=0, lift=-0.027)


# ---------------------------------------------------------------------------------------------------------- shell
Z = [NOSE, -8.3, -7.0, -5.1, -3.2, -2.75, -0.55, 0.95, 2.05, 3.4, 5.0, 6.6, 8.0, TAIL]
for a, b in zip(Z, Z[1:]):
    for side in (1, -1):
        def pair(lo, hi):   # panels are laid out on the starboard side and mirrored
            return (lo, hi) if side > 0 else (hi, lo)
        sheer = low if side > 0 else low_port
        arc = (lambda z: PI / 2 - ARC(z)) if side > 0 else (lambda z: PI / 2 + ARC(z))
        if a >= BULK_FWD and b <= 5.0:
            y1, y2 = at_y(WINDOW[2], side), at_y(WINDOW[3], side)
            if side < 0 and a == DOOR[0]:
                skin("pearl", a, b, at_y(DOOR[2], side), sheer, nt=1)
                skin("pearl", a, b, arc, at_y(DOOR[3], side), nt=5)
                continue
            skin("pearl", a, b, *pair(sheer, y1), nt=6)
            if (a, b) == WINDOW[:2]:
                M.panel("glass", HULL.at, a + 0.05, b - 0.05, *pair(y1, y2), 8, 4, gap=0.03, depth=0.0, lift=-0.02)
            else:
                skin("pearl", a, b, *pair(y1, y2), nt=4)
            skin("pearl", a, b, *pair(y2, arc), nt=6)
        else:
            skin("pearl", a, b, *pair(sheer, arc), nt=10)
        # the lower body, night teal
        keel = -PI / 2 + 0.62 if side > 0 else 1.5 * PI - 0.62
        skin("teal", a, b, *pair(keel, sheer), nt=7)
    skin("teal", a, b, 1.5 * PI - 0.62, 1.5 * PI + 0.62, nt=8)
    if a >= CANOPY[1]:
        skin("teal", a, b, lambda z: PI / 2 - ARC(z), lambda z: PI / 2 + ARC(z), nt=6)
skin("teal", NOSE, -8.3, lambda z: PI / 2 - ARC(z), lambda z: PI / 2 + ARC(z), nt=6)
# canopy: two great panes and their hoop frames
for a, b in ((-8.3, -5.6), (-5.6, -3.2)):
    M.panel("glass", HULL.at, a, b, lambda z: PI / 2 - ARC(z), lambda z: PI / 2 + ARC(z), 16, 22, gap=0.02, depth=0.0)
for z, w in ((-8.3, 0.05), (-5.6, 0.035), (-3.22, 0.07)):
    M.panel("gunmetal", HULL.at, z - w, z + w, lambda q: PI / 2 - ARC(q) - 0.02, lambda q: PI / 2 + ARC(q) + 0.02, 2, 26, gap=0, depth=0.05, lift=0.008)
# copper: the sheer line and the edge of the dark arc, nose to tail
for side in (1, -1):
    line = low if side > 0 else low_port
    M.panel("copper", HULL.at, NOSE, TAIL, lambda z: line(z) - 0.022 / HULL.half_w(z), lambda z: line(z) + 0.022 / HULL.half_w(z), 90, 1, gap=0, depth=0.015, lift=0.009)
    edge = lambda z: PI / 2 - side * ARC(z)
    M.panel("copper", HULL.at, NOSE, TAIL, lambda z: edge(z) - 0.012 / HULL.half_w(z), lambda z: edge(z) + 0.012 / HULL.half_w(z), 90, 1, gap=0, depth=0.012, lift=0.010)
    M.panel("gunmetal", HULL.at, *CANOPY, lambda z: edge(z) - side * 0.012 - 0.034 / HULL.half_w(z), lambda z: edge(z) - side * 0.012 + 0.034 / HULL.half_w(z), 40, 2, gap=0, depth=0.03, lift=0.005)
    # slim headlamps in the nose
    M.panel("lens", HULL.at, -9.12, -8.15, *sorted((at_y(-0.03, side)(-8.6), at_y(0.09, side)(-8.6))), 10, 2, gap=0.0, depth=0.01, lift=0.008)
    M.panel("white_light", HULL.at, -9.05, -8.25, *sorted((at_y(0.02, side)(-8.6), at_y(0.045, side)(-8.6))), 10, 1, gap=0.0, depth=0.0, lift=0.012)
    # flank grilles ahead of the wing root and service hatches
    for k in range(7):
        z = 3.55 + 0.17 * k
        M.panel("gunmetal", HULL.at, z, z + 0.09, *sorted((at_y(1.12, side)(z), at_y(1.5, side)(z))), 1, 4, gap=0, depth=0.03, lift=0.03)
    for z0, z1, y0, y1 in ((-4.5, -3.9, -0.35, 0.05), (-6.6, -6.1, -0.25, 0.05), (5.3, 6.1, 1.05, 1.35)):
        M.panel("pearl", HULL.at, z0, z1, *sorted((at_y(y0, side)(z0), at_y(y1, side)(z0))), 3, 3, gap=0, depth=0.01, lift=0.006)
        p = HULL.at(z1 - 0.08, (at_y(y0, side)(z0) + at_y(y1, side)(z0)) / 2)
        M.box("copper", (p[0] - 0.012, p[1] - 0.03, p[2] - 0.012), (p[0] + 0.012, p[1] + 0.03, p[2] + 0.012), 0.004)
# the nose: one dark sensor lens
M.pillow("lens", (0, (HULL.top(NOSE) + HULL.bottom(NOSE)) / 2, NOSE), (2 * HULL.half_w(NOSE) - 0.02, HULL.top(NOSE) - HULL.bottom(NOSE) - 0.02, 0.62), 2.1, seg=(14, 28))
# door and window surrounds: rounded edges in the hull and reveals to the inside
for side in (1, -1):
    def flank(z, y, s=side): return HULL.side(z, y, s)
    if side < 0:
        M.rim("copper", flank, *DOOR, n=14, inner=0.045, lift=0.008, back=lambda p: (-1.90, p[1], p[2]), out=side)
    M.rim("gunmetal", flank, *WINDOW, n=4, inner=0.03, lift=0.008, back=lambda p, s=side: (s * LINER.x_at(p[2], p[1]), p[1], p[2]), out=side)

# ------------------------------------------------------------------------------------------------------ the tail
c = (0, 0.42, 0)
r = HULL.half_w(TAIL)
M.lathe("copper", c, [(TAIL - 0.01, r - 0.02), (TAIL + 0.02, r + 0.012), (TAIL + 0.07, r + 0.012), (TAIL + 0.09, r - 0.01)], seg=48)
M.lathe("bell", c, [(TAIL + 0.08, r - 0.015), (TAIL + 0.30, r - 0.06), (TAIL + 0.55, r - 0.13), (TAIL + 0.57, r - 0.16), (TAIL + 0.50, r - 0.18), (TAIL - 0.1, 0.52), (TAIL - 0.5, 0.40)], seg=48)
M.lathe("glow", c, [(TAIL - 0.45, 0.42), (TAIL - 0.45, 0.0)], seg=32)
for k in range(24):
    a = TAU * k / 24
    M.box("gunmetal", (-0.012, 0.665, TAIL + 0.1), (0.012, 0.70, TAIL + 0.48), 0.004, frame(c, (0, 0, a)))
for k in range(8):
    a = TAU * k / 8
    M.tube("steel", [(0.46 * math.cos(a), 0.42 + 0.46 * math.sin(a), TAIL - 0.4), (0.56 * math.cos(a), 0.42 + 0.56 * math.sin(a), TAIL + 0.3)], 0.018, 6)

# the hoop: an annular tail wing that carries the radiators
RX, RY, RC = 4.72, 2.5, 0.98


def hoop(u, v):
    s2 = math.sin(u) ** 2
    up = math.sin(u) > 0
    mid = 6.1 + (1.75 if up else 0.75) * s2
    chord = lerp(2.5, 1.55 if up else 1.5, s2)
    thick = lerp(0.30, 0.17, s2)
    x, y = RX * math.cos(u), RC + RY * math.sin(u)
    nx, ny = unit((math.cos(u) / RX, math.sin(u) / RY, 0))[:2]
    d = thick / 2 * math.sin(v) * (1 - 0.55 * math.cos(v)) * 0.9     # round leading edge, fine trailing edge
    return (x + nx * d, y + ny * d, mid + chord / 2 * math.cos(v))


LEAD = 0.42
M.panel("void", hoop, 0, TAU, 0.05, TAU - 0.05, 96, 24, gap=0, depth=0, lift=-0.02)      # dark behind the joints
for k in range(16):
    u0, u1 = TAU * (k - 0.5) / 16, TAU * (k + 0.5) / 16
    hot = k in (0, 1, 15, 7, 8, 9)
    M.panel("pearl", hoop, u0, u1, 0.30, PI - LEAD, 6, 8, gap=0.004)
    M.panel("teal", hoop, u0, u1, -0.30, 0.30, 6, 4, gap=0.004)
    M.panel("teal" if not hot else "radiator", hoop, u0, u1, PI + LEAD, TAU - 0.30, 6, 8, gap=0.004)
    M.panel("copper", hoop, u0, u1, PI - LEAD, PI + LEAD, 6, 8, gap=0.0, depth=0)
    if hot:
        for j in range(1, 12):
            u = lerp(u0, u1, j / 12)
            def cooling_fin(a, b):
                h = hoop(u, a)
                return (h[0] - 0.05 * b * math.cos(u), h[1] - 0.05 * b * math.sin(u), h[2])
            for out in (1, -1):
                M.panel("radiator", cooling_fin, PI + 0.75, TAU - 0.75, 0, 1, 8, 1, gap=0, depth=0, lift=0.002, out=out)


def blade(root, tip, th0, th1, normal, bow=0.0):
    """A swept fin between two chords ((x, y, z_lead, z_trail)); normal is its thickness direction."""
    def P(k, v):
        e = k * k * (3 - 2 * k)
        chord = lerp(root[3] - root[2], tip[3] - tip[2], k)
        mid = lerp((root[3] + root[2]) / 2, (tip[3] + tip[2]) / 2, k)
        d = lerp(th0, th1, k) / 2 * math.sin(v) * (1 - 0.5 * math.cos(v)) * (1 + 1.2 * (max(0, 0.18 - k) / 0.18) ** 2)
        return (lerp(root[0], tip[0], k) + normal[0] * d, lerp(root[1], tip[1], e if bow else k) + bow * math.sin(PI * k) + normal[1] * d, mid + chord / 2 * math.cos(v))
    return P


FINS = [(blade((1.98, 0.10, 2.7, 6.9), (4.62, 0.98, 5.0, 7.2), 0.42, 0.20, (0, 1), 0.10), -1, "teal"),
        (blade((-1.98, 0.10, 2.7, 6.9), (-4.62, 0.98, 5.0, 7.2), 0.42, 0.20, (0, 1), 0.10), 1, "teal"),
        (blade((0, 1.35, 5.2, 8.4), (0, RC + RY - 0.03, 7.15, 8.55), 0.30, 0.13, (1, 0)), 1, "pearl"),
        (blade((0, -0.35, 5.4, 7.6), (0, RC - RY + 0.03, 6.2, 7.5), 0.26, 0.13, (1, 0)), -1, "pearl")]
for P, out, under in FINS:
    M.panel("void", P, 0.02, 0.98, 0.1, TAU - 0.1, 20, 24, gap=0, depth=0, lift=-0.014, out=out)
    for k0, k1 in ((0.0, 0.42), (0.42, 1.0)):
        M.panel("pearl", P, k0, k1, 0.35, PI - 0.4, 10, 10, out=out)
        M.panel(under, P, k0, k1, PI + 0.4, TAU - 0.35, 10, 10, out=out)
        M.panel("teal", P, k0, k1, -0.35, 0.35, 10, 4, out=out)
    M.panel("copper", P, 0, 1, PI - 0.4, PI + 0.4, 18, 6, gap=0, depth=0, out=out)

# lights, thrusters, gun, underside
for side, mat in ((-1, "red_light"), (1, "green_light")):
    M.pillow("gunmetal", (side * (RX + 0.13), RC, 5.35), (0.10, 0.12, 0.62), 2.4)
    M.pillow(mat, (side * (RX + 0.17), RC, 5.30), (0.07, 0.07, 0.34), 2.4)
M.pillow("white_light", (0, RC + RY + 0.05, 8.62), (0.34, 0.07, 0.10), 2.4)


def thruster(p, axis, sign):
    """A flush attitude-thruster port: a plate, a throat, a dark core."""
    prof = [(0.0, 0.125), (0.018, 0.115), (0.018, 0.072), (-0.06, 0.045)]
    if sign < 0:
        g = Meshes()
        g.lathe("gunmetal", (0, 0, 0), prof, axis, 20)
        i = "xyz".index(axis)
        flip = lambda q: tuple(-c if k == i else c for k, c in enumerate(q))
        for pts, ns in g.faces[("exterior", "gunmetal")]:
            M.face("gunmetal", [tuple(a + b for a, b in zip(flip(q), p)) for q in pts][::-1], [flip(q) for q in ns][::-1])
    else:
        M.lathe("gunmetal", p, prof, axis, 20)
    core = tuple(c + (sign * 0.004 if "xyz"[i] == axis else 0) for i, c in enumerate(p))
    M.pillow("void", core, tuple(0.02 if "xyz"[i] == axis else 0.13 for i in range(3)), 2.0, seg=(6, 14))


for z in (-7.6, 7.35):
    for side in (-1, 1):
        for dz in ((0, 0.30, 0.60) if z < 0 else (0, 0.28)):
            y = HULL.waist(z) + 0.06
            thruster((side * (HULL.x_at(z + dz, y) + 0.004), y, z + dz), "x", side)
    for dz in (0, 0.30):
        thruster((0.0, HULL.bottom(z + dz) - 0.004, z + dz), "y", -1)
for dz in (0, 0.3):
    thruster((0.0, HULL.top(4.2 + dz) + 0.004, 4.2 + dz), "y", 1)
M.pillow("teal", (0, HULL.bottom(-6.6) - 0.04, -6.55), (0.62, 0.46, 2.3), 2.3, seg=(12, 28))
GUN = (0, -1.16)
M.tube("gunmetal", [(*GUN, -7.0), (*GUN, -7.95)], 0.085, 16)
M.tube("steel", [(*GUN, -7.9), (*GUN, -8.6)], 0.042, 14)
M.tube("gunmetal", [(*GUN, -8.44), (*GUN, -8.6)], 0.062, 14)
M.tube("void", [(*GUN, -8.58), (*GUN, -8.605)], 0.026, 10)
for x, z0, z1 in ((0, -5.0, -3.6), (1.1, 1.0, 2.6), (-1.1, 1.0, 2.6)):   # landing-gear doors
    t0, t1 = 1.5 * PI + (x - 0.32) / 1.55, 1.5 * PI + (x + 0.32) / 1.55
    M.panel("teal", HULL.at, z0, z1, t0, t1, 6, 4, gap=0, depth=0.012, lift=0.008)
    for q in (z0 + 0.2, z1 - 0.2):
        M.panel("copper", HULL.at, q - 0.03, q + 0.03, t0 + 0.02, t0 + 0.06, 1, 1, gap=0, depth=0.01, lift=0.016)
for z in (0.2, 1.2, 2.2, 3.2):   # recessed-looking EVA grips along the spine
    y = HULL.top(z)
    M.tube("copper", [(-0.22, y - 0.02, z), (-0.20, y + 0.05, z), (0.20, y + 0.05, z), (0.22, y - 0.02, z)], 0.012, 8)
for z, w in ((0.75, 0), (2.25, 0)):   # grab rails either side of the hatch
    x = -HULL.x_at(z, 0.5)
    M.tube("copper", [(x + 0.05, 0.02, z), (x - 0.07, 0.06, z), (-HULL.x_at(z, 0.55) - 0.07, 0.55, z), (-HULL.x_at(z, 1.1) - 0.07, 1.08, z), (-HULL.x_at(z, 1.14) + 0.05, 1.12, z)], 0.016, 8)
M.tube("steel", [(0.25, HULL.top(3.9) - 0.05, 3.9), (0.25, HULL.top(3.9) + 0.35, 4.05)], [0.02, 0.006], 8)

# ============================================================================================== the interior
M.group = "interior"


def inner(z, t):
    """The hull's own inside face, for the cockpit lining."""
    p = HULL.at(z, t)
    e = 1e-3
    n = unit(cross(subv(HULL.at(z, t + e), HULL.at(z, t - e)), subv(HULL.at(z + e, t), HULL.at(z - e, t))))
    return tuple(p[i] - 0.10 * n[i] for i in range(3))


# -- linings
def line_y(y, side):
    return at_y(y, side, LINER)


def lining(z0, z1, side, rows, nz):
    a, b = line_y(rows[0][1], side), line_y(rows[-1][2], side)
    if rows[-1][2] < WINDOW[2] + 0.01 or not (z0 >= WINDOW[0] and z1 <= WINDOW[1]):      # dark behind the joints
        M.panel("black", LINER.at, z0, z1, *((a, b) if side > 0 else (b, a)), nz, 10, gap=0, depth=0, out=-1, lift=-0.01)
    for mat, y0, y1, nt in rows:
        a, b = line_y(y0, side), line_y(y1, side)
        M.panel(mat, LINER.at, z0, z1, *((a, b) if side > 0 else (b, a)), nz, nt, gap=0.003, depth=0.012, out=-1, lift=0.014 if mat == "copper" else 0)


ROWS_LOW = [("tan", FLOOR, 0.36, 5), ("copper", 0.36, 0.385, 1)]
ROWS_WIN = [("cream", 0.385, WINDOW[2], 2), ("cream", WINDOW[2], WINDOW[3], 3)]
ROWS_TOP = [("cream", WINDOW[3], 1.34, 3), ("copper", 1.34, 1.355, 1), ("walnut", 1.355, 1.60, 3)]
saloon = [-3.2, -2.75, -1.65, -0.55, 0.2, 0.95]
for side in (1, -1):
    for a, b in zip(saloon, saloon[1:]):
        window = a >= WINDOW[0] and b <= WINDOW[1]
        lining(a, b, side, ROWS_LOW + ROWS_WIN[:1] + ([] if window else ROWS_WIN[1:]) + ROWS_TOP, 5)
    M.rim("copper", lambda z, y, s=side: LINER.side(z, y, s), *WINDOW, n=4, inner=0.03, lift=0.006, out=-side)
lining(0.95, 2.95, 1, [("white", FLOOR, 0.6, 5), ("copper", 0.6, 0.62, 1), ("white", 0.62, 1.6, 5)], 7)
for side in (1, -1):
    lining(2.95, STERN, side, [("gunmetal", FLOOR, 0.1, 3), ("white", 0.1, 0.8, 4), ("white", 0.8, 1.5, 4)], 5)


# ceilings: a linen vault between two coves of light
def ceiling(z0, z1, x0, x1, nz, nt, mat="linen"):
    def P(z, x):
        return (x, LINER.waist(z) + (LINER.top(z) - LINER.waist(z)) * (1 - abs(x / LINER.half_w(z)) ** LINER.n(z)) ** (1 / LINER.n(z)), z)
    M.panel(mat, P, z0, z1, x0, x1, nz, nt, gap=0.003, depth=0.02, out=1)


for a, b in zip(saloon, saloon[1:]):
    ceiling(a, b, -0.86, 0.86, 4, 12)
    for s in (1, -1):
        ceiling(a, b, 0.86 if s > 0 else -0.93, 0.93 if s > 0 else -0.86, 4, 1, "strip")
        ceiling(a, b, 0.93 if s > 0 else (lambda z: -LINER.x_at(z, 1.6)), (lambda z: LINER.x_at(z, 1.6)) if s > 0 else -0.93, 4, 4, "cream")
ceiling(0.95, 2.95, -0.50, 0.50, 6, 6)
ceiling(0.95, 2.95, 0.50, lambda z: LINER.x_at(z, 1.6), 6, 6, "white")
ceiling(2.95, STERN, lambda z: -LINER.x_at(z, 1.5), lambda z: LINER.x_at(z, 1.5), 5, 14, "white")
M.box("strip", (-0.05, 1.80, 1.15), (0.05, 1.865, 2.75), 0.01)
for x in (-0.62, 0.62):
    M.box("strip", (x - 0.03, 1.60, 3.15), (x + 0.03, 1.70, 4.5), 0.01)


# floors follow the lining
def floor(mat, z0, z1, x0, x1, y=FLOOR, nz=8, gap=0.0):
    M.panel(mat, lambda z, x: (x, y, z), z0, z1, x0, x1, nz, 1, gap=gap, depth=0.0, out=-1)


def edge_x(z): return LINER.x_at(z, FLOOR) + 0.03


floor("carpet", BULK_FWD, 0.95, lambda z: -edge_x(z), edge_x)
floor("walnut", 0.95, BULK_AFT, -0.5, edge_x)
floor("rubber", BULK_AFT, STERN, lambda z: -edge_x(z), edge_x)
M.box("black", (-1.45, FLOOR - 0.02, -6.42), (1.45, 0.45, -6.38), 0.0)      # end of the footwell
floor("carpet", -6.42, BULK_FWD, lambda z: -HULL.x_at(z, FLOOR) + 0.08, lambda z: HULL.x_at(z, FLOOR) - 0.08)


# bulkheads fill the section from the hull's inside face to a rounded doorway
def bulkhead(z0, z1, half_w, y0, y1, mat_fwd, mat_aft, trim="copper", inset=0.05):
    angles = [TAU * k / 72 for k in range(72)]
    waist = HULL.waist(z0)

    def outer(t, z):
        p = HULL.at(z, t)
        c = (0, waist, z)
        k = 1 - inset / math.hypot(p[0], p[1] - waist)
        return (p[0] * k, waist + (p[1] - waist) * k, z)

    def hole(t, grow=0.0, n=9):
        if half_w == 0:
            return (0, waist)
        cy, h, w = (y0 + y1) / 2, (y1 - y0) / 2 + grow, half_w + grow
        lo, hi = 0.0, 5.0
        for _ in range(40):
            r = (lo + hi) / 2
            inside = abs(r * math.cos(t) / w) ** n + abs((waist + r * math.sin(t) - cy) / h) ** n < 1
            lo, hi = (r, hi) if inside else (lo, r)
        return (lo * math.cos(t), waist + lo * math.sin(t))
    for t0, t1 in zip(angles, angles[1:] + [TAU]):
        a, b = outer(t0, z0), outer(t1, z0)
        p, q = hole(t0), hole(t1)
        for z, mat, fwd in ((z0, mat_fwd, True), (z1, mat_aft, False)):
            pts = [(p[0], p[1], z), (a[0], a[1], z), (b[0], b[1], z), (q[0], q[1], z)]
            pts = pts if half_w else pts[:3]
            M.face(mat, pts[::-1] if fwd else pts)
        if half_w:
            M.face(trim, [(p[0], p[1], z0), (p[0], p[1], z1), (q[0], q[1], z1), (q[0], q[1], z0)])
            g, h = hole(t0, 0.035), hole(t1, 0.035)
            for z, s in ((z0 - 0.008, -1), (z1 + 0.008, 1)):
                ring = [(p[0], p[1], z), (g[0], g[1], z), (h[0], h[1], z), (q[0], q[1], z)]
                M.face(trim, ring if s > 0 else ring[::-1])


bulkhead(BULK_FWD - 0.06, BULK_FWD + 0.06, 0.55, FLOOR - 0.3, 1.5, "tan", "walnut")
bulkhead(BULK_AFT - 0.06, BULK_AFT + 0.06, 0.45, FLOOR - 0.3, 1.5, "walnut", "white")
bulkhead(0.92, 0.97, 0.46, FLOOR - 0.3, 1.68, "walnut", "white")
bulkhead(STERN, STERN + 0.05, 0, 0, 0, "white", "gunmetal")

# -- cockpit lining: hide below the glass, a walnut rail along the sill
for side in (1, -1):
    for a, b in ((-7.9, -6.6), (-6.6, -5.2), (-5.2, -3.26)):
        t_floor = (lambda z: HULL.t_at(z, max(FLOOR - 0.1, HULL.bottom(z) + 0.25), 1) - TAU) if side > 0 else (lambda z: HULL.t_at(z, max(FLOOR - 0.1, HULL.bottom(z) + 0.25), -1))
        sill = lambda z: PI / 2 - side * (ARC(z) + 0.02)
        rail = lambda z: PI / 2 - side * (ARC(z) + 0.10)
        lip = lambda z: PI / 2 - side * (ARC(z) - 0.035)
        mid = lambda z: (t_floor(z) * 0.52 + rail(z) * 0.48)
        for mat, lo, hi, nt in (("tan", t_floor, mid, 6), ("cream", mid, rail, 5), ("walnut", rail, sill, 2), ("black", sill, lip, 1)):
            M.panel("black", inner, a, b, *((lo, hi) if side > 0 else (hi, lo)), 7, nt, gap=0, depth=0, lift=-0.01, out=-1)
            M.panel(mat, inner, a, b, *((lo, hi) if side > 0 else (hi, lo)), 7, nt, gap=0.003, out=-1)


# the cowl deck runs from the dash to the foot of the windscreen
def deck_y(z): return min(0.58, HULL.at(z, PI / 2 - ARC(z))[1] - 0.05)


M.panel("black", lambda z, k: (k * (HULL.x_at(z, deck_y(z)) - 0.06), deck_y(z), z), -8.28, -5.95, -1, 1, 16, 8, gap=0, depth=0, out=-1)


# -- the dash: a leather cowl sweeping round both seats, walnut fascia, copper line
def dash_line(k): return (1.52 * k, -5.90 + 0.42 * k * k)


def dash(points, mat, n=28, flip=False):
    rows = []
    for i in range(n + 1):
        k = -1 + 2 * i / n
        x, z = dash_line(k)
        lean = unit((-0.84 * k, 0, 1.52))
        row = []
        for d, y in points:
            px, pz = x + lean[0] * d, z + lean[2] * d
            room = max(0.05, HULL.x_at(pz, y) - 0.13)       # the cowl ends at the lining
            row.append((max(-room, min(room, px)), y, pz))
        rows.append(row)
    M.grid(mat, rows, flip=flip)


dash([(-1.25, 0.02), (-0.95, 0.30), (-0.55, 0.52), (-0.20, 0.625), (0.0, 0.645), (0.05, 0.63), (0.065, 0.60), (0.05, 0.575)], "black", flip=True)
dash([(0.02, 0.575), (0.16, 0.18)], "walnut", flip=True)
dash([(0.165, 0.182), (0.17, 0.168), (0.165, 0.155)], "copper", flip=True)
dash([(0.16, 0.155), (0.10, 0.0), (-0.25, -0.12), (-0.8, -0.2)], "black", flip=True)
for x in (-1.02, -0.52, 0.52, 1.02):      # bezels round the displays
    k = x / 1.52
    f = frame((x, 0.385, dash_line(k)[1] + 0.105), (-0.34, 0.84 * k / 1.52 * -1, 0))
    M.box("black", (-0.215, -0.165, -0.03), (0.215, 0.165, 0.004), 0.01, f)
M.tube("copper", [(0, 0.40, -5.80), (0, 0.40, -5.74)], 0.055, 24)        # the maker's clock
M.tube("lens", [(0, 0.40, -5.80), (0, 0.40, -5.735)], 0.047, 24)
for k in range(5):                                                        # a row of turned switches
    x = -0.16 + 0.08 * k
    M.tube("copper", [(x, 0.255, -5.80), (x, 0.262, -5.725)], 0.012, 10)

SX, SZ = 0.62, -4.60                                                       # pilot seat column


def seat(x, z, yaw=0.0, hide="cream", bolster="tan"):
    f = frame((x, 0, z), (0, yaw, 0))
    b = frame((x, 0, z), (0, yaw, 0))
    tilt = frame((0, 0.10, 0.27), (0.20, 0, 0))
    back = lambda p, point=True: b(tilt(p, point), point)
    M.pillow(hide, (0, 0.045, -0.02), (0.46, 0.17, 0.56), 4.0, f)
    for s in (-1, 1):
        M.pillow(bolster, (s * 0.225, 0.075, -0.02), (0.10, 0.20, 0.56), 3.2, f)
        M.pillow(bolster, (s * 0.215, 0.36, -0.035), (0.11, 0.62, 0.17), 3.2, back)
    for k in range(4):
        M.pillow(hide, (0, 0.12 + 0.155 * k, 0.0), (0.38, 0.165, 0.12), 3.6, back)
    M.pillow(hide, (0, 0.82, -0.02), (0.27, 0.17, 0.11), 3.0, back)
    M.pillow("walnut", (0, 0.40, 0.065), (0.50, 0.86, 0.09), 4.0, back)
    for s in (-1, 1):
        M.tube("copper", [back((s * 0.07, 0.72, 0.03)), back((s * 0.07, 0.86, 0.0))], 0.009, 8)
        M.tube("black", [back((s * 0.10, 0.70, -0.06)), back((s * 0.09, 0.40, -0.075)), back((s * 0.10, 0.10, -0.075))], 0.014, 6)
    M.lathe("gunmetal", (x, 0, z), [(FLOOR, 0.22), (FLOOR + 0.03, 0.21), (FLOOR + 0.05, 0.08), (-0.10, 0.07), (-0.04, 0.17)], "y", 24)


for s in (-1, 1):
    seat(s * SX, SZ)
    x = s * SX
    f = frame((x, -0.30, -5.22), (0.28, 0, 0))
    M.box("black", (-0.30, -0.03, -0.30), (0.30, 0.03, 0.28), 0.01, f)     # sloping footrest
    for k in range(5):
        M.box("copper", (-0.26, 0.03, -0.2 + 0.1 * k), (0.26, 0.036, -0.19 + 0.1 * k), 0.002, f)
    # side console with the outboard grip
    M.pillow("tan", (s * 1.42, 0.03, -4.72), (0.42, 1.02, 1.55), 6.0, seg=(12, 24))
    M.box("walnut", (s * 1.28, 0.535, -5.35), (s * 1.55, 0.548, -4.15), 0.004)
    for k in range(4):
        M.box("black", (s * 1.40 - 0.03, 0.548, -5.2 + 0.09 * k), (s * 1.40 + 0.03, 0.558, -5.15 + 0.09 * k), 0.003)
# centre console: both inboard grips, trim wheel, switches
M.pillow("tan", (0, 0.02, -4.95), (0.62, 1.04, 1.95), 6.0, seg=(12, 28))
M.box("walnut", (-0.25, 0.535, -5.72), (0.25, 0.549, -4.2), 0.004)
for x, throttle in ((-SX - 0.85 + 0.0, True), (-SX + 0.85, False), (SX - 0.85, True), (SX + 0.85, False)):
    y0, z = 0.548, SZ + (0.0 if throttle else 0.03)
    M.lathe("copper", (x, y0, z), [(0, 0.045), (0.012, 0.043), (0.018, 0.02)], "y", 20)
    M.tube("black", [(x, y0, z), (x, y0 + 0.10, z)], 0.013, 10)
    if throttle:
        M.pillow("tan", (x, y0 + 0.13, z), (0.095, 0.06, 0.075), 3.0)
    else:
        M.pillow("tan", (x, y0 + 0.15, z), (0.05, 0.15, 0.06), 2.6)
M.tube("copper", [(-0.05, 0.56, -5.2), (0.05, 0.56, -5.2)], 0.05, 20)
for k in range(8):
    M.box("black", (-0.17 + (k % 4) * 0.095, 0.549, -5.52 + (k // 4) * 0.09), (-0.12 + (k % 4) * 0.095, 0.56, -5.47 + (k // 4) * 0.09), 0.003)

# -- saloon, port: a day berth under the window, and a lounge chair
M.box("walnut", (-1.80, FLOOR, -2.95), (-1.02, -0.13, -0.85), 0.012)
M.box("copper", (-1.80, -0.135, -2.955), (-1.012, -0.12, -0.845), 0.003)
for k in range(3):
    M.box("walnut", (-1.02, FLOOR + 0.06, -2.88 + 0.69 * k), (-1.005, -0.19, -2.25 + 0.69 * k), 0.006)
    M.tube("copper", [(-1.0, -0.23, -2.64 + 0.69 * k), (-1.0, -0.23, -2.49 + 0.69 * k)], 0.007, 8)
M.pillow("linen", (-1.40, -0.02, -1.90), (0.80, 0.24, 2.08), 7.0, seg=(12, 32))
for k in range(3):
    M.pillow("tan", (-1.74, 0.22, -2.55 + 0.65 * k), (0.17, 0.36, 0.64), 4.5, frame((0, 0, 0)))
M.pillow("linen", (-1.42, 0.13, -2.68), (0.60, 0.15, 0.36), 2.8, None)
M.pillow("wool", (-1.38, 0.20, -2.42), (0.40, 0.36, 0.13), 2.8, None)
M.pillow("wool", (-1.40, 0.095, -1.12), (0.82, 0.05, 0.46), 7.0)
M.tube("copper", [(-1.86, 0.48, -2.98), (-1.70, 0.52, -2.96), (-1.62, 0.50, -2.92)], 0.008, 8)
M.lathe("copper", (-1.60, 0.455, -2.91), [(0, 0.045), (0.05, 0.02), (0.055, 0.0)], "y", 16)
M.pillow("amber", (-1.60, 0.455, -2.91), (0.07, 0.02, 0.07), 2.0, seg=(6, 12))
seat(-1.28, 0.22, -PI / 2 - 0.35, "wool", "tan")
M.lathe("copper", (-1.62, 0, -0.52), [(FLOOR, 0.13), (FLOOR + 0.012, 0.13), (FLOOR + 0.02, 0.018), (0.02, 0.014)], "y", 24)
M.lathe("walnut", (-1.62, 0, -0.52), [(0.02, 0.0), (0.02, 0.19), (0.04, 0.20), (0.045, 0.195), (0.045, 0.0)], "y", 32)
M.lathe("white", (-1.60, 0.045, -0.50), [(0, 0.03), (0.07, 0.036), (0.07, 0.03), (0.02, 0.026)], "y", 18)
# -- saloon, starboard: galley
M.box("walnut", (1.13, FLOOR + 0.07, -3.0), (1.85, 0.33, -1.15), 0.01)
M.box("black", (1.20, FLOOR, -2.98), (1.85, FLOOR + 0.07, -1.17), 0.004)
M.box("stone", (1.09, 0.33, -3.05), (1.92, 0.365, -1.11), 0.008)
for k in range(4):
    z0 = -2.98 + 0.4575 * k
    M.box("walnut", (1.115, FLOOR + 0.09, z0 + 0.005), (1.132, 0.31, z0 + 0.4525), 0.006)
    M.tube("copper", [(1.10, 0.25, z0 + 0.13), (1.10, 0.25, z0 + 0.33)], 0.007, 8)
M.lathe("steel", (1.45, 0.367, -1.55), [(0, 0.175), (0.004, 0.17), (0.004, 0.16), (-0.002, 0.15), (-0.002, 0.0)], "y", 32)
M.tube("copper", [(1.68, 0.36, -1.55), (1.68, 0.60, -1.55), (1.63, 0.66, -1.55), (1.55, 0.66, -1.55), (1.51, 0.60, -1.55)], 0.011, 10)
M.box("black", (1.42, 0.366, -2.32), (1.74, 0.372, -1.86), 0.002)          # hob
for z in (-2.21, -1.98):
    M.lathe("copper", (1.58, 0.372, z), [(0, 0.085), (0.001, 0.085), (0.001, 0.078)], "y", 28)
M.box("steel", (1.45, 0.366, -2.92), (1.74, 0.70, -2.62), 0.02)            # espresso machine
M.box("black", (1.44, 0.42, -2.88), (1.46, 0.60, -2.66), 0.008)
M.tube("copper", [(1.47, 0.60, -2.77), (1.38, 0.59, -2.77)], 0.02, 12)
M.lathe("white", (1.40, 0.366, -2.77), [(0, 0.025), (0.055, 0.032), (0.055, 0.026), (0.01, 0.02)], "y", 16)
M.tube("copper", [(1.88, 1.17, -2.95), (1.88, 1.17, -1.2)], 0.008, 8)
# -- saloon, starboard: writing desk and wardrobe
M.pillow("walnut", (1.42, 0.24, -0.42), (0.86, 0.045, 1.24), 9.0, seg=(8, 40))
M.box("copper", (1.60, FLOOR, -0.5), (1.66, 0.22, -0.34), 0.008)
M.box("copper", (1.25, FLOOR, -0.56), (1.85, FLOOR + 0.012, -0.28), 0.005)
M.lathe("copper", (1.70, 0.262, -0.86), [(0, 0.06), (0.012, 0.058), (0.016, 0.009), (0.26, 0.007)], "y", 20)
M.lathe("amber", (1.70, 0.50, -0.86), [(0, 0.08), (0.10, 0.05), (0.10, 0.0)], "y", 24)
M.box("tan", (1.28, 0.264, -0.62), (1.54, 0.272, -0.22), 0.003)            # writing pad and a bound logbook
M.box("wool", (1.58, 0.264, -0.12), (1.74, 0.295, 0.10), 0.005)
M.lathe("copper", (0.98, 0, -0.40), [(FLOOR, 0.17), (FLOOR + 0.015, 0.17), (FLOOR + 0.025, 0.02), (-0.08, 0.02)], "y", 24)
M.pillow("tan", (0.98, -0.04, -0.40), (0.38, 0.13, 0.38), 3.0)
M.box("walnut", (1.20, FLOOR, 0.32), (1.86, 1.45, 0.94), 0.012)
for z0, z1 in ((0.34, 0.625), (0.635, 0.92)):
    M.box("walnut", (1.185, FLOOR + 0.05, z0), (1.202, 1.42, z1), 0.006)
for z in (0.60, 0.66):
    M.tube("copper", [(1.17, 0.30, z), (1.17, 0.62, z)], 0.007, 8)
# -- corridor: hatch lobby to port, washroom to starboard
PX, WX = -0.55, 0.55
WALLS = []        # (z0, z1, y0, y1) pieces of a wall round its door
for x0, x1, z0, z1, mat_in, mat_out in ((PX - 0.05, PX + 0.05, 1.05, 1.95, "white", "cream"), (WX - 0.04, WX + 0.04, 1.05, 1.95, "white", "cream")):
    face = x1 if x0 < 0 else x0
    for a, b, y0, y1 in ((0.95, z0, FLOOR, 1.86), (z1, 2.95, FLOOR, 1.86), (z0, z1, 1.5, 1.86)):
        M.box("white", (x0, y0, a), (x1, y1, b), 0.0)
        s = 1 if x0 < 0 else -1
        rows = ((FLOOR, 0.36, "tan"), (0.37, 1.34, "cream"), (1.35, 1.80, "walnut")) if y0 == FLOOR else ((1.53, 1.80, "walnut"),)
        for r0, r1, mat in rows:
            ga = 0.045 if a == z1 else 0.01
            gb = 0.045 if b == z0 else 0.01
            M.box(mat, (face, r0 + 0.01, a + ga), (face + s * 0.014, r1, b - gb), 0.005)
    for z in (z0, z1):
        M.box("copper", (x0 - 0.012, FLOOR, z - 0.012), (x1 + 0.012, 1.5, z + 0.012), 0.004)
    M.box("copper", (x0 - 0.012, 1.488, z0), (x1 + 0.012, 1.512, z1), 0.004)
# airlock chamber
M.box("white", (-1.97, FLOOR, 0.97), (-1.87, 1.62, 1.0), 0.0)
M.box("white", (-1.95, FLOOR, 2.0), (-1.87, 1.62, 2.93), 0.0)
M.box("white", (-1.95, 1.5, 1.0), (-1.87, 1.62, 2.0), 0.0)
M.box("white", (-1.93, 1.62, 0.97), (-0.6, 1.66, 2.93), 0.0)
M.box("white", (-1.95, FLOOR, 0.97), (-0.6, 1.62, 1.0), 0.0)
M.box("white", (-1.95, FLOOR, 2.86), (-0.6, 1.62, 2.90), 0.0)
M.box("rubber", (-1.97, FLOOR - 0.03, 0.97), (-0.5, FLOOR, 2.93), 0.0)
for k in range(9):
    M.box("steel", (-1.84, FLOOR, 1.12 + 0.2 * k), (-0.62, FLOOR + 0.006, 1.15 + 0.2 * k), 0.002)
M.box("strip", (-1.6, 1.60, 1.88), (-0.85, 1.625, 1.98), 0.004)
M.box("red", (-1.868, FLOOR, 0.99), (-1.86, 1.5, 1.012), 0.001)
M.box("red", (-1.868, FLOOR, 1.988), (-1.86, 1.5, 2.01), 0.001)
for z0 in (2.12, 2.48):      # suit lockers' ribbed doors on the outer wall
    M.box("teal", (-1.87, FLOOR + 0.10, z0), (-1.845, 1.45, z0 + 0.33), 0.008)
    M.tube("copper", [(-1.835, 0.3, z0 + 0.28), (-1.835, 0.6, z0 + 0.28)], 0.008, 8)
M.tube("copper", [(-1.4, 0.55, 2.86), (-1.4, 0.58, 2.79), (-0.85, 0.58, 2.79), (-0.85, 0.55, 2.86)], 0.014, 8)
# washroom
M.pillow("white", (1.52, -0.28, 2.52), (0.56, 0.44, 0.40), 3.5)
M.pillow("walnut", (1.50, -0.05, 2.52), (0.54, 0.05, 0.40), 3.5)
M.box("walnut", (1.32, 0.05, 1.86), (1.98, 0.28, 2.22), 0.01)
M.pillow("stone", (1.56, 0.33, 2.04), (0.40, 0.13, 0.32), 3.0)
M.tube("copper", [(1.80, 0.28, 2.04), (1.80, 0.52, 2.04), (1.66, 0.52, 2.04)], 0.01, 8)
M.box("lens", (1.905, 0.60, 1.80), (1.93, 1.20, 2.28), 0.004)
M.lathe("copper", (1.25, 1.56, 1.35), [(0, 0.13), (0.015, 0.13), (0.03, 0.02), (0.25, 0.015)], "y", 24)
M.box("strip", (0.9, 1.72, 1.9), (1.3, 1.76, 2.0), 0.004)
M.box("stone", (0.62, FLOOR, 0.98), (1.85, FLOOR + 0.012, 1.78), 0.004)
# -- technical bay
M.box("gunmetal", (-1.75, FLOOR, 3.1), (-1.12, 1.25, 4.55), 0.012)
for k in range(4):
    z0 = 3.13 + 0.355 * k
    for y0, y1 in ((FLOOR + 0.05, -0.02), (0.0, 0.40), (0.42, 0.82), (0.84, 1.21)):
        M.box("black", (-1.12, y0, z0), (-1.105, y1, z0 + 0.335), 0.006)
        M.box("steel", (-1.108, y0 + 0.05, z0 + 0.04), (-1.09, y0 + 0.07, z0 + 0.295), 0.003)
        M.box("green_light" if (k * 7 + int(y0 * 10)) % 5 else "amber", (-1.106, y1 - 0.05, z0 + 0.27), (-1.10, y1 - 0.035, z0 + 0.30), 0.001)
M.box("gunmetal", (1.15, FLOOR, 3.35), (1.75, 0.10, 4.55), 0.012)
for z in (3.62, 3.98, 4.34):
    M.tube("white", [(1.44, 0.12, z), (1.44, 0.17, z), (1.44, 0.80, z), (1.44, 0.88, z)], [0.09, 0.155, 0.155, 0.07], 24)
    M.tube("copper", [(1.44, 0.24, z), (1.44, 0.27, z)], 0.160, 24)
    M.tube("copper", [(1.44, 0.70, z), (1.44, 0.73, z)], 0.160, 24)
    M.tube("steel", [(1.44, 0.86, z), (1.44, 1.02, z), (1.52, 1.10, z), (1.68, 1.10, z)], 0.022, 10)
M.tube("steel", [(1.66, 1.10, 3.1), (1.66, 1.10, 4.7)], 0.03, 12)
for x, y, mat, rr in ((-0.95, 1.44, "copper", 0.03), (-0.86, 1.50, "steel", 0.022), (0.95, 1.44, "steel", 0.03), (0.86, 1.50, "copper", 0.022)):
    M.tube(mat, [(x, y, 3.05), (x, y, 4.70)], rr, 10)
    for z in (3.4, 4.0, 4.5):
        M.box("black", (x - 0.04, y - 0.02, z), (x + 0.04, y + 0.05, z + 0.03), 0.004)
M.lathe("steel", (0, 0.50, STERN), [(0.0, 0.62), (-0.05, 0.62), (-0.06, 0.56), (-0.03, 0.54), (-0.05, 0.50), (-0.05, 0.0)][::-1], "z", 40)
for k in range(12):
    a = TAU * k / 12
    M.tube("gunmetal", [(0.59 * math.cos(a), 0.5 + 0.59 * math.sin(a), STERN - 0.055), (0.59 * math.cos(a), 0.5 + 0.59 * math.sin(a), STERN - 0.075)], 0.02, 6)
M.tube("red", [(0.42, 1.30, STERN - 0.02), (0.42, 1.30, STERN - 0.05)], 0.05, 16)

# ===================================================================================================== walking shape
solid = S.solid
solid("Floor", (-1.9, FLOOR - 0.12, -6.1), (1.9, FLOOR, 4.8))
solid("Ceiling", (-1.6, 1.80, -3.2), (1.6, 1.90, 4.8))
for s in (-1, 1):
    solid("Side", (s * 1.80, FLOOR, -3.2), (s * 1.90, 1.85, 0.95))
    solid("SideAft", (s * 1.72, FLOOR, 2.95), (s * 1.82, 1.85, 4.75))
    solid("SideCockpit", (s * 1.62, FLOOR, -6.1), (s * 1.72, 1.2, -3.2))
    solid("CanopyRail", (s * 1.35, 1.2, -5.2), (s * 1.62, 1.75, -3.2))
    solid("BulkFwd", (s * 0.55, FLOOR, BULK_FWD - 0.06), (s * 1.85, 1.85, BULK_FWD + 0.06))
    solid("BulkAft", (s * 0.45, FLOOR, BULK_AFT - 0.06), (s * 1.85, 1.85, BULK_AFT + 0.06))
    solid("LobbyWall", (s * 0.51, FLOOR, 0.93), (s * 1.9, 1.85, 0.98))
    solid("SeatBase", (s * SX - 0.27, FLOOR, SZ - 0.30), (s * SX + 0.27, 0.12, SZ + 0.30))
    solid("SeatBack", (s * SX - 0.27, 0.12, SZ + 0.24), (s * SX + 0.27, 1.05, SZ + 0.42))
    solid("SideConsole", (s * 1.24, FLOOR, -5.5), (s * 1.62, 0.55, -4.0))
solid("CanopyTop", (-1.35, 1.75, -5.0), (1.35, 1.85, -3.2))
solid("BulkFwdHead", (-0.55, 1.5, BULK_FWD - 0.06), (0.55, 1.85, BULK_FWD + 0.06))
solid("BulkAftHead", (-0.45, 1.5, BULK_AFT - 0.06), (0.45, 1.85, BULK_AFT + 0.06))
solid("Dash", (-1.6, FLOOR, -6.2), (1.6, 0.64, -5.72))
solid("CentreConsole", (-0.30, FLOOR, -5.8), (0.30, 0.55, -4.05))
solid("Stern", (-1.8, FLOOR, 4.66), (1.8, 1.85, 4.80))
solid("Berth", (-1.85, FLOOR, -2.95), (-1.0, 0.10, -0.85))
solid("Chair", (-1.62, FLOOR, -0.12), (-0.98, 0.15, 0.55))
solid("SideTable", (-1.80, FLOOR, -0.70), (-1.44, 0.04, -0.36))
solid("Galley", (1.09, FLOOR, -3.1), (1.85, 0.36, -1.12))
solid("Desk", (1.0, 0.20, -1.03), (1.85, 0.26, 0.2))
solid("Stool", (0.82, FLOOR, -0.56), (1.14, 0.02, -0.24))
solid("Wardrobe", (1.18, FLOOR, 0.32), (1.85, 1.45, 0.94))
for x0, x1, z0, z1 in ((PX - 0.05, PX + 0.05, 1.05, 1.95), (WX - 0.04, WX + 0.04, 1.05, 1.95)):
    solid("Partition", (x0, FLOOR, 0.95), (x1, 1.85, z0))
    solid("Partition", (x0, FLOOR, z1), (x1, 1.85, 2.95))
    solid("PartitionHead", (x0, 1.5, z0), (x1, 1.85, z1))
solid("LockOuterFwd", (-1.97, FLOOR, 0.95), (-1.87, 1.70, 1.0))
solid("LockOuterAft", (-1.97, FLOOR, 2.0), (-1.87, 1.70, 2.95))
solid("LockOuterHead", (-1.97, 1.5, 1.0), (-1.87, 1.70, 2.0))
solid("LockCeiling", (-1.97, 1.62, 0.95), (-0.55, 1.72, 2.95))
solid("LockSill", (-2.42, FLOOR - 0.10, 1.0), (-1.87, FLOOR, 2.0))
solid("WashSide", (1.80, FLOOR, 0.95), (1.90, 1.85, 2.95))
solid("Basin", (1.32, 0.05, 1.86), (1.85, 0.40, 2.22))
solid("Toilet", (1.24, FLOOR, 2.32), (1.80, -0.03, 2.72))
solid("Rack", (-1.75, FLOOR, 3.1), (-1.09, 1.25, 4.55))
solid("AirPlant", (1.15, FLOOR, 3.35), (1.75, 0.95, 4.55))
M.box("gunmetal", (-2.36, FLOOR - 0.06, 1.0), (-1.87, FLOOR, 2.0), 0.006)     # the visible sill in the hatch reveal

# ===================================================================================================== nodes
for name, lo, hi in (("Fuselage", (-2.40, -1.50, -6.0), (2.40, 2.40, 0.6)), ("FuselageAft", (-2.40, -1.50, 0.6), (2.40, 2.40, 4.8)),
                     ("Bow", (-1.6, -1.35, -8.0), (1.6, 1.3, -6.0)), ("NoseTip", (-0.95, -0.75, -9.5), (0.95, 0.4, -8.0)),
                     ("Stern", (-1.7, -0.9, 4.8), (1.7, 1.95, 7.4)), ("Nozzle", (-1.0, -0.5, 7.4), (1.0, 1.4, 9.75)),
                     ("WingPort", (-4.6, 0.05, 4.4), (-1.7, 1.15, 7.2)), ("WingStarboard", (1.7, 0.05, 4.4), (4.6, 1.15, 7.2)),
                     ("HoopPort", (-4.9, -0.4, 4.85), (-4.1, 2.4, 7.6)), ("HoopStarboard", (4.1, -0.4, 4.85), (4.9, 2.4, 7.6)),
                     ("HoopTop", (-3.8, 2.4, 6.6), (3.8, 3.6, 8.7)), ("HoopFoot", (-3.8, -1.6, 5.9), (3.8, -0.4, 7.7))):
    S.hull_shape(name + "Shape", lo, hi)

QUARTER = (0.0, PI / 2, 0.0)
S.node("PilotSeat", "Node3D", ".", "seat", ("Ship",), position=(-SX, 0.25, SZ), EyeOffset=(0.0, 0.85, 0.15), ExitOffset=(0.60, -0.75, 0.98), Role=0)
S.node("CoPilotSeat", "Node3D", ".", "seat", ("Ship",), position=(SX, 0.25, SZ), EyeOffset=(0.0, 0.85, 0.15), ExitOffset=(-0.60, -0.75, 0.98), Role=1, Prompt='"Sit in co-pilot seat"')
for name, x, page in (("MfdRadar", -1.02, 1), ("MfdSystems", -0.52, 0), ("MfdNav", 0.52, 3), ("MfdPower", 1.02, 4)):
    k = x / 1.52
    S.node(name, "Node3D", ".", "mfd", ("Ship",), position=(x, 0.388, dash_line(k)[1] + 0.118), rotation=(-0.34, -0.84 * k / 1.52, 0.0), Page=page, SizeM=(0.40, 0.30))
S.node("MfdTechnical", "Node3D", ".", "mfd", ("Ship",), position=(-0.78, 1.0, BULK_AFT + 0.075), rotation=(0.0, 0.0, 0.0), Page=2, SizeM=(0.42, 0.32))
for name, pos, rot, title, slots in (
        ("CockpitPanel", (-0.88, 0.75, BULK_FWD - 0.09), (0.0, PI, 0.0), "Avionics access", ["sensors", "capacitor", "hardpoint_nose", "weapon_nose"]),
        ("SaloonPanel", (0.88, 0.1, 0.91), (0.0, PI, 0.0), "Under-floor access", ["shield", "cargo"]),
        ("DrivePanel", (-0.9, 0.95, STERN - 0.03), (0.0, PI, 0.0), "Drive access", ["reactor", "main_engine", "long_range_drive", "decoy_dispenser"]),
        ("SupportPanel", (0.95, 0.95, STERN - 0.03), (0.0, PI, 0.0), "Life support and radiators", ["rcs", "radiator_port", "radiator_starboard", "life_support"])):
    S.node(name, "Node3D", ".", "repair", ("Ship",), position=pos, rotation=rot, Title=f'"{title}"', Slots="PackedStringArray({})".format(", ".join(f'"{q}"' for q in slots)))
S.node("CabinBreaches", "Node3D", ".", "breaches", ("Ship",))
S.node("CabinFires", "Node3D", ".", "fires", ("Ship", "Extinguisher"), Extinguisher='NodePath("../ExtinguisherStation")')
S.node("Airlock", "Node3D", ".", "airlock", ("Ship",), position=(-1.80, 0.6, 2.06), OuterOffset=(-3.6, 0.45, 1.5), InnerStandPoint=(-1.2, FLOOR, 1.5), AirlockId='"port_airlock"',
       Prompt='"Open the outer hatch"', OpeningCenter=(-1.93, 0.5, 1.5), OpeningNormal=(-1.0, 0.0, 0.0), OpeningSize=(1.0, 2.0))
S.node("AirlockPanel", "Node3D", ".", "airlock_panel", ("Ship",), position=(-1.2, 0.9, 2.83), rotation=(0.0, PI, 0.0), AirlockId='"port_airlock"')
S.node("AirlockPanelInside", "Node3D", ".", "airlock_panel", ("Ship",), position=(PX + 0.085, 0.9, 2.45), rotation=QUARTER, AirlockId='"port_airlock"')
for name, pos, rot, size, axis, pressure in (
        ("CockpitDoor", (0, 0.48, BULK_FWD), None, (1.1, 1.95, 0.05), (1.0, 0.0, 0.0), "cockpit_door"), ("TechnicalDoor", (0, 0.48, BULK_AFT), None, (0.9, 1.95, 0.05), (1.0, 0.0, 0.0), "technical_door"),
        ("AirlockInnerDoor", (PX, 0.48, 1.5), QUARTER, (0.9, 1.95, 0.05), (-1.0, 0.0, 0.0), "airlock_inner"), ("WashroomDoor", (WX, 0.48, 1.5), QUARTER, (0.9, 1.95, 0.04), (-1.0, 0.0, 0.0), None)):
    extra = {"rotation": rot} if rot else {}
    if pressure:
        extra["PressureDoorId"] = f'"{pressure}"'
    S.node(name, "Node3D", ".", "door", ("Grid", "Ship") if pressure else ("Grid",), position=pos, Grid='NodePath("../Hull")', Size=size, SlideAxis=axis, **extra)
S.light("CockpitLight", (0, 1.45, -3.7), 3.8, 0.7)
S.light("SaloonLight", (0, 1.45, -1.9), 4.6, 1.3)
S.light("SaloonLightAft", (0, 1.45, 0.0), 4.0, 1.1)
S.light("CorridorLight", (0, 1.55, 1.95), 2.8, 0.9)
S.light("AirlockLight", (-1.2, 1.4, 1.95), 2.6, 1.0)
S.light("WashroomLight", (1.1, 1.5, 1.95), 2.4, 0.9)
S.light("TechnicalLight", (0, 1.45, 3.8), 3.8, 1.2)
S.lamp("BerthLamp", (-1.52, 0.42, -2.85), 1.3, 0.5)
S.lamp("DeskLamp", (1.60, 0.56, -0.86), 1.4, 0.6)
S.lamp("DashGlow", (0, 0.25, -5.35), 1.8, 0.25)
S.probe("SaloonProbe", (-1.9, -0.5, -3.14), (1.9, 1.9, 0.93))
S.probe("CockpitProbe", (-1.7, -0.5, -7.0), (1.7, 2.0, -3.26))


def decal(name, texture, centre, normal, right, size, depth=0.25):
    """Livery that follows the hull's curve. size = width, height; right = reading direction."""
    down = cross(right, normal)
    m = (right, normal, down)
    t = "Transform3D({}, {})".format(", ".join(f"{m[c][r]:.5g}" for r in range(3) for c in range(3)), ", ".join(f"{v:.4g}" for v in centre))
    S.node(name, "Decal", "Fittings", transform=t, size=(size[0], depth, size[1]), texture_albedo=f'ExtResource("{texture}")', modulate="Color(0.62, 0.5, 0.44, 1)", upper_fade=0.0001, lower_fade=0.0001)


for side in (1, -1):
    n = "Starboard" if side > 0 else "Port"
    right = (0, 0, -side)
    decal(f"Logo{n}", "logo", (side * 2.02, 0.32, -4.55), (side, 0, 0), right, (0.62, 0.62), 0.5)
    decal(f"Wordmark{n}", "wordmark", (side * 2.42, -0.10, -1.55), (side, 0, 0), right, (2.0, 2.0 * 280 / 1012), 0.5)
decal("LogoSaloon", "logo", (0, 1.67, BULK_AFT - 0.06), (0, 0, -1), (-1, 0, 0), (0.24, 0.24), 0.1)
for side in (1, -1):
    S.label("Registry" + ("Starboard" if side > 0 else "Port"), "SOLENNE   HAL-2217", (side * (HULL.x_at(3.6, 0.78) + 0.012), 0.78, 3.9), (0.0, side * (PI / 2 - 0.12), 0.0), 0.11)

# ---- the extinguisher is its own mesh: the crew take it off the wall
red = S.sub("StandardMaterial3D", {"albedo_color": "Color(0.62, 0.045, 0.035, 1)", "roughness": 0.4})
S.node("Extinguisher", "MeshInstance3D", "Fittings", position=(0.36, -0.22, BULK_AFT - 0.16), mesh='SubResource("{}")'.format(
    S.sub("CylinderMesh", {"material": f'SubResource("{red}")', "top_radius": 0.055, "bottom_radius": 0.06, "height": 0.42, "radial_segments": 20})))
S.node("ExtinguisherStation", "Node3D", ".", "extinguisher", ("Ship", "Mesh"), position=(0.36, -0.22, BULK_AFT - 0.16), Mesh='NodePath("../Fittings/Extinguisher")')

# ===================================================================================================== checks
zones = json.load(open(f"Data/Ships/{ID}.json"))["cabin"]["zones"]
check_clear(M, zones)
for (group, mat), fs in M.faces.items():                       # nothing from the cabin may come through the shell
    for pts, _ in fs if group == "interior" else ():
        for q in pts:
            assert HULL.contains(q, 0.005) or DOOR[0] - 0.05 < q[2] < DOOR[1] + 0.05, f"{mat} pokes out at {[round(c, 2) for c in q]}"
for z in [q / 10 for q in range(-32, 48)]:                     # linings stay inside the hull
    for k in range(0, 360, 5):
        assert HULL.contains(LINER.at(z, math.radians(k)), 0.06) or not (BULK_FWD <= z <= STERN), f"lining through the hull at z {z}, {k} deg"
for z in (2.0, 2.6, 3.09):                                     # the open hatch slides aft inside the shell
    for y in (-0.55, 1.55):
        assert HULL.contains((-1.96, y, z), 0.02), f"open hatch pokes out at z {z}, y {y}"
S.write("Scenes/Ships/Solenne.tscn", M, FOLDER, (0, FLOOR, -0.6))
