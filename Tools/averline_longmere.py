#!/usr/bin/env python3
"""Generates Scenes/Ships/Longmere.tscn and its meshes: Averline's long-range explorer, the Solenne's larger sister.

Run from the repo root: python3 Tools/averline_longmere.py ; then godot-mono --headless --path . --import
Ship frame: +X starboard, +Y up, -Z forward, floor top at y = -0.5; data in Data/Ships/averline_longmere.json.
Fore to aft: bridge, survey laboratory, crew quarters, saloon, equipment lobby with the airlock, engineering.
"""
import json
import math

from averline_common import PI, TAU, Body, Coach, Meshes, Scene, check_clear, curve, frame

ID, FOLDER, FLOOR = "averline_longmere", "Assets/Models/averline_longmere", -0.5
M, S = Meshes(), Scene("Longmere", ID)

HULL = Body(half_w=curve((-17.2, 0.30), (-16.6, 0.85), (-15.2, 1.50), (-13.2, 2.15), (-10.5, 2.75), (-7, 3.10), (0, 3.22), (6, 3.18), (9.5, 2.80), (12.5, 2.08), (15, 1.28), (16.4, 0.95)),
            top=curve((-17.2, 0.05), (-16.6, 0.32), (-15.2, 0.72), (-13.4, 1.38), (-11.8, 2.0), (-10, 2.42), (-7.5, 2.70), (0, 2.82), (6, 2.72), (9.5, 2.40), (12.5, 1.98), (16.4, 1.45)),
            bottom=curve((-17.2, -0.42), (-16.6, -0.65), (-15.2, -0.95), (-13, -1.25), (-10, -1.50), (-6, -1.60), (6, -1.60), (9.5, -1.42), (12.5, -0.98), (16.4, -0.45)),
            waist=curve((-17.2, -0.18), (-13, 0.10), (-8, 0.42), (6, 0.48), (16.4, 0.50)),
            n=curve((-17.2, 2.0), (-10, 2.35), (0, 2.6), (8, 2.45), (16.4, 2.0)))
SHEER = curve((-17.2, -0.24), (-13, -0.48), (-7, -0.66), (6, -0.70), (10, -0.46), (13, -0.06), (16.4, 0.20))
ARC = curve((-16.5, 0.10), (-15.5, 0.62), (-13.6, 1.0), (-11.5, 1.20), (-8.6, 1.04), (-4, 0.62), (4, 0.36), (16.4, 0.14))
LINER = Body(half_w=curve((-8.6, 2.66), (0, 2.85), (6, 2.80), (8.2, 2.62), (11.9, 1.95)), top=curve((-8.6, 2.10), (0, 2.18), (8.2, 2.12), (11.9, 1.74)),
             bottom=curve((-8.6, -1.15), (8.2, -1.15), (11.9, -0.82)), waist=lambda z: 0.50, n=2.8)
NOSE, TAIL, CANOPY = -16.6, 16.4, (-15.5, -8.6)
LAB, BUNKS, SALOON, LOBBY, ENG, STERN = -8.6, -4.65, 1.05, 5.75, 8.15, 11.88     # bulkheads
DOOR, WY = (5.95, 7.05, -0.55, 1.55), (0.55, 1.18)
W_LAB, W_FWD, W_MID, W_LONG = (-7.9, -5.6), (-3.9, -2.6), (-1.1, 0.2), (1.8, 4.9)
C = Coach(M, S, HULL, LINER, SHEER, ARC, NOSE, TAIL, CANOPY, {1: [W_LAB, W_FWD, W_LONG], -1: [W_LAB, W_FWD, W_MID, W_LONG]}, WY, DOOR, FLOOR)

# ------------------------------------------------------------------------------------------------------ the outside
C.shell([NOSE, -15.5, -13.6, -11.2, LAB, *W_LAB, *W_FWD, *W_MID, *W_LONG, *DOOR[:2], 8.4, 10.2, 12.2, 14.4, TAIL], aft=8.4)
C.canopy(-12.4)
C.brightwork()
C.headlamps(-16.4, -14.9, 0.0)
C.grille(8.75, 8, 1.25, 1.75)
C.service_hatches(((-11.0, -10.3, -0.35, 0.10), (-14.4, -13.8, -0.25, 0.05), (12.6, 13.5, 1.15, 1.45), (7.35, 7.95, -0.30, 0.20), (-9.7, -9.1, -0.40, 0.05)))
C.nose_lens()
C.surrounds(door_x=-2.53)
C.nozzle((0, 0.5, 0), TAIL, HULL.half_w(TAIL))

# the hoop, its fins and the two drive pods it carries
RX, RY, RC, POD = 6.6, 3.62, 2.12, 2.12
C.paint_hoop(C.hoop(RX, RY, RC, 11.6, (2.5, 1.1), (3.5, 2.2, 2.1), (0.42, 0.24)))
for fin in ((C.blade((2.6, 0.15, 7.4, 13.0), (RX - 0.55, POD, 10.3, 13.4), 0.62, 0.30, (0, 1), 0.12), -1, "teal"),
            (C.blade((-2.6, 0.15, 7.4, 13.0), (-RX + 0.55, POD, 10.3, 13.4), 0.62, 0.30, (0, 1), 0.12), 1, "teal"),
            (C.blade((0, 1.55, 9.6, 15.4), (0, RC + RY - 0.05, 13.1, 15.1), 0.46, 0.18, (1, 0)), 1, "pearl"),
            (C.blade((0, -0.55, 10.2, 14.0), (0, RC - RY + 0.05, 11.7, 13.6), 0.38, 0.18, (1, 0)), -1, "pearl")):
    C.paint_fin(*fin)
R_POD = curve((8.5, 0.10), (8.8, 0.36), (9.6, 0.66), (11.2, 0.86), (12.8, 0.88), (14.6, 0.76), (16.0, 0.62))
for s in (-1, 1):
    def pod(z, t, s=s):
        return (s * RX + R_POD(z) * math.cos(t), POD + R_POD(z) * math.sin(t), z)
    M.panel("void", pod, 8.7, 15.98, 0, TAU, 24, 32, gap=0, depth=0, lift=-0.022)
    for a, b in ((8.8, 10.4), (10.4, 12.6), (12.6, 14.6), (14.6, 16.0)):
        M.panel("pearl", pod, a, b, 0, PI / 2, 7, 8, depth=0.025)
        M.panel("pearl", pod, a, b, PI / 2, PI, 7, 8, depth=0.025)
        M.panel("teal", pod, a, b, PI, TAU, 7, 14, depth=0.025)
    for t in (0, PI):
        M.panel("copper", pod, 8.8, 16.0, t - 0.025, t + 0.025, 40, 1, gap=0, depth=0.012, lift=0.008)
    M.pillow("lens", (s * RX, POD, 8.82), (0.70, 0.70, 0.62), 2.0, seg=(12, 24))
    C.nozzle((s * RX, POD, 0), 16.0, 0.62)
    for k in range(5):
        z = 11.0 + 0.2 * k
        t = PI / 2 - s * 0.75
        M.panel("gunmetal", pod, z, z + 0.10, t - 0.28, t + 0.28, 1, 5, gap=0, depth=0.03, lift=0.028)
    M.pillow("red_light" if s < 0 else "green_light", (s * (RX + 0.87), POD, 11.9), (0.09, 0.10, 0.42), 2.4)

# ---- the survey suite
Y_BLISTER = HULL.top(-4.6) - 0.10
M.pillow("gunmetal", (0, Y_BLISTER + 0.02, -4.6), (1.72, 0.40, 4.70), 2.4, seg=(8, 36))
M.pillow("copper", (0, Y_BLISTER + 0.06, -4.6), (1.60, 0.42, 4.54), 2.4, seg=(8, 36))
M.pillow("lens", (0, Y_BLISTER + 0.05, -4.6), (1.46, 1.16, 4.36), 2.2, seg=(18, 44))
M.pillow("pearl", (0, RC + RY + 0.26, 14.0), (1.10, 0.72, 2.9), 2.2, seg=(16, 32))        # long-wave radome on the hoop's crown
M.pillow("copper", (0, RC + RY + 0.20, 14.0), (1.13, 0.10, 2.93), 2.2, seg=(8, 32))
M.pillow("white_light", (0, RC + RY + 0.24, 15.50), (0.30, 0.09, 0.14), 2.4)
M.pillow("gunmetal", (0, HULL.bottom(-11.0) + 0.05, -11.0), (1.02, 0.30, 1.92), 2.4, seg=(10, 30))   # ground-mapping eye
M.pillow("lens", (0, HULL.bottom(-11.0) + 0.04, -11.0), (0.86, 0.38, 1.72), 2.2, seg=(12, 30))
for s in (1, -1):                                                                         # side-looking arrays along the bilge
    sheer = C.low if s > 0 else C.low_port
    for k in range(9):
        z0 = -7.4 + 0.78 * k
        for j in range(2):
            lo, hi = (lambda z, j=j: sheer(z) - s * (0.075 + 0.115 * (j + 1))), (lambda z, j=j: sheer(z) - s * (0.075 + 0.115 * j))
            M.panel("array", HULL.at, z0, z0 + 0.75, *((lo, hi) if s > 0 else (hi, lo)), 1, 2, gap=0.004, depth=0.03, lift=0.022)
    lo, hi = (lambda z: sheer(z) - s * 0.325), (lambda z: sheer(z) - s * 0.055)
    M.panel("gunmetal", HULL.at, -7.48, -0.33, *((lo, hi) if s > 0 else (hi, lo)), 30, 5, gap=0, depth=0.02, lift=0.012)
for s in (-1, 1):                                                                         # field booms swept back from the shoulders
    y = HULL.top(-1.0) - 0.42
    x = s * (HULL.x_at(-1.0, y) - 0.02)
    M.pillow("gunmetal", (x, y, -1.0), (0.22, 0.18, 0.60), 2.6)
    M.tube("pearl", [(x, y, -1.0), (x + s * 0.30, y + 0.30, 0.0), (x + s * 0.55, y + 0.55, 2.4), (x + s * 0.62, y + 0.66, 4.6)], [0.045, 0.035, 0.022, 0.012], 10)
    M.pillow("copper", (x + s * 0.62, y + 0.66, 4.68), (0.07, 0.07, 0.30), 2.0, seg=(8, 14))

# thrusters, guns, underside
for z in (-14.2, 13.4):
    for s in (-1, 1):
        for dz in (0, 0.32, 0.64):
            y = HULL.waist(z) + 0.02
            C.thruster((s * (HULL.x_at(z + dz, y) + 0.004), y, z + dz), "x", s)
    for dz in (0, 0.32):
        C.thruster((0.0, HULL.bottom(z + dz) - 0.004, z + dz), "y", -1)
for dz in (0, 0.32):
    C.thruster((0.0, HULL.top(7.9 + dz) + 0.004, 7.9 + dz), "y", 1)
for s in (-1, 1):
    g = (s * 1.05, -0.98)
    M.pillow("teal", (g[0], -0.90, -12.55), (0.50, 0.50, 2.7), 2.3, seg=(12, 28))
    M.tube("gunmetal", [(*g, -13.3), (*g, -14.2)], 0.085, 16)
    M.tube("steel", [(*g, -14.1), (*g, -14.9)], 0.042, 14)
    M.tube("gunmetal", [(*g, -14.72), (*g, -14.9)], 0.062, 14)
    M.tube("void", [(*g, -14.88), (*g, -14.905)], 0.026, 10)
C.gear_doors(((0, -9.2, -7.4), (1.5, 4.6, 6.8), (-1.5, 4.6, 6.8)), half=0.42, reach=1.9)
C.spine_grips((0.4, 1.8, 3.2, 4.6, 6.0, 7.2))
C.hatch_rails((5.72, 7.28))

# ============================================================================================== linings
M.group = "interior"
LOW = [("tan", FLOOR, 0.40, 5), ("copper", 0.40, 0.425, 1), ("cream", 0.425, WY[0], 1)]
MID = [("cream", WY[0], WY[1], 4)]
TOP = [("cream", WY[1], 1.48, 2), ("copper", 1.48, 1.495, 1), ("walnut", 1.495, 1.82, 4)]
PLAIN = [("white", FLOOR, 0.40, 4), ("copper", 0.40, 0.42, 1), ("white", 0.42, WY[0], 1)]
PLAIN_TOP = [("white", WY[1], 1.82, 5)]
RUNS = [(LAB, -7.9), W_LAB, (-5.6, BUNKS), (BUNKS, -3.9), W_FWD, (-2.6, -1.1), W_MID, (0.2, SALOON), (SALOON, 1.8), (1.8, 3.35), (3.35, 4.9), (4.9, LOBBY)]
for side in (1, -1):
    for a, b in RUNS:
        open_ = any(a >= w[0] and b <= w[1] for w in C.windows[side])
        lab = b <= BUNKS
        wash = side > 0 and -1.6 < a < 1.0
        lo, hi = (PLAIN, PLAIN_TOP) if lab or wash else (LOW, TOP)
        C.lining(a, b, side, lo + ([] if open_ else [("white" if lab or wash else "cream", *WY, 4)]) + hi, 5)
    for w in C.windows[side]:
        M.rim("copper", lambda z, y, s=side: LINER.side(z, y, s), *w, *WY, n=4, inner=0.03, lift=0.006, out=-side)
    C.lining(ENG, STERN, side, [("gunmetal", FLOOR, 0.1, 3), ("white", 0.1, 0.8, 4), ("white", 0.8, 1.45, 4)], 8)
C.lining(LOBBY, ENG, 1, [("tan", FLOOR, 0.40, 5), ("copper", 0.40, 0.42, 1), ("white", 0.42, 1.82, 8)], 7)
for a, b in RUNS + [(LOBBY, ENG)]:
    mat = "linen" if b > BUNKS else "white"
    port = -0.62 if a == LOBBY else -1.22
    C.ceiling(a, b, port, 1.22, 5, 16, mat)
    for s in (1, -1):
        if s < 0 and a == LOBBY:
            continue
        C.ceiling(a, b, 1.22 if s > 0 else -1.30, 1.30 if s > 0 else -1.22, 5, 1, "strip")
        C.ceiling(a, b, 1.30 if s > 0 else (lambda z: -LINER.x_at(z, 1.82)), (lambda z: LINER.x_at(z, 1.82)) if s > 0 else -1.30, 5, 5, "cream" if mat == "linen" else "white")
C.ceiling(ENG, STERN, lambda z: -LINER.x_at(z, 1.45), lambda z: LINER.x_at(z, 1.45), 8, 16, "white")
for x in (-0.75, 0.75):
    M.box("strip", (x - 0.035, 1.64, 8.5), (x + 0.035, 1.72, 11.6), 0.01)

full = (lambda z: -C.edge_x(z)), C.edge_x
C.floor("walnut", LAB, BUNKS, *full)
C.floor("carpet", BUNKS, SALOON, *full)
C.floor("walnut", SALOON, LOBBY, *full, nz=12)
C.floor("rubber", LOBBY, ENG, -0.7, C.edge_x)
C.floor("rubber", ENG, STERN, *full)
M.box("carpet", (-2.2, FLOOR, 2.0), (-0.75, FLOOR + 0.012, 4.75), 0.004)
M.box("black", (-1.6, FLOOR - 0.02, -13.66), (1.6, 0.45, -13.62), 0.0)
C.floor("carpet", -13.66, LAB, lambda z: -HULL.x_at(z, FLOOR) + 0.08, lambda z: HULL.x_at(z, FLOOR) - 0.08)

C.bulkhead(LAB - 0.06, LAB + 0.06, 0.55, FLOOR - 0.3, 1.5, "tan", "white")
C.bulkhead(BUNKS - 0.06, BUNKS + 0.06, 0.45, FLOOR - 0.3, 1.5, "white", "walnut")
C.bulkhead(SALOON - 0.06, SALOON + 0.06, 0.45, FLOOR - 0.3, 1.5, "cream", "walnut")
C.bulkhead(LOBBY - 0.06, LOBBY + 0.06, 0.45, FLOOR - 0.3, 1.5, "walnut", "white")
C.bulkhead(ENG - 0.06, ENG + 0.06, 0.45, FLOOR - 0.3, 1.5, "white", "white")
C.bulkhead(STERN, STERN + 0.05, 0, 0, 0, "white", "gunmetal")
C.cockpit_lining((-15.1, -13.8, -12.4, -11.0, -9.8, LAB - 0.06))
DZ = -7.2
C.cockpit(DZ, 1.78)

solid = S.solid


def cross_wall(z0, z1, side, x0, mat):
    """A partition from x0 out to the hull, cut to the section."""
    z = (z0 + z1) / 2
    ts = [k / 36 * PI - PI / 2 for k in range(37)]
    arc = []
    for t in ts:
        p = LINER.at(z, t if side > 0 else PI - t)
        if side * p[0] > x0:
            arc.append((p[0] + side * 0.03, p[1]))
    line = [(side * x0, arc[0][1])] + arc + [(side * x0, arc[-1][1])]
    c = (side * (x0 + 0.5), 0.5)
    for p, q in zip(line, line[1:] + line[:1]):
        for zz, fwd in ((z0, True), (z1, False)):
            tri = [(*c, zz), (*p, zz), (*q, zz)]
            M.face(mat, tri[::-1] if fwd == (side > 0) else tri)
    solid("CrossWall", (side * x0, FLOOR, z0), (side * 2.6, 2.1, z1))


def long_wall(x, z0, z1, doors, inside, outside, y1=2.12, h=0.04):
    """A partition along the ship at x with doorways [(z0, z1), ...]: panelled outside (towards the centreline)."""
    s = 1 if x < 0 else -1          # the centreline side
    cuts = [z0] + [c for d in doors for c in d] + [z1]
    for i, (a, b) in enumerate(zip(cuts, cuts[1:])):
        head = i % 2 == 1
        lo = 1.5 if head else FLOOR
        M.box(inside, (x - h, lo, a), (x + h, y1, b), 0.0)
        solid("Partition", (x - h, lo, a), (x + h, y1, b))
        rows = ((1.53, y1 - 0.06, "walnut"),) if head else ((FLOOR, 0.40, "tan"), (0.41, 1.48, outside), (1.49, y1 - 0.06, "walnut"))
        for r0, r1, mat in rows:
            M.box(mat, (x + s * h, r0 + 0.01, a + (0.045 if i and not head else 0.01)), (x + s * (h + 0.014), r1, b - (0.045 if i < len(cuts) - 2 and not head else 0.01)), 0.005)
    for a, b in doors:
        for z in (a, b):
            M.box("copper", (x - h - 0.012, FLOOR, z - 0.012), (x + h + 0.012, 1.5, z + 0.012), 0.004)
        M.box("copper", (x - h - 0.012, 1.488, a), (x + h + 0.012, 1.512, b), 0.004)


# ============================================================================================== bridge, behind the pilots
# starboard: the navigator's chart desk; port: comms
for s in (1, -1):
    M.pillow("tan", (s * 1.72, 0.0, -9.55), (0.62, 1.00, 1.50), 6.0, seg=(12, 24))
    M.box("walnut", (s * 1.44, 0.49, -10.25), (s * 2.0, 0.505, -8.85), 0.004)
    M.tube("copper", [(s * 1.42, 0.47, -10.2), (s * 1.42, 0.47, -8.9)], 0.010, 8)
    M.box("black", (s * 2.02, 0.56, -9.95), (s * 2.06, 0.98, -9.15), 0.008)
    solid("BridgeDesk", (s * 1.40, FLOOR, -10.3), (s * 2.2, 0.5, -8.8))
M.lathe("copper", (1.72, 0.505, -9.08), [(0, 0.06), (0.012, 0.058), (0.016, 0.009), (0.24, 0.007)], "y", 20)
M.lathe("amber", (1.72, 0.725, -9.08), [(0, 0.07), (0.09, 0.045), (0.09, 0.0)], "y", 24)
M.box("cream", (1.52, 0.506, -9.95), (1.90, 0.510, -9.45), 0.001)
S.node("MfdChart", "Node3D", ".", "mfd", ("Ship",), position=(2.01, 0.77, -9.55), rotation=(0.0, -PI / 2, 0.0), Page=3, SizeM=(0.46, 0.36))
S.node("FleetConsole", "Node3D", ".", "fleet", position=(-2.01, 0.77, -9.55), rotation=(0.0, PI / 2, 0.0), SizeM=(0.58, 0.38))

# ============================================================================================== survey laboratory
# the chart table: walnut ring, dark glass, a lit chart of the survey area
M.lathe("gunmetal", (0, 0, -6.6), [(FLOOR, 0.40), (FLOOR + 0.04, 0.38), (FLOOR + 0.08, 0.16), (0.12, 0.13), (0.22, 0.40)], "y", 32)
M.lathe("walnut", (0, 0, -6.6), [(0.22, 0.40), (0.24, 0.58), (0.29, 0.60), (0.31, 0.58), (0.31, 0.48)], "y", 40)
M.lathe("copper", (0, 0, -6.6), [(0.31, 0.48), (0.316, 0.475), (0.316, 0.455), (0.308, 0.45)], "y", 40)
M.lathe("screen", (0, 0, -6.6), [(0.308, 0.45), (0.308, 0.0)], "y", 48)
for r in (0.11, 0.21, 0.31, 0.41):
    M.lathe("amber" if r == 0.31 else "teal_light", (0, 0, -6.6), [(0.3095, r + 0.002), (0.3095, r - 0.002)], "y", 48)
for a, r, q in ((0.6, 0.21, 0.022), (2.4, 0.31, 0.03), (3.9, 0.11, 0.016), (5.2, 0.41, 0.02)):
    M.pillow("amber" if q > 0.021 else "teal_light", (r * math.cos(a), 0.325, -6.6 + r * math.sin(a)), (q, q, q), 2.0, seg=(6, 10))
solid("ChartTable", (-0.42, FLOOR, -7.02), (0.42, 0.31, -6.18))
for s in (1, -1):          # benches under the windows
    M.box("walnut", (s * 1.72, FLOOR + 0.07, -8.3), (s * 2.42, 0.36, -5.0), 0.01)
    M.box("black", (s * 1.80, FLOOR, -8.28), (s * 2.42, FLOOR + 0.07, -5.02), 0.004)
    M.box("stone", (s * 1.67, 0.36, -8.35), (s * 2.60, 0.395, -4.95), 0.008)
    for k in range(6):
        z0 = -8.28 + 0.547 * k
        for y0, y1 in ((FLOOR + 0.09, -0.10), (-0.09, 0.12), (0.13, 0.34)):
            M.box("walnut", (s * 1.705, y0, z0 + 0.005), (s * 1.722, y1, z0 + 0.542), 0.005)
            M.tube("copper", [(s * 1.692, y1 - 0.05, z0 + 0.18), (s * 1.692, y1 - 0.05, z0 + 0.36)], 0.006, 8)
    solid("LabBench", (s * 1.67, FLOOR, -8.4), (s * 2.5, 0.39, -4.9))
    for z in (-7.80, -5.45):
        M.lathe("copper", (s * 1.38, 0, z), [(FLOOR, 0.17), (FLOOR + 0.015, 0.17), (FLOOR + 0.025, 0.02), (0.02, 0.02)], "y", 24)
        M.pillow("tan", (s * 1.38, 0.05, z), (0.36, 0.12, 0.36), 3.0)
        solid("LabStool", (s * 1.38 - 0.15, FLOOR, z - 0.15), (s * 1.38 + 0.15, 0.1, z + 0.15))
for z, page, name in ((-7.55, 1, "MfdSurveyRadar"), (-5.95, 3, "MfdSurveyChart")):      # starboard: two standing displays
    f = frame((2.05, 0.0, z))
    M.box("black", (-0.02, 0.43, -0.27), (0.02, 0.83, 0.27), 0.008, f)
    M.tube("copper", [(2.09, 0.39, z), (2.09, 0.52, z)], 0.018, 12)
    S.node(name, "Node3D", ".", "mfd", ("Ship",), position=(2.025, 0.63, z), rotation=(0.0, -PI / 2, 0.0), Page=page, SizeM=(0.46, 0.34))
# port: microscope, sample carousel, core trays
M.box("black", (-2.20, 0.395, -7.72), (-1.95, 0.42, -7.48), 0.006)
M.tube("steel", [(-2.14, 0.42, -7.60), (-2.14, 0.66, -7.60), (-2.06, 0.74, -7.60)], 0.022, 12)
M.tube("copper", [(-2.07, 0.50, -7.60), (-2.07, 0.68, -7.60)], 0.030, 16)
M.tube("black", [(-2.07, 0.68, -7.60), (-1.96, 0.76, -7.60)], 0.018, 12)
M.lathe("steel", (-2.05, 0, -6.70), [(0.395, 0.20), (0.42, 0.20), (0.425, 0.18), (0.425, 0.0)], "y", 32)
for k in range(8):
    a = TAU * k / 8
    p = (-2.05 + 0.14 * math.cos(a), 0.0, -6.70 + 0.14 * math.sin(a))
    M.lathe("copper" if k % 3 else "white", p, [(0.425, 0.022), (0.50, 0.022), (0.505, 0.012), (0.52, 0.0)], "y", 12)
for k in range(5):
    M.box("steel", (-2.25, 0.395, -5.95 + 0.16 * k), (-1.80, 0.43, -5.82 + 0.16 * k), 0.006)
    M.tube("stone" if k % 2 else "bell", [(-2.22, 0.44, -5.885 + 0.16 * k), (-1.84, 0.44, -5.885 + 0.16 * k)], 0.030, 10)
# the survey scope: the dorsal blister's optics, brought down to eye level
M.lathe("gunmetal", (0.0, 0, -5.35), [(1.62, 0.13), (2.17, 0.22)], "y", 32)
M.tube("copper", [(0.0, 1.62, -5.35), (0.0, 1.58, -5.35)], 0.145, 32)
M.tube("black", [(0.0, 1.60, -5.35), (0.0, 1.46, -5.35)], 0.10, 24)

# ============================================================================================== crew quarters
AX = 0.62
P_DOORS, S_DOORS = [(-3.75, -2.85), (-1.65, -0.75)], [(-3.35, -2.45), (-0.95, -0.05)]
long_wall(-AX, BUNKS + 0.06, SALOON - 0.06, P_DOORS, "cream", "cream")
long_wall(AX, BUNKS + 0.06, SALOON - 0.06, S_DOORS, "cream", "cream")
cross_wall(-1.80, -1.74, -1, AX + 0.04, "walnut")
cross_wall(-1.40, -1.34, 1, AX + 0.04, "walnut")


def bunk(s, z0, z1, y, x0=1.62):
    """A berth against the hull: walnut tray, mattress, bedding, reading lamp."""
    zc, n = (z0 + z1) / 2, z1 - z0
    M.box("walnut", (s * x0, y - 0.16, z0), (s * 2.50, y, z1), 0.012)
    M.box("copper", (s * (x0 - 0.006), y - 0.012, z0), (s * (x0 + 0.02), y + 0.002, z1), 0.002)
    M.pillow("linen", (s * (x0 + 0.42), y + 0.08, zc), (0.80, 0.20, n - 0.06), 7.0, seg=(10, 32))
    M.pillow("linen", (s * (x0 + 0.42), y + 0.21, z0 + 0.26), (0.58, 0.13, 0.36), 2.8)
    M.pillow("wool", (s * (x0 + 0.42), y + 0.115, z1 - 0.52), (0.82, 0.19, 0.92), 7.0, seg=(10, 28))
    M.lathe("copper", (s * 2.32, y + 0.36, z0 + 0.10), [(0, 0.045), (0.05, 0.02), (0.055, 0.0)], "y", 16)
    M.pillow("amber", (s * 2.32, y + 0.36, z0 + 0.10), (0.07, 0.02, 0.07), 2.0, seg=(6, 12))


def locker(s, x0, x1, z0, z1, doors_x=True):
    M.box("walnut", (s * x0, FLOOR, z0), (s * x1, 1.62, z1), 0.012)
    solid("Locker", (s * x0, FLOOR, z0), (s * x1, 1.62, z1))


# port cabins: two berths each, one above the other, across from the door
for z0, z1, fwd in ((BUNKS + 0.10, -1.84, True), (-1.70, SALOON - 0.10, False)):
    a = z0 + 0.42
    for y in (-0.06, 1.32):
        bunk(-1, a, a + 2.02, y)
        solid("Bunk", (-2.6, y - 0.16, a), (-1.62, y + 0.12, a + 2.02))
    M.box("walnut", (-2.5, FLOOR, a), (-1.66, -0.22, a + 2.02), 0.01)
    for k in range(3):
        M.box("walnut", (-1.66, FLOOR + 0.05, a + 0.02 + 0.665 * k), (-1.645, -0.24, a + 0.67 + 0.665 * k), 0.005)
        M.tube("copper", [(-1.635, -0.29, a + 0.25 + 0.665 * k), (-1.635, -0.29, a + 0.45 + 0.665 * k)], 0.006, 8)
    for z in (a + 1.55, a + 1.85):      # ladder
        M.tube("copper", [(-1.59, FLOOR, z), (-1.59, 1.52, z)], 0.014, 10)
    for y in (-0.15, 0.15, 0.45, 0.75, 1.05):
        M.tube("copper", [(-1.59, y, a + 1.55), (-1.59, y, a + 1.85)], 0.011, 8)
    M.box("walnut", (-2.45, FLOOR, z0), (-1.62, 1.72, a - 0.01), 0.012)          # wardrobe at the head
    M.tube("copper", [(-1.605, 0.3, a - 0.08), (-1.605, 0.6, a - 0.08)], 0.007, 8)
    solid("Wardrobe", (-2.6, FLOOR, z0), (-1.62, 1.72, a))
# starboard forward: the captain's cabin
bunk(1, BUNKS + 0.12, -2.55, -0.02, 1.55)
M.box("walnut", (1.60, FLOOR, BUNKS + 0.12), (2.5, -0.18, -2.55), 0.01)
solid("CaptainBerth", (1.55, FLOOR, BUNKS + 0.06), (2.6, 0.12, -2.53))
M.pillow("walnut", (2.08, 0.24, -1.95), (0.86, 0.045, 1.00), 9.0, seg=(8, 40))
M.box("copper", (2.05, FLOOR, -2.0), (2.12, 0.22, -1.86), 0.008)
solid("CaptainDesk", (1.66, 0.18, -2.45), (2.6, 0.26, -1.42))
M.lathe("copper", (2.28, 0.262, -1.62), [(0, 0.06), (0.012, 0.058), (0.016, 0.009), (0.26, 0.007)], "y", 20)
M.lathe("amber", (2.28, 0.50, -1.62), [(0, 0.08), (0.10, 0.05), (0.10, 0.0)], "y", 24)
M.box("tan", (1.80, 0.264, -2.15), (2.06, 0.272, -1.75), 0.003)
for k, (mat, h) in enumerate((("wool", 0.20), ("tan", 0.23), ("teal", 0.19), ("cream", 0.22), ("wool", 0.21), ("tan", 0.18))):
    M.box(mat, (2.16, 0.264, -2.40 + 0.045 * k), (2.34, 0.264 + h, -2.36 + 0.045 * k), 0.004)
M.lathe("copper", (1.40, 0, -1.92), [(FLOOR, 0.17), (FLOOR + 0.015, 0.17), (FLOOR + 0.025, 0.02), (-0.06, 0.02)], "y", 24)
M.pillow("tan", (1.40, -0.02, -1.92), (0.36, 0.13, 0.36), 3.0)
solid("CaptainStool", (1.25, FLOOR, -2.07), (1.55, 0.04, -1.77))
# starboard aft: washroom
M.box("stone", (0.68, FLOOR, -1.32), (2.5, FLOOR + 0.012, SALOON - 0.06), 0.004)
M.pillow("white", (2.12, -0.27, 0.66), (0.60, 0.46, 0.42), 3.5)
M.pillow("walnut", (2.10, -0.03, 0.66), (0.58, 0.05, 0.42), 3.5)
M.box("walnut", (1.86, 0.05, -0.55), (2.55, 0.28, 0.25), 0.01)
M.pillow("stone", (2.12, 0.33, -0.15), (0.42, 0.13, 0.46), 3.0)
M.tube("copper", [(2.42, 0.28, -0.15), (2.42, 0.55, -0.15), (2.26, 0.55, -0.15)], 0.011, 8)
M.box("lens", (2.60, 0.68, -0.60), (2.62, 1.35, 0.30), 0.004)
M.lathe("copper", (1.85, 1.68, -1.0), [(0, 0.14), (0.015, 0.14), (0.03, 0.02), (0.25, 0.015)], "y", 24)
M.box("glass", (1.58, FLOOR, -0.66), (2.45, 1.5, -0.645), 0.0)
M.box("copper", (1.57, FLOOR, -0.665), (1.585, 1.51, -0.64), 0.002)
solid("Basin", (1.86, 0.05, -0.55), (2.6, 0.40, 0.25))
solid("Toilet", (1.80, FLOOR, 0.44), (2.6, 0.0, 0.88))
solid("ShowerScreen", (1.58, FLOOR, -0.67), (2.45, 1.5, -0.64))

# ============================================================================================== saloon
# port: a settee round the table under the long window
for lo, hi in (((-2.55, FLOOR, 1.75), (-1.92, -0.20, 5.0)), ((-1.92, FLOOR, 1.75), (-1.05, -0.20, 2.30)), ((-1.92, FLOOR, 4.45), (-1.05, -0.20, 5.0))):
    M.box("walnut", lo, hi, 0.012)
    solid("Settee", lo, (hi[0], 0.02, hi[2]))
for k in range(3):
    M.pillow("tan", (-2.20, -0.10, 2.72 + 0.65 * k), (0.62, 0.22, 0.64), 5.0)
    M.pillow("tan", (-2.52, 0.22, 2.72 + 0.65 * k), (0.18, 0.46, 0.64), 4.5)
for z, zb in ((2.03, 1.80), (4.72, 4.95)):
    for x in (-2.20, -1.40):
        M.pillow("tan", (x, -0.10, z), (0.78, 0.22, 0.56), 5.0)
        M.pillow("tan", (x, 0.20, zb), (0.78, 0.46, 0.16), 4.5)
for x, z, mat in ((-2.38, 2.30, "wool"), (-2.36, 4.42, "cream"), (-2.40, 3.9, "wool")):
    M.pillow(mat, (x, 0.18, z), (0.16, 0.36, 0.38), 2.8)
M.pillow("walnut", (-1.36, 0.22, 3.38), (0.86, 0.05, 1.46), 9.0, seg=(8, 40))
M.lathe("copper", (-1.36, 0, 3.38), [(FLOOR, 0.24), (FLOOR + 0.012, 0.24), (FLOOR + 0.03, 0.04), (0.20, 0.035)], "y", 32)
solid("SaloonTable", (-1.78, FLOOR, 2.68), (-0.94, 0.24, 4.08))
M.lathe("white", (-1.36, 0.245, 3.38), [(0, 0.08), (0.05, 0.15), (0.055, 0.145), (0.012, 0.075), (0.012, 0.0)], "y", 28)
for a in range(5):
    M.pillow("copper" if a % 2 else "red", (-1.36 + 0.055 * math.cos(1.3 * a), 0.30, 3.38 + 0.055 * math.sin(1.3 * a)), (0.07, 0.07, 0.07), 2.0, seg=(8, 12))
# starboard: galley, with herbs growing over the counter's end
M.box("walnut", (1.62, FLOOR + 0.07, 1.75), (2.45, 0.40, 4.95), 0.01)
M.box("black", (1.70, FLOOR, 1.77), (2.45, FLOOR + 0.07, 4.93), 0.004)
M.box("stone", (1.57, 0.40, 1.70), (2.66, 0.435, 5.0), 0.008)
solid("Galley", (1.57, FLOOR, 1.70), (2.6, 0.43, 5.0))
for k in range(6):
    z0 = 1.77 + 0.528 * k
    M.box("walnut", (1.605, FLOOR + 0.09, z0 + 0.005), (1.622, 0.38, z0 + 0.523), 0.006)
    M.tube("copper", [(1.59, 0.32, z0 + 0.16), (1.59, 0.32, z0 + 0.37)], 0.007, 8)
M.lathe("steel", (2.05, 0.437, 3.9), [(0, 0.19), (0.004, 0.185), (0.004, 0.175), (-0.002, 0.165), (-0.002, 0.0)], "y", 32)
M.tube("copper", [(2.36, 0.43, 3.9), (2.36, 0.70, 3.9), (2.30, 0.76, 3.9), (2.20, 0.76, 3.9), (2.15, 0.70, 3.9)], 0.012, 10)
M.box("black", (1.80, 0.436, 2.72), (2.30, 0.442, 3.36), 0.002)
for x, z in ((1.93, 2.88), (1.93, 3.20), (2.17, 2.88), (2.17, 3.20)):
    M.lathe("copper", (x, 0.442, z), [(0, 0.085), (0.001, 0.085), (0.001, 0.078)], "y", 28)
M.box("steel", (2.02, 0.436, 1.88), (2.36, 0.80, 2.22), 0.02)
M.box("black", (2.01, 0.49, 1.92), (2.03, 0.68, 2.18), 0.008)
M.tube("copper", [(2.04, 0.68, 2.05), (1.94, 0.67, 2.05)], 0.02, 12)
M.lathe("white", (1.96, 0.436, 2.05), [(0, 0.025), (0.055, 0.032), (0.055, 0.026), (0.01, 0.02)], "y", 16)
M.box("walnut", (1.86, 0.435, 4.30), (2.36, 0.53, 4.92), 0.008)
for k in range(70):          # herbs: small leaves on short stems
    a, d = 2.4 * k, math.sqrt((k + 0.5) / 70)
    M.pillow("leaf", (2.11 + 0.20 * d * math.cos(a), 0.56 + 0.13 * (1 - d * d) + 0.025 * (k % 3), 4.61 + 0.26 * d * math.sin(a)), (0.055, 0.022, 0.045), 2.0, seg=(4, 7))
# the owner's shelf on the forward bulkhead, and a hold hatch in the floor
for s in (-1, 1):
    M.box("walnut", (s * 0.78, 0.55, SALOON + 0.06), (s * 2.0, 0.58, SALOON + 0.24), 0.006)
    M.box("copper", (s * 0.78, 0.60, SALOON + 0.225), (s * 2.0, 0.608, SALOON + 0.235), 0.002)
    for k in range(9):
        h = 0.18 + 0.02 * ((k * 5) % 4)
        M.box(("wool", "tan", "cream", "teal")[k % 4], (s * (0.84 + 0.055 * k), 0.58, SALOON + 0.075), (s * (0.885 + 0.055 * k), 0.58 + h, SALOON + 0.215), 0.004)
M.lathe("copper", (1.72, 0.58, SALOON + 0.15), [(0, 0.05), (0.01, 0.05), (0.02, 0.012), (0.06, 0.012)], "y", 20)
M.pillow("teal", (1.72, 0.72, SALOON + 0.15), (0.16, 0.16, 0.16), 2.0, seg=(12, 20))
M.box("copper", (-0.42, FLOOR, 5.02), (0.42, FLOOR + 0.006, 5.62), 0.002)
M.box("walnut", (-0.40, FLOOR, 5.04), (0.40, FLOOR + 0.010, 5.60), 0.002)
S.node("CargoAccess", "Node3D", ".", "cargo", ("Ship",), position=(0.0, FLOOR + 0.02, 5.32))

# ============================================================================================== equipment lobby and airlock
PX, L0, L1 = -0.65, 5.85, 8.05
long_wall(PX, LOBBY + 0.06, ENG - 0.06, [(6.05, 6.95)], "white", "cream", y1=2.10, h=0.05)
for lo, hi in (((-2.57, FLOOR, L0), (-2.47, 1.72, 6.0)), ((-2.57, FLOOR, 7.0), (-2.47, 1.72, L1)), ((-2.57, 1.5, 6.0), (-2.47, 1.72, 7.0)),
               ((-2.55, 1.72, LOBBY + 0.06), (PX, 1.77, ENG - 0.06)), ((-2.57, FLOOR, LOBBY + 0.06), (PX, 1.72, L0)), ((-2.57, FLOOR, L1), (PX, 1.72, ENG - 0.06))):
    M.box("white", lo, hi, 0.0)
    solid("Lock", lo, hi)
M.box("rubber", (-2.57, FLOOR - 0.03, L0), (PX, FLOOR, L1), 0.0)
M.box("gunmetal", (-3.10, FLOOR - 0.06, 6.0), (-2.5, FLOOR, 7.0), 0.006)
solid("LockSill", (-3.18, FLOOR - 0.10, 6.0), (-2.5, FLOOR, 7.0))
for k in range(10):
    M.box("steel", (-2.42, FLOOR, 5.98 + 0.21 * k), (-0.74, FLOOR + 0.006, 6.01 + 0.21 * k), 0.002)
for z in (5.99, 7.01):
    M.box("red", (-2.468, FLOOR, z - 0.011), (-2.46, 1.5, z + 0.011), 0.001)
for z0 in (7.10, 7.56):
    M.box("teal", (-2.47, FLOOR + 0.10, z0), (-2.445, 1.55, z0 + 0.42), 0.008)
    M.tube("copper", [(-2.435, 0.3, z0 + 0.36), (-2.435, 0.6, z0 + 0.36)], 0.008, 8)
M.box("strip", (-2.0, 1.695, 6.90), (-1.1, 1.725, 7.02), 0.004)
M.tube("copper", [(-2.0, 0.55, L0), (-2.0, 0.58, L0 + 0.07), (-1.2, 0.58, L0 + 0.07), (-1.2, 0.55, L0)], 0.014, 8)
# starboard: two hanging suits, helmets above, tool wall and bench
M.box("gunmetal", (2.20, FLOOR, 5.95), (2.60, 1.66, 7.95), 0.01)
solid("SuitRack", (1.80, FLOOR, 5.95), (2.6, 1.66, 7.35))
for z in (6.30, 7.0):
    M.box("black", (2.185, FLOOR + 0.05, z - 0.31), (2.20, 1.60, z + 0.31), 0.008)
    M.pillow("cream", (2.04, 0.68, z), (0.30, 0.62, 0.48), 3.2)                  # torso
    M.pillow("gunmetal", (2.17, 0.72, z), (0.18, 0.56, 0.38), 4.0)               # backpack
    M.pillow("copper", (2.04, 0.96, z), (0.27, 0.06, 0.30), 2.6)                 # neck ring
    M.pillow("cream", (2.04, 1.14, z), (0.30, 0.32, 0.28), 2.3)
    M.pillow("lens", (1.965, 1.14, z), (0.20, 0.22, 0.23), 2.3)
    M.box("teal", (1.885, 0.62, z - 0.12), (1.90, 0.74, z + 0.12), 0.006)
    for q in (-1, 1):
        M.tube("cream", [(2.04, 0.88, z + q * 0.22), (2.02, 0.62, z + q * 0.29), (1.98, 0.36, z + q * 0.28)], [0.085, 0.075, 0.06], 12)
        M.pillow("cream", (2.04, 0.87, z + q * 0.20), (0.18, 0.17, 0.17), 2.1)      # shoulder
        M.pillow("gunmetal", (1.97, 0.28, z + q * 0.28), (0.10, 0.17, 0.09), 2.6)
        M.tube("cream", [(2.04, 0.42, z + q * 0.10), (2.03, 0.05, z + q * 0.11), (2.04, -0.32, z + q * 0.11)], [0.115, 0.095, 0.08], 12)
        M.pillow("gunmetal", (2.0, -0.41, z + q * 0.11), (0.30, 0.17, 0.13), 3.0)
M.box("tan", (1.70, -0.12, 7.42), (2.18, -0.04, 7.95), 0.02)
M.box("walnut", (1.74, FLOOR, 7.44), (2.18, -0.12, 7.93), 0.01)
solid("LobbyBench", (1.70, FLOOR, 7.40), (2.6, -0.03, 8.05))

# ============================================================================================== engineering
M.box("gunmetal", (-1.9, FLOOR, 8.35), (-1.42, 1.30, 11.6), 0.012)
solid("Rack", (-2.3, FLOOR, 8.35), (-1.39, 1.30, 11.6))
for k in range(9):
    z0 = 8.38 + 0.355 * k
    if k in (3, 4, 5):
        continue            # the station's displays go here
    for y0, y1 in ((FLOOR + 0.05, -0.02), (0.0, 0.40), (0.42, 0.82), (0.84, 1.26)):
        M.box("black", (-1.42, y0, z0), (-1.405, y1, z0 + 0.335), 0.006)
        M.box("steel", (-1.408, y0 + 0.05, z0 + 0.04), (-1.39, y0 + 0.07, z0 + 0.295), 0.003)
        M.box("green_light" if (k * 7 + int(y0 * 10)) % 5 else "amber", (-1.406, y1 - 0.05, z0 + 0.27), (-1.40, y1 - 0.035, z0 + 0.30), 0.001)
M.box("walnut", (-1.42, 0.22, 9.42), (-1.12, 0.25, 10.52), 0.008)
M.box("black", (-1.42, 0.30, 9.44), (-1.40, 1.22, 10.50), 0.006)
solid("EngDesk", (-1.42, 0.20, 9.42), (-1.12, 0.25, 10.52))
C.seat(-0.68, 9.97, PI / 2, "cream", "tan")
solid("EngSeat", (-0.96, FLOOR, 9.70), (-0.40, 0.12, 10.24))
solid("EngSeatBack", (-0.53, 0.12, 9.72), (-0.33, 1.0, 10.22))
for z, page, name in ((9.70, 4, "MfdPowerPlant"), (10.24, 2, "MfdDamage")):
    S.node(name, "Node3D", ".", "mfd", ("Ship",), position=(-1.392, 0.88, z), rotation=(0.0, PI / 2, 0.0), Page=page, SizeM=(0.48, 0.36))
S.node("MfdEngineSystems", "Node3D", ".", "mfd", ("Ship",), position=(-1.36, 0.46, 9.97), rotation=(-0.4, PI / 2, 0.0), Page=0, SizeM=(0.42, 0.30))
M.box("gunmetal", (1.45, FLOOR, 8.35), (1.9, 0.10, 11.5), 0.012)
solid("AirPlant", (1.42, FLOOR, 8.35), (2.3, 0.95, 11.5))
for k in range(6):
    z = 8.72 + 0.50 * k
    M.tube("white", [(1.72, 0.12, z), (1.72, 0.18, z), (1.72, 0.86, z), (1.72, 0.95, z)], [0.12, 0.205, 0.205, 0.09], 28)
    for y in (0.26, 0.76):
        M.tube("copper", [(1.72, y, z), (1.72, y + 0.03, z)], 0.211, 28)
    M.tube("steel", [(1.72, 0.93, z), (1.72, 1.08, z), (1.80, 1.16, z), (1.95, 1.16, z)], 0.022, 10)
M.tube("steel", [(1.93, 1.16, 8.3), (1.93, 1.16, 11.7)], 0.032, 12)
for x, y, mat, rr in ((-1.05, 1.50, "copper", 0.035), (-0.94, 1.56, "steel", 0.025), (1.05, 1.50, "steel", 0.035), (0.94, 1.56, "copper", 0.025)):
    M.tube(mat, [(x, y, 8.25), (x, y, 11.86)], rr, 10)
    for z in (8.8, 9.8, 10.8, 11.6):
        M.box("black", (x - 0.045, y - 0.02, z), (x + 0.045, y + 0.05, z + 0.03), 0.004)
M.lathe("steel", (0, 0.50, STERN), [(-0.05, 0.0), (-0.05, 0.62), (-0.03, 0.66), (-0.06, 0.68), (-0.05, 0.76), (0.0, 0.76)], "z", 48)
for k in range(16):
    a = TAU * k / 16
    M.tube("gunmetal", [(0.72 * math.cos(a), 0.5 + 0.72 * math.sin(a), STERN - 0.055), (0.72 * math.cos(a), 0.5 + 0.72 * math.sin(a), STERN - 0.075)], 0.022, 6)

# ===================================================================================================== walking shape
solid("Floor", (-2.7, FLOOR - 0.12, -13.7), (2.7, FLOOR, 12.0))
solid("Ceiling", (-2.4, 2.02, LAB), (2.4, 2.12, ENG))
solid("CeilingAft", (-2.2, 1.66, ENG), (2.2, 1.76, 12.0))
solid("Stern", (-2.2, FLOOR, STERN - 0.05), (2.2, 1.8, 12.0))
solid("CanopyTop", (-1.5, 2.02, -11.6), (1.5, 2.12, LAB))
for s in (-1, 1):
    solid("Side", (s * 2.50, FLOOR, LAB), (s * 2.60, 2.1, ENG if s > 0 else LOBBY + 0.06))        # the lock closes the port side aft of this
    solid("SideAft", (s * 2.10, FLOOR, ENG), (s * 2.20, 1.8, 12.0))
    solid("SideBridge", (s * 1.95, FLOOR, -13.3), (s * 2.05, 1.2, LAB))
    solid("CanopyRail", (s * 1.60, 1.2, -11.6), (s * 1.95, 2.05, LAB))
    for z, w in ((LAB, 0.55), (BUNKS, 0.45), (SALOON, 0.45), (LOBBY, 0.45), (ENG, 0.45)):
        solid("Bulkhead", (s * w, FLOOR, z - 0.06), (s * 2.6, 2.1, z + 0.06))
for z, w in ((LAB, 0.55), (BUNKS, 0.45), (SALOON, 0.45), (LOBBY, 0.45), (ENG, 0.45)):
    solid("Lintel", (-w, 1.5, z - 0.06), (w, 2.1, z + 0.06))

# ===================================================================================================== nodes
for name, lo, hi in (("Bow", (-0.9, -0.9, -16.9), (0.9, 0.5, -15.2)), ("Cheeks", (-1.9, -1.25, -15.2), (1.9, 1.5, -12.6)), ("Forebody", (-2.7, -1.55, -12.6), (2.7, 2.5, -7.0)),
                     ("Midbody", (-3.12, -1.6, -7.0), (3.12, 2.75, 8.4)), ("Afterbody", (-2.6, -1.4, 8.4), (2.6, 2.4, 11.5)), ("Tail", (-1.7, -0.9, 11.5), (1.7, 1.9, 14.2)),
                     ("Nozzle", (-1.1, -0.6, 14.2), (1.1, 1.6, 16.97)), ("Blister", (-0.7, 2.7, -6.7), (0.7, 3.3, -2.5)), ("Radome", (-0.5, 5.6, 12.6), (0.5, 6.35, 15.4)),
                     ("HoopTopPort", (-4.6, 4.4, 12.6), (0, 5.85, 15.2)), ("HoopTopStarboard", (0, 4.4, 12.6), (4.6, 5.85, 15.2)), ("HoopFoot", (-4.2, -1.65, 11.3), (4.2, -0.2, 13.9)),
                     ("PodPort", (-7.48, 1.24, 8.5), (-5.72, 3.0, 16.6)), ("PodStarboard", (5.72, 1.24, 8.5), (7.48, 3.0, 16.6)),
                     ("HoopPort", (-6.8, -0.4, 9.9), (-4.6, 4.6, 14.2)), ("HoopStarboard", (4.6, -0.4, 9.9), (6.8, 4.6, 14.2)),
                     ("WingPort", (-4.6, 0.1, 8.6), (-2.6, 1.9, 13.2)), ("WingStarboard", (2.6, 0.1, 8.6), (4.6, 1.9, 13.2))):
    S.hull_shape(name + "Shape", lo, hi)
QUARTER = (0.0, PI / 2, 0.0)
S.node("EngineerSeat", "Node3D", ".", "seat", ("Ship",), position=(-0.68, 0.25, 9.97), rotation=QUARTER, EyeOffset=(0.0, 0.85, 0.1), ExitOffset=(0.0, -0.75, 1.0), Role=3,
       Prompt='"Sit at the engineering station"')
S.access("BridgePanel", (-1.0, 0.85, LAB - 0.09), (0.0, PI, 0.0), "Avionics access", ["capacitor", "hardpoint_port", "hardpoint_starboard", "weapon_port", "weapon_starboard"])
S.access("SurveyPanel", (0.95, 1.0, BUNKS - 0.09), (0.0, PI, 0.0), "Survey and shield access", ["sensors", "shield"])
S.access("HoldPanel", (0.95, 0.75, LOBBY + 0.09), (0.0, 0.0, 0.0), "Under-floor access", ["cargo_forward", "cargo_middle", "cargo_aft", "rcs"])
S.access("DrivePanel", (-0.98, 0.95, STERN - 0.03), (0.0, PI, 0.0), "Drive access", ["reactor", "main_engine_port", "main_engine_starboard", "long_range_drive", "decoy_port", "decoy_starboard"])
S.access("SupportPanel", (1.05, 0.95, STERN - 0.03), (0.0, PI, 0.0), "Life support and radiators",
         ["radiator_port_upper", "radiator_port_lower", "radiator_starboard_upper", "radiator_starboard_lower", "life_support"])
S.node("CabinBreaches", "Node3D", ".", "breaches", ("Ship",))
S.node("CabinFires", "Node3D", ".", "fires", ("Ship", "Extinguisher"), Extinguisher='NodePath("../ExtinguisherStation")')
S.extinguisher((0.62, -0.22, ENG - 0.16))
S.hatch((-2.55, 0.5, 6.5), (1.0, 2.0), "port_airlock")
S.node("AirlockPanel", "Node3D", ".", "airlock_panel", ("Ship",), position=(-1.6, 0.95, L1 - 0.03), rotation=(0.0, PI, 0.0), AirlockId='"port_airlock"')
S.node("AirlockPanelInside", "Node3D", ".", "airlock_panel", ("Ship",), position=(PX + 0.085, 0.9, 7.45), rotation=QUARTER, AirlockId='"port_airlock"')
SLIDE, AFT = (1.0, 0.0, 0.0), (-1.0, 0.0, 0.0)
S.door("BridgeDoor", (0.0, 0.48, LAB), (1.1, 1.95, 0.05), SLIDE, pressure="bridge_door")
for name, z, pid in (("QuartersDoor", BUNKS, "quarters_door"), ("SaloonDoor", SALOON, "saloon_door"), ("LobbyDoor", LOBBY, "lobby_door"), ("EngineeringDoor", ENG, "engineering_door")):
    S.door(name, (0.0, 0.48, z), (0.9, 1.95, 0.05), SLIDE, pressure=pid)
S.door("AirlockInnerDoor", (PX, 0.48, 6.5), (0.9, 1.95, 0.05), AFT, QUARTER, "airlock_inner", "white")
for name, x, (a, b) in (("CabinOneDoor", -AX, P_DOORS[0]), ("CabinTwoDoor", -AX, P_DOORS[1]), ("CaptainDoor", AX, S_DOORS[0]), ("WashroomDoor", AX, S_DOORS[1])):
    S.door(name, (x, 0.48, (a + b) / 2), (0.9, 1.95, 0.04), AFT, QUARTER)
for name, pos, reach, energy in (
        ("BridgeLight", (0, 1.65, -9.7), 4.4, 0.7), ("LabLight", (0, 1.7, -7.5), 4.2, 1.2), ("LabLightAft", (0, 1.7, -5.7), 4.0, 1.1), ("PassageLight", (0, 1.7, -3.2), 3.0, 0.7),
        ("PassageLightAft", (0, 1.7, -0.4), 3.0, 0.7), ("CabinOneLight", (-1.15, 1.6, -3.2), 2.6, 0.8), ("CabinTwoLight", (-1.15, 1.6, -0.4), 2.6, 0.8), ("CaptainLight", (1.2, 1.6, -3.0), 2.9, 0.9),
        ("WashroomLight", (1.3, 1.6, -0.1), 2.6, 0.9), ("SaloonLight", (0, 1.7, 2.3), 4.4, 1.2), ("SaloonLightAft", (0, 1.7, 4.4), 4.2, 1.1), ("LobbyLight", (0.7, 1.7, 6.95), 3.2, 1.1),
        ("AirlockLight", (-1.6, 1.5, 6.9), 2.8, 1.0), ("EngineeringLight", (0, 1.5, 9.2), 3.8, 1.1), ("EngineeringLightAft", (0, 1.5, 11.0), 3.4, 0.9)):
    S.light(name, pos, reach, energy)
S.lamp("CaptainLamp", (2.15, 0.56, -1.62), 1.4, 0.6)
S.lamp("ChartGlow", (0, 0.55, -6.6), 1.4, 0.35)
S.lamp("ChartDeskLamp", (1.70, 0.78, -9.10), 1.3, 0.5)
S.probe("SaloonProbe", (-2.6, -0.5, SALOON + 0.06), (2.6, 2.15, LOBBY - 0.06))
S.probe("LabProbe", (-2.6, -0.5, LAB + 0.06), (2.6, 2.1, BUNKS - 0.06))
S.probe("BridgeProbe", (-2.2, -0.5, -14.0), (2.2, 2.4, LAB - 0.06))
S.probe("EngineeringProbe", (-2.2, -0.5, ENG + 0.06), (2.2, 1.75, STERN))

for side in (1, -1):
    n, right = ("Starboard" if side > 0 else "Port"), (0, 0, -side)
    C.decal(f"Logo{n}", "logo", (side * 2.55, 0.42, -11.0), (side, 0, 0), right, (0.95, 0.95), 0.6)
    C.decal(f"Wordmark{n}", "wordmark", (side * 3.2, -0.08, 3.3), (side, 0, 0), right, (3.0, 3.0 * 280 / 1012), 0.5)
    S.label(f"Registry{n}", "LONGMERE   HAL-3140", (side * (HULL.x_at(-2.0, 0.12) + 0.012), 0.12, -2.0), (0.0, side * PI / 2, 0.0), 0.15)
C.decal("LogoSaloon", "logo", (0, 1.80, LOBBY - 0.06), (0, 0, -1), (-1, 0, 0), (0.34, 0.34), 0.1)

# ===================================================================================================== checks
check_clear(M, json.load(open(f"Data/Ships/{ID}.json"))["cabin"]["zones"])
C.check_inside(LAB, STERN)
for z in (7.05, 7.6, 8.09):                                    # the open hatch slides aft inside the shell
    for y in (-0.55, 1.55):
        assert HULL.contains((-2.58, y, z), 0.02), f"open hatch pokes out at z {z}, y {y}"
S.write("Scenes/Ships/Longmere.tscn", M, FOLDER, (0, FLOOR, 2.0))
