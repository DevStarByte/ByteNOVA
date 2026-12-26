#!/usr/bin/env python3
"""Generates Scenes/Ships/Bollard.tscn: Ruddock Yard's salvage and rescue tug. Run from the repo root: python3 Tools/ruddock_bollard.py

Ship frame: +X starboard, +Y up, -Z forward; deck top at y = -0.65, feet at y = -1.62. Data: Data/Ships/ruddock_bollard.json.
The Tinker grown up: wheelhouse to port, the grapple and its winch gantry beside it, tanks on the starboard flank,
a stretcher-sized airlock in the port pod, one fin, one bell. The grapple and winch are fixed geometry (the game has no towing yet).
"""
import math

import ruddock_parts as parts
from ruddock import Ship, add3, lerp, mul3, octagon, sub3

D, C, CP = -0.65, 1.65, 1.45      # deck top, ceiling, wheelhouse ceiling
s = Ship("Bollard", "ruddock_bollard")
PI = math.pi
PODX, PODW, TUCK, AFT = -2.15, 2.25, -2.55, -3.6      # the pod: centre, half width, root; AFT moves the shared pod to this ship's bulkhead

# --------------------------------------------------------------------------------------------- walls and floors (solid)
W = s.wall
W("FloorMess", (-2.35, D - 0.1, -5.3), (2.35, D, 0.2), "tread")
W("FloorBay", (-2.35, D - 0.1, 0.2), (2.35, D, 6.4), "tread")
W("FloorEngineering", (-1.95, D - 0.1, 6.4), (1.95, D, 9.0), "grating")
W("FloorCockpit", (-4.3, D - 0.1, -8.2), (-0.1, D, -5.3), "tread")
W("FloorAirlock", (-4.05, D - 0.1, 2.0), (-2.35, D, 4.8), "grating")
W("CeilingMess", (-2.35, C, -5.3), (2.35, C + 0.1, 0.2), "cream")
W("CeilingBay", (-2.35, C, 0.2), (2.35, C + 0.1, 6.4), "cream")
W("CeilingEngineering", (-1.9, C, 6.4), (1.9, C + 0.1, 9.0), "cream")
W("CeilingCockpit", (-4.35, CP, -7.9), (-0.05, CP + 0.1, -5.3), "cream")
W("CeilingAirlock", (-3.95, C, 2.0), (-2.35, C + 0.1, 4.8), "cream")
for x0, x1 in ((-4.35, -4.2), (-0.2, -0.05)):
    W("CockpitWallLow", (x0, D, -8.2), (x1, 0.18, -5.2), "sage")
    W("CockpitWallAft", (x0, 0.18, -6.5), (x1, CP, -5.2), "sage")
    W("CockpitGlazing", (x0 * 0.5 + x1 * 0.5 - 0.03, 0.18, -8.2), (x0 * 0.5 + x1 * 0.5 + 0.03, CP, -6.5), "dark", hidden=True)
W("CockpitFront", (-4.3, D, -8.3), (-0.1, 0.1, -8.1), "dark")
W("CockpitFrontGlazing", (-4.3, 0.1, -8.22), (-0.1, CP, -8.16), "dark", hidden=True)


def bulkhead(name, z, x0, x1, door, half, top, m="sage"):
    """A cross wall 0.2 m thick with a 2.0 m doorway at x = door."""
    W(name + "Port", (x0, D, z - 0.1), (door - half, top, z + 0.1), m)
    W(name + "Starboard", (door + half, D, z - 0.1), (x1, top, z + 0.1), m)
    W(name + "Header", (door - half, 1.35, z - 0.1), (door + half, top, z + 0.1), m)
    with s.inside():
        for side in (-1, 1):
            y, w = z + side * 0.112, 0.09
            for a, b in ((door - half - w, door - half), (door + half, door + half + w)):
                s.box("robin", (a, D, y - 0.015), (b, 1.35 + w, y + 0.015), 0.006)
            s.box("robin", (door - half - w, 1.35, y - 0.015), (door + half + w, 1.35 + w, y + 0.015), 0.006)


bulkhead("BulkheadFwd", -5.3, -4.3, 2.35, -1.25, 0.45, C + 0.1)
bulkhead("BulkheadBay", 0.2, -2.35, 2.35, 0.0, 0.7, C)
bulkhead("BulkheadAft", 6.35, -2.35, 2.35, 0.0, 0.45, C)
W("MessWallPort", (-2.35, D, -5.2), (-2.2, C, 0.1), "cream")
W("CabinWallStarboard", (2.2, D, -5.2), (2.35, C, 6.25), "cream")
W("BayWallPortFwd", (-2.35, D, 0.3), (-2.2, C, 2.75), "cream")
W("BayWallPortAft", (-2.35, D, 4.05), (-2.2, C, 6.25), "cream")
W("BayWallPortHeader", (-2.35, 1.35, 2.75), (-2.2, C, 4.05), "cream")
for x0, x1 in ((-1.95, -1.8), (1.8, 1.95)):
    W("EngineeringWall", (x0, D, 6.45), (x1, C, 8.9), "sage")
W("EngineeringAft", (-1.95, D, 8.9), (1.95, C, 9.0), "sage")
W("AirlockFwd", (-4.05, D, 1.95), (-2.35, C, 2.1), "cream")
W("AirlockAft", (-4.05, D, 4.7), (-2.35, C, 4.85), "cream")
W("AirlockOuterFwd", (-4.05, D, 1.95), (-3.9, C, 2.7), "umber")
W("AirlockOuterAft", (-4.05, D, 4.1), (-3.9, C, 4.85), "umber")
W("AirlockOuterHeader", (-4.05, 1.3, 2.7), (-3.9, C, 4.1), "umber")
W("Doorstep", (-4.6, D - 0.06, 2.6), (-4.05, D, 4.2), "grating")

# --------------------------------------------------------------------------------------------- pressure hull
sec = lambda z, i=0.0: octagon(-2.55 + i, 2.55 - i, -1.35 + i, 2.2 - i, 0.42, z, 0.5)
s.loft("putty", [sec(-5.24), sec(1.9), sec(4.9), sec(6.45), sec(7.1, 0.3), sec(8.95, 0.3), sec(9.1, 0.38), sec(9.2, 0.6)], (False, True), skip={(1, 4)}, smooth=20)
front = [(0.02, -1.35), (2.05, -1.35), (2.55, -0.85), (2.55, 1.78), (2.13, 2.2), (0.02, 2.2)]
s.loft("putty", [[(x, y, -5.2) for x, y in front], [(x, y, -5.38) for x, y in front], [(0.02 + (x - 0.02) * 0.9, 0.4 + (y - 0.4) * 0.88, -5.62) for x, y in front]], (False, True))
s.box("putty", (-2.5, 1.7, -5.3), (0.05, 2.19, -5.16), 0.03)      # above the wheelhouse roof
for z, i in ((-5.22, 0), (-3.4, 0), (-1.5, 0), (0.2, 0), (1.86, 0), (4.96, 0), (6.4, 0), (8.0, 0.3)):
    hoop = octagon(-2.57 + i, 2.57 - i, -1.37 + i, 2.22 - i, 0.42, z, 0.5)
    for k, (a, b) in enumerate(zip(hoop, hoop[1:] + hoop[:1])):
        if not (z == -5.22 and k in (3, 4, 5, 6)):
            s.tube("umber", [a, b], 0.05, n=6)
with s.at((0, 0, AFT)):
    parts.cockpit_pod(s, PODX, PODW, TUCK)
    s.tube("umber", [(PODX, 0.2, -5.4), (PODX, 1.5, -4.78)], 0.045, n=8)      # centre bar of the wide windscreen

# Airlock pod, wide enough for a stretcher party
air = lambda x, i: [(x, y, z) for y, z in ((-0.9 + i, 2.3), (-0.45, 1.83 + i), (1.5, 1.83 + i), (1.95 - i, 2.3), (1.95 - i, 4.5), (1.5, 4.97 - i), (-0.45, 4.97 - i), (-0.9 + i, 4.5))]
s.loft("putty", [air(-2.4, 0), air(-3.85, 0)], (False, False))
s.loft("robin", [air(-3.85, 0), air(-4.06, 0.06), [(-4.06, y, z) for y, z in ((D, 2.7), (D, 2.7), (1.3, 2.7), (1.3, 2.7), (1.3, 4.1), (1.3, 4.1), (D, 4.1), (D, 4.1))]], (False, False))
for y0, y1 in ((D - 0.06, D), (1.34, 1.43)):      # hatch rails
    s.box("umber", (-4.19, y0, 2.6), (-4.06, y1, 5.75), 0.01)
for z in (5.3, 5.7):
    s.bars("umber", [((-4.12, 1.4, z), (-2.5, 1.2, z)), ((-4.12, -0.68, z), (-2.5, -0.6, z))], 0.035)
for z in (2.35,):
    s.tube("hazard", [(-4.06, -0.3, z), (-4.22, -0.3, z), (-4.22, 1.15, z), (-4.06, 1.15, z)], 0.022, 0.05)
s.bars("umber", [((-4.55, D - 0.03, z), (-3.9, -0.88, z)) for z in (2.7, 3.4, 4.1)], 0.03)
for z in (2.9, 3.9):
    s.box("dark", (-4.18, 1.72, z - 0.22), (-4.0, 1.86, z + 0.22))
    s.box("lamp", (-4.185, 1.74, z - 0.19), (-4.175, 1.84, z + 0.19), 0)

# --------------------------------------------------------------------------------------------- the grapple, starboard bow
GX, GY = 1.6, 0.25
sq = lambda z, r: [(GX + a * r, GY + b * r, z) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
bays = [sq(-5.5, 0.95), sq(-6.5, 0.9), sq(-7.5, 0.85), sq(-8.45, 0.8)]
for a, b in zip(bays, bays[1:]):
    s.bars("umber", [(a[k], b[k]) for k in range(4)], 0.075, 8)
    s.bars("umber", [(b[k], b[(k + 1) % 4]) for k in range(4)] + [(a[k], b[(k + 1) % 4]) for k in range(4)], 0.045, 8)
for ring in bays[1:]:
    for p in ring:
        s.ball("umber", p, 0.11, 8)
s.cyl("burnt", (GX, GY, -5.6), (GX, GY, -8.5), 0.3, n=24)      # the spring buffer that takes the load
for k in range(13):
    s.ring("hazard" if k % 6 == 0 else "steel", (GX, GY, -6.0 - k * 0.18), (0, 0, 1), 0.36, 0.045, 28, 8)
s.turned("umber", (GX, GY, -8.42), (GX, GY, -9.0), [(0, 1.05), (0.04, 1.1), (0.16, 1.1), (0.2, 1.0), (0.24, 0.62), (0.45, 0.55), (0.58, 0.35)], 36)
for k in range(18):
    a = k * math.tau / 18
    s.cyl("steel", (GX + 1.03 * math.cos(a), GY + 1.03 * math.sin(a), -8.58), (GX + 1.03 * math.cos(a), GY + 1.03 * math.sin(a), -8.65), 0.035, n=6)
s.turned("hazard", (GX, GY, -8.47), (GX, GY, -8.55), [(0, 1.1), (0.004, 1.108), (0.076, 1.108), (0.08, 1.1)], 36)
for k in range(3):      # three fingers with their rams, resting half open
    a = PI / 2 + k * math.tau / 3
    out, side = (math.cos(a), math.sin(a), 0), (-math.sin(a), math.cos(a), 0)
    at = lambda r, z, o=0.0: add3(add3((GX, GY, z), mul3(out, r)), mul3(side, o))
    path = [(0.72, -8.72, 0.17, 0.14), (1.12, -9.15, 0.21, 0.16), (1.38, -9.7, 0.2, 0.15), (1.36, -10.25, 0.16, 0.13), (1.12, -10.75, 0.12, 0.11), (0.76, -11.1, 0.07, 0.09)]
    rings = []
    for i, (r, z, deep, wide) in enumerate(path):
        p, q = path[max(i - 1, 0)], path[min(i + 1, 5)]
        dr, dz = q[0] - p[0], q[1] - p[1]
        l = math.hypot(dr, dz)
        nr, nz = -dz / l, dr / l      # across the finger, outward
        rings.append([at(r + nr * deep * e, z + nz * deep * e, wide * f) for e, f in ((-1, -0.6), (-0.6, -1), (0.6, -1), (1, -0.6), (1, 0.6), (0.6, 1), (-0.6, 1), (-1, 0.6))])
    s.loft("robin", rings, smooth=20)
    for r, z, w in ((0.72, -8.72, 0.22), (1.12, -9.15, 0.2), (1.38, -9.7, 0.19)):      # pins
        s.cyl("steel", at(r, z, -w), at(r, z, w), 0.07, n=14, c=0.012)
    for o in (-0.24, 0.24):      # knuckle cheeks and rams
        s.cyl("umber", at(0.6, -8.62, o * 0.95), at(0.6, -8.62, o * 0.75), 0.17, n=14)
        s.cyl("umber", at(0.42, -8.85, o), at(0.86, -9.32, o), 0.055, n=12, c=0.01)
        s.cyl("bare", at(0.82, -9.28, o), at(1.24, -9.72, o), 0.032, n=10)
        s.cyl("steel", at(1.24, -9.72, o * 0.6), at(1.24, -9.72, o * 1.15), 0.045, n=10)
    s.hose("rubber", at(0.5, -8.7, 0.12), at(1.0, -9.3, 0.17), 0.08, 0.018)
    q = path[4]
    s.cbox("rubber", at(1.0, -10.72, 0), (0.17, 0.17, 0.4), 0.02, (0, 0, a))
# Winch and gantry over it
LEG = [(0.55, 2.15, -4.7), (2.45, 1.95, -4.7)]
TOP = [(1.2, 4.35, -7.7), (2.0, 4.35, -7.7)]
s.bars("umber", list(zip(LEG, TOP)) + [(TOP[0], TOP[1]), (lerp(LEG[0], TOP[0], 0.45), lerp(LEG[1], TOP[1], 0.45)), (lerp(LEG[0], TOP[0], 0.45), lerp(LEG[1], TOP[1], 0.9))], 0.085, 10)
s.bars("steel", [(TOP[0], (0.75, 2.2, -2.0)), (TOP[1], (2.25, 2.1, -2.0))], 0.03, 8)      # back stays
for p in LEG + [(0.75, 2.2, -2.0), (2.2, 2.12, -2.0)]:
    s.box("umber", add3(p, (-0.16, -0.12, -0.2)), add3(p, (0.16, 0.08, 0.2)), 0.02)
for p in TOP:
    s.ball("umber", p, 0.12, 10)
s.cyl("hazard", (1.5, 4.25, -7.72), (1.7, 4.25, -7.72), 0.24, n=26, c=0.02)      # sheave
s.cyl("dark", (1.56, 4.25, -7.72), (1.64, 4.25, -7.72), 0.25, n=26)
for x in (1.45, 1.75):
    s.box("umber", (x - 0.02, 4.0, -7.95), (x + 0.02, 4.4, -7.5), 0.006)
s.cyl("steel", (1.4, 4.25, -7.72), (1.8, 4.25, -7.72), 0.045, n=12)
DR = (1.6, 2.72, -0.9)      # drum
s.cyl("steel", (0.98, DR[1], DR[2]), (2.22, DR[1], DR[2]), 0.24, n=24)
for k in range(17):
    s.ring("burnt", (1.08 + k * 0.065, DR[1], DR[2]), (1, 0, 0), 0.27, 0.034, 28, 6)
for x in (0.98, 2.2):
    s.cyl("robin", (x - 0.03, DR[1], DR[2]), (x + 0.03, DR[1], DR[2]), 0.44, n=30, c=0.01)
    s.loft("umber", [[(x + o, 2.12, -1.35), (x + o, 2.12, -0.45), (x + o, 2.8, -0.72), (x + o, 2.8, -1.08)] for o in ((-0.12, -0.05) if x < 1.5 else (0.05, 0.12))])
s.box("umber", (0.8, 2.1, -1.5), (2.35, 2.2, -0.3), 0.02)
s.cyl("teal", (0.86, DR[1], DR[2]), (0.36, DR[1], DR[2]), 0.21, n=22, c=0.03)      # winch motor off some other ship
for k in range(8):
    a = k * math.tau / 8
    s.box("teal", (0.42, DR[1] + 0.2 * math.sin(a) - 0.015, DR[2] + 0.2 * math.cos(a) - 0.015), (0.8, DR[1] + 0.2 * math.sin(a) + 0.03, DR[2] + 0.2 * math.cos(a) + 0.03), 0.004)
s.tube("burnt", [(1.6, 2.98, -1.05), (1.6, 4.49, -7.62)], 0.03, n=8)      # cable: drum, sheave, hook
s.tube("burnt", [(1.6, 4.4, -7.93), (1.6, 1.55, -8.75)], 0.03, n=8)
s.box("hazard", (1.47, 1.28, -8.92), (1.73, 1.6, -8.62), 0.04)
s.tube("steel", [(1.6, 1.3, -8.78), (1.6, 1.12, -8.78), (1.6, 1.04, -8.9), (1.6, 1.1, -9.02), (1.6, 1.2, -9.04)], 0.042, 0.08, 10)
for x in (1.0, 2.2):      # gantry floodlights
    s.box("dark", (x - 0.13, 4.02, -7.92), (x + 0.13, 4.24, -7.7), 0.02)
    s.box("flood", (x - 0.11, 4.04, -7.93), (x + 0.11, 4.22, -7.915), 0)
    s.bars("umber", [((x, 4.22, -7.75), (1.2 if x < 1.5 else 2.0, 4.35, -7.7))], 0.02)

# --------------------------------------------------------------------------------------------- starboard flank, fin, engine
for y, m, band, z0, z1 in ((0.92, "tank", "robin", -2.6, 3.7), (-0.42, "teal", "hazard", -2.2, 4.1)):
    parts.flank_tank(s, m, band, 3.25, y, z0, z1, (-1.6, 0.8, 3.0), 0.6)
    s.tube("copper", [(3.25, y, z1 - 0.05), (3.25, y, z1 + 0.35), (2.75, y, z1 + 0.6), (2.75, y, 6.6), (2.0, 0.3 + y * 0.4, 9.0), (1.2, 0.3 + y * 0.4, 9.7)], 0.05, 0.2, 10)
rack = (-1.6, 0.8, 3.0)
s.bars("umber", [((2.5, 1.66, z), (3.94, 1.6, z)) for z in rack] + [((3.94, 1.6, z), (3.94, -1.08, z)) for z in rack] + [((3.94, -1.08, z), (2.3, -1.15, z)) for z in rack] +
       [((3.94, y, -1.6), (3.94, y, 3.0)) for y in (1.6, 0.25, -1.08)] + [((3.94, -1.08, -1.6), (3.94, 1.6, 0.8))], 0.042, 8)
s.box("tank", (3.98, -0.02, 1.0), (4.0, 1.46, 2.85), 0.004)      # signboard
s.logo((4.004, 0.86, 1.925), 1.1, (0, PI / 2, 0))
s.text("RUDDOCK YARD", (4.003, 0.13, 1.925), 0.145, (0, PI / 2, 0))
with s.at((1.75, 2.02, 5.6), (0, 0, -0.35), 1.7):
    parts.fin(s)
s.bars("umber", [((1.0, 2.2, z), (2.55, 4.15, z)) for z in (4.4, 7.0)], 0.05)
with s.at((0, -0.125, 3.675), scale=1.5):
    parts.engine(s)

# Port flank: the salvage cage with this week's finds
cage = [(-3.8, -0.85), (-3.8, 1.3), (-2.5, 1.36), (-2.5, -0.85)]
for z in (-3.3, -1.8, -0.3, 1.2):
    s.bars("umber", [((*cage[k], z), (*cage[k + 1], z)) for k in range(2)] + [((*cage[3], z), (*cage[0], z))], 0.04, 8)
s.bars("umber", [((x, y, -3.3), (x, y, 1.2)) for x, y in ((-3.8, -0.85), (-3.8, 1.3), (-3.8, 0.2))], 0.04, 8)
s.box("grating", (-3.8, -0.88, -3.3), (-2.5, -0.83, 1.2), 0.01)
for k in range(22):      # cargo net over the lower half
    z = -3.2 + k * 0.2
    s.tube("rubber", [(-3.84, -0.85, z), (-3.86, -0.3, z + 0.03), (-3.84, 0.2, z)], 0.009, 0.1, 5)
for y in (-0.6, -0.35, -0.1):
    s.tube("rubber", [(-3.86, y, -3.3), (-3.86, y, 1.2)], 0.009, n=5)
s.turned("burnt", (-3.15, -0.8, -2.55), (-3.15, 0.45, -2.55), [(0, 0.6), (0.3, 0.55), (0.7, 0.4), (1.0, 0.22), (1.05, 0.2), (1.05, 0.16), (0.7, 0.34), (0.02, 0.55)], 30)      # an engine bell
for r, h in ((0.5, 0.42), (0.585, 0.12)):
    s.ring("copper", (-3.15, -0.8 + h, -2.55), (0, 1, 0), r, 0.035, 30, 6)
s.tank("primer", (-3.1, -0.45, -1.6), (-3.1, -0.45, 0.0), 0.36, 22)
for k, (x, z, m) in enumerate(((-3.4, 0.45, "robin"), (-2.85, 0.4, "teal"), (-3.1, 0.9, "tank"))):      # drums
    s.turned(m, (x, -0.83, z), (x, -0.08, z), [(0, 0.24), (0.02, 0.25), (0.24, 0.25), (0.26, 0.262), (0.28, 0.25), (0.48, 0.25), (0.5, 0.262), (0.52, 0.25), (0.73, 0.25), (0.75, 0.24)], 24)
for k in range(5):      # plates racked on edge
    s.cbox(("bare", "putty", "primer", "robin", "bare")[k], (-2.72 - k * 0.07, 0.42, -0.9), (0.025, 1.0 - k * 0.09, 1.3 - 0.1 * (k % 3)), 0.004, (0.02 * k, 0, 0.05))
s.tube("steel", [(-3.55, 0.35, -1.7), (-3.55, 0.35, 0.2)], 0.05, n=10)
s.tube("copper", [(-3.42, 0.32, -1.6), (-3.42, 0.32, 0.6)], 0.035, n=10)

# Roof: sensors, deflector, floodlight mast, rescue rafts, salvage on the rack
s.cyl("umber", (-1.2, 2.18, -1.9), (-1.2, 2.75, -1.9), 0.09, n=14)
with s.at((-1.2, 3.1, -1.9), (0.25, 0.5, 0)):
    s.turned("tank", (0, 0, 0.2), (0, 0, -0.4), [(0, 0.1), (0.03, 0.26), (0.13, 0.48), (0.27, 0.6), (0.285, 0.57), (0.15, 0.44), (0.07, 0.0)], 32)
    s.cyl("umber", (0, 0, 0.2), (0, 0, 0.45), 0.13, n=14, c=0.02)
    s.bars("steel", [((0.52 * math.cos(a), 0.52 * math.sin(a), -0.02), (0, 0, -0.42)) for a in (0.5, 2.6, 4.7)], 0.01)
    s.cyl("dark", (0, 0, -0.4), (0, 0, -0.5), 0.05, 0.03, 10)
s.bars("umber", [((-1.2, 2.7, -1.9), (-1.25, 3.0, -1.72))], 0.06)
s.turned("tank", (-0.9, 2.18, -3.4), (-0.9, 2.5, -3.4), [(0, 0.42), (0.1, 0.42), (0.24, 0.3), (0.3, 0.0)], 26)
for k in range(2):      # raft canisters
    z = 1.6 + k * 1.35
    s.tank("robin", (-1.5, 2.55, z - 0.55), (-1.5, 2.55, z + 0.55), 0.3, 22, 0.35)
    for dz in (-0.3, 0.3):
        s.ring("umber", (-1.5, 2.55, z + dz), (0, 0, 1), 0.305, 0.015, 22, 6)
        s.box("umber", (-1.7, 2.18, z + dz - 0.04), (-1.3, 2.34, z + dz + 0.04), 0.01)
    s.text("RAFT", (-1.5 - 0.306, 2.55, z), 0.16, (0, -PI / 2, 0), "chalk")
s.bars("umber", [((-0.7, 2.4, z), (0.6, 2.4, z)) for z in (0.8, 1.9, 3.0, 4.1)] + [((x, 2.4, 0.8), (x, 2.4, 4.1)) for x in (-0.7, 0.6)] + [((x, 2.18, z), (x, 2.4, z)) for x in (-0.68, 0.58) for z in (0.8, 1.9, 3.0, 4.1)], 0.025)
s.box("ply", (-0.6, 2.42, 0.95), (0.2, 2.8, 1.8), 0.015)
s.loft("canvas", [[(-0.05 + dx * f, y, 2.75 + dz * f) for dx, dz in ((0.6, -0.5), (0.62, 0.1), (0.5, 0.6), (-0.1, 0.65), (-0.58, 0.5), (-0.62, 0), (-0.55, -0.55), (0.1, -0.6))] for y, f in ((2.42, 1.0), (2.62, 1.04), (2.85, 0.9), (2.93, 0.55))], smooth=70)
for k, m in enumerate(("teal", "robin", "robin", "primer")):
    s.box(m, (-0.6 + k * 0.27, 2.42, 3.55), (-0.37 + k * 0.27, 2.92, 3.95), 0.03)
s.tube("steel", [(-2.0, 2.0, 0.2), (-2.0, 4.9, 0.35)], 0.014)
s.tube("steel", [(-1.85, 2.0, 0.45), (-1.85, 3.9, 0.6)], 0.011)
s.cyl("umber", (-1.9, 2.1, 5.4), (-1.9, 3.5, 5.4), 0.05, 0.04, 12)      # mast light looking down at the hatch
s.box("dark", (-2.15, 3.35, 5.2), (-1.8, 3.55, 5.6), 0.02)
s.box("flood", (-2.16, 3.37, 5.23), (-2.145, 3.5, 5.57), 0)
s.tube("copper", [(-0.95, 2.25, -4.9), (-0.95, 2.25, 6.3), (-0.8, 1.95, 7.2), (-0.8, 1.93, 8.9), (-0.7, 1.3, 9.7)], 0.04, 0.2)
s.tube("rubber", [(-1.08, 2.25, -4.9), (-1.08, 2.25, 6.3), (-0.95, 1.95, 7.2), (-0.95, 1.93, 8.9), (-0.85, 1.2, 9.7)], 0.045, 0.2)
for z in (-4.4, -2.6, -0.8, 1.2, 3.8, 5.8):
    s.box("steel", (-1.16, 2.18, z - 0.05), (-0.88, 2.31, z + 0.05))


# Patches and doublers
def side_plate(m, x, y0, y1, z0, z1, t=0.02):
    q = [(x, y0, z1), (x, y0 + 0.02, z0), (x, y1, z0 + 0.02), (x, y1 - 0.02, z1)] if x > 0 else [(x, y0, z0), (x, y0 + 0.02, z1), (x, y1, z1 - 0.02), (x, y1 - 0.02, z0)]
    s.plate(m, q, t, "steel")


side_plate("primer", 2.55, 0.0, 1.5, -4.9, -3.6)
side_plate("bare", 2.55, -0.6, 0.6, 4.95, 6.2)
side_plate("teal", -2.55, 0.4, 1.4, 5.1, 6.2)
side_plate("bare", 2.25, -0.3, 0.9, 7.3, 8.6)
side_plate("primer", -4.4, -0.53, 0.08, -6.3, -5.3)
top_plate = lambda m, x0, x1, z0, z1: s.plate(m, [(x0, 2.2, z1), (x1, 2.2, z1), (x1, 2.2, z0), (x0, 2.2, z0)], 0.02, "steel")
top_plate("teal", 0.8, 1.9, 0.6, 2.0)
top_plate("bare", 0.9, 1.7, 2.3, 3.2)
top_plate("primer", -0.5, 0.4, -4.6, -3.7)
lean = lambda y: -4.4 + 0.08 * (y - 0.2) / 1.3
s.plate("tank", [(lean(0.36), 0.36, -6.4), (lean(0.36), 0.36, -5.32), (lean(1.36), 1.36, -5.32), (lean(1.36), 1.36, -6.4)], 0.018, "steel")
s.logo((lean(0.86) - 0.022, 0.86, -5.86), 0.92, (-0.0615, -PI / 2, 0))
s.text("BOLLARD", (-4.403, 0.0, -7.35), 0.21, (0, -PI / 2, 0))
s.text("RUDDOCK YARD", (PODX, -0.375, -9.425), 0.13, (0, PI, 0), "chalk")
s.text("RESCUE", (-4.063, 1.6, 3.4), 0.2, (0, -PI / 2, 0), "chalk")
s.text("He-3 / D", (3.856, 0.92, 0.2), 0.12, (0, PI / 2, 0), "chalk")
s.text("STILL NOT YOURS", (3.856, -0.42, 0.2), 0.055, (0, PI / 2, 0))
s.text("25 t", (2.0, 0.25, -8.51), 0.12, (0, PI / 2, 0))

# Under the hull, thrusters, legs, gun, lights
for x in (-0.9, 0.9):
    s.box("umber", (x - 0.09, -1.45, -5.0), (x + 0.09, -1.32, 6.3), 0.02)
s.plate("primer", [(-0.8, -1.35, 2.2), (0.8, -1.35, 2.2), (0.8, -1.35, 4.8), (-0.8, -1.35, 4.8)], 0.03, "steel")
for at, base in (((-4.55, 1.72, -7.6), (-4.1, 1.66, -7.6)), ((2.85, 1.45, -8.0), (2.45, 1.05, -7.5)), ((-2.75, 1.5, 7.2), (-2.1, 1.3, 7.2)), ((2.8, -1.25, 6.9), (2.0, -0.9, 6.9)), ((-2.75, -0.95, 7.2), (-2.0, -0.8, 7.2)), ((2.7, -1.0, -7.5), (2.4, -0.6, -7.5))):
    with s.at(at, scale=1.35):
        parts.thrusters(s, (0, 0, 0) if at[0] < 0 else (1e-6, 0, 0), mul3(sub3(base, at), 1 / 1.35))
for x, z, hx, hy in ((-3.4, -7.6, -3.0, -0.95), (-0.9, -7.6, -1.3, -0.95), (2.1, -7.3, 1.7, -0.7), (-2.7, -0.6, -1.7, -1.15), (2.7, -0.6, 1.7, -1.15), (-2.6, 6.0, -1.7, -1.15), (2.6, 6.0, 1.7, -1.15)):
    parts.leg(s, x, z, hx, hy)
s.box("umber", (-2.4, -1.42, -7.4), (-1.9, -1.08, -5.9), 0.03)      # AC-20 under the wheelhouse
s.cyl("dark", (-2.15, -1.3, -7.35), (-2.15, -1.3, -7.95), 0.085, n=14, c=0.01)
s.cyl("steel", (-2.15, -1.3, -7.9), (-2.15, -1.3, -8.85), 0.038, n=12)
s.cyl("dark", (-2.15, -1.3, -8.82), (-2.15, -1.3, -9.0), 0.06, n=12, c=0.01)
s.box("red_lamp", (-4.47, 0.24, -5.24), (-4.38, 0.32, -5.12), 0)
s.box("green_lamp", (3.96, 1.56, -1.68), (4.03, 1.68, -1.54), 0)
s.box("flood", (-0.06, 1.9, 8.9), (0.06, 1.97, 8.98), 0)
s.box("amber_lamp", (1.54, 4.5, -7.78), (1.66, 4.6, -7.66), 0.02)

# --------------------------------------------------------------------------------------------- wheelhouse
P1, P2 = -3.1, -1.2      # pilot, winch operator
SEATZ = -6.9
tilt = -0.437
with s.inside():
    glare = lambda y: parts.ring(parts.outline(PODX, PODW, TUCK), y)[3:7]
    with s.at((0, 0, AFT)):
        s.loft("dark", [glare(y) + [(-0.2, y, -4.3), (-4.2, y, -4.3)] for y in (0.13, 0.17)])
        s.tube("leather", [(-4.2, 0.16, -4.31), (-0.2, 0.16, -4.31)], 0.035)
        s.loft("sage", [[(x, 0.13, -4.42), (x, 0.13, -4.33), (x, -0.32, -4.12), (x, -0.4, -4.16), (x, -0.4, -4.5)] for x in (-4.19, -0.21)])
        for x, n in ((-4.05, 0.4), (-2.32, 1.9), (-2.17, 0.9), (-2.02, 2.6), (-0.33, 1.4)):
            parts.gauge(s, (x, 0.04, -4.288), (tilt, 0, 0), n)
        for k in range(26):
            if k % 6 != 5:
                with s.at((-3.72 + k * 0.125, -0.262, -4.147), (tilt, 0, 0)):
                    s.cyl("steel", (0, 0, 0), (0, 0, 0.012), 0.014, n=8)
                    s.cyl("robin" if k % 7 == 3 else "chalk", (0, 0, 0.01), (0, 0.012 * (-1) ** k, 0.04), 0.005, 0.007, 6)
        for x in (P1, P2):      # overhead panels
            s.box("sage", (x - 0.55, CP - 0.1, -4.15), (x + 0.55, CP, -3.5), 0.02)
            for i in range(9):
                for j in range(3):
                    a, z = x - 0.42 + i * 0.105, -4.0 + j * 0.18
                    s.box("dark", (a - 0.03, CP - 0.108, z - 0.05), (a + 0.03, CP - 0.099, z + 0.05), 0)
                    s.box("robin" if (i * 5 + j * 3) % 11 == 0 else "hazard" if (i + j * 2) % 7 == 0 else "chalk", (a - 0.012, CP - 0.125, z - 0.02), (a + 0.012, CP - 0.1, z + 0.015), 0.003)
        for x0, x1 in ((-4.2, -3.72), (-2.5, -1.8), (-0.62, -0.2)):      # consoles
            s.loft("sage", [[(x, D, -4.2), (x, 0.0, -4.2), (x, 0.05, -4.12), (x, 0.05, -3.1), (x, -0.05, -2.95), (x, D, -2.95)] for x in (x0, x1)])
        for dx in (P1 + 1.2, P2 + 1.2):
            with s.at((dx, 0, 0)):
                parts.seat(s)
                parts.throttle(s)
                parts.stick(s)
        for x0, x1 in ((-4.12, -3.8), (-2.42, -2.1), (-0.54, -0.26)):
            s.box("leather", (x0, 0.05, -3.24), (x1, 0.085, -3.02), 0.015)
        for k in range(4):      # winch levers on the centre console: haul, brake, slew, claw
            x = -2.36 + k * 0.14
            s.box("dark", (x - 0.035, 0.048, -3.98), (x + 0.035, 0.056, -3.72), 0)
            s.tube("steel", [(x, 0.05, -3.85), (x, 0.2, -3.9 + 0.05 * (k % 3))], 0.009, n=6)
            s.ball(("robin", "hazard", "chalk", "robin")[k], (x, 0.215, -3.905 + 0.05 * (k % 3)), 0.024, 10)
        s.ring("steel", (-0.3, 0.12, -3.62), (0, 1, 0), 0.045, 0.006, 16, 6)
        s.turned("enamel", (-0.3, 0.055, -3.62), (-0.3, 0.15, -3.62), [(0, 0.036), (0.095, 0.04), (0.095, 0.036), (0.02, 0.033), (0.02, 0)], 18)
        with s.at((PODX - 0.3, 0.175, -4.5), (0, 0.4, 0), 1.0):      # the tin robin
            s.tank("ply", (0, 0.035, 0.05), (0, 0.06, -0.055), 0.032, 12, 0.9)
            s.ball("robin", (0, 0.052, -0.035), 0.027, 10)
            s.ball("ply", (0, 0.092, -0.035), 0.021, 10)
            s.cyl("dark", (0, 0.092, -0.055), (0, 0.09, -0.072), 0.005, 0.001, 6)
        for z in (-3.38, -2.55, -1.85):
            s.box("umber", (-4.2, CP - 0.06, z - 0.035), (-0.2, CP, z + 0.035), 0.01)
        for x in (-3.9, -2.15, -0.5):
            s.box("strip", (x - 0.025, CP - 0.03, -3.2), (x + 0.025, CP, -1.9), 0)
        s.tube("copper", [(-4.17, CP - 0.12, -4.2), (-4.17, CP - 0.12, -1.65)], 0.022)
        s.tube("rubber", [(-4.17, CP - 0.2, -4.0), (-4.17, CP - 0.2, -1.65)], 0.018)
        s.tube("hazard", [(-0.22, 1.0, -2.8), (-0.3, 1.0, -2.8), (-0.3, 1.0, -1.95), (-0.22, 1.0, -1.95)], 0.016, 0.04)
        s.cbox("paper", (-3.2, 0.75, -1.592), (0.7, 0.5, 0.006), 0)      # system chart on the bulkhead
        for r in (0.06, 0.12, 0.19):
            s.ring("robin", (-3.2, 0.75, -1.598), (0, 0, 1), r, 0.002, 28, 4)
W("ChartLocker", (-4.2, D, -6.05), (-3.7, 0.0, -5.42), "ply")
for x in (P1, P2):
    W("SeatBody", (x - 0.26, D, -6.95), (x + 0.26, 0.6, -6.4), "dark", hidden=True)
for x0, x1 in ((-4.2, -3.72), (-2.5, -1.8), (-0.62, -0.2)):
    W("Console", (x0, D, -7.8), (x1, 0.05, -6.55), "dark", hidden=True)
W("InstrumentPanel", (-4.2, -0.4, -8.15), (-0.2, 0.15, -7.72), "dark", hidden=True)


# --------------------------------------------------------------------------------------------- mess and recovery bay
def berth(x0, x1, y, z0, z1, m, head=1):
    """A made-up bunk: board, mattress, blanket, pillow at the z0 (head = 1) or z1 end, leeboard towards the aisle."""
    aisle = x0 if x0 > 0 else x1
    wall = x1 if x0 > 0 else x0
    k = -1 if x0 > 0 else 1      # from the wall towards the aisle
    s.box("ply", (x0, y - 0.05, z0), (x1, y, z1), 0.006)
    s.box("wool", (x0 + 0.02, y, z0 + 0.02), (x1 - 0.02, y + 0.12, z1 - 0.02), 0.04)
    a, b = (z0 + 0.55, z1 - 0.03) if head > 0 else (z0 + 0.03, z1 - 0.55)
    zs = [a + (b - a) * i / 5 for i in range(6)]
    s.loft(m, [[(aisle - k * 0.005, y + 0.02, z), (aisle - k * 0.005, y + 0.12 + 0.012 * (i % 2), z), (aisle - k * 0.12, y + 0.16 + 0.012 * (i % 2), z), (wall + k * 0.12, y + 0.16, z), (wall + k * 0.02, y + 0.12, z), (wall + k * 0.02, y + 0.02, z)] for i, z in enumerate(zs)], smooth=60)
    c = (x0 + x1) / 2, (z0 + 0.3 if head > 0 else z1 - 0.3)
    s.loft("wool", [[(c[0] + x * f, h, c[1] + z * f) for x, z in ((0.27, -0.12), (0.29, 0), (0.27, 0.13), (0, 0.15), (-0.27, 0.13), (-0.29, 0), (-0.27, -0.12), (0, -0.14))] for h, f in ((y + 0.11, 0.8), (y + 0.16, 1), (y + 0.21, 0.96), (y + 0.24, 0.6))], smooth=80)
    s.box("umber", (aisle - 0.012, y - 0.05, z0 + 0.6), (aisle + 0.012, y + 0.22, z1 - 0.15), 0.006)


def strips(z0, z1, half=2.2):
    for sx in (-1, 1):
        s.loft("cream", [[(sx * half, C - 0.3, z), (sx * (half - 0.3), C, z), (sx * half, C, z)] for z in (z0, z1)])
        n = max(1, round((z1 - z0) / 2.4))
        for k in range(n):
            a, b = z0 + (z1 - z0) * (k + 0.12) / n, z0 + (z1 - z0) * (k + 0.88) / n
            s.cbox("strip", (sx * (half - 0.165), C - 0.165, (a + b) / 2), (0.055, 0.012, b - a), 0, (0, 0, sx * -0.785))


# solid furniture
W("GalleyCounter", (1.6, D, -4.95), (2.2, 0.22, -2.65), "sage")
W("GalleyTop", (1.56, 0.22, -5.0), (2.2, 0.26, -2.6), "ply")
W("GalleyCabinet", (1.85, 0.88, -4.95), (2.2, 1.35, -2.65), "sage")
W("MessBenchFwd", (-2.2, D, -4.3), (-1.1, -0.2, -3.85), "ply")
W("MessBenchAft", (-2.2, D, -2.55), (-1.1, -0.2, -2.1), "ply")
W("MessTable", (-2.2, 0.08, -3.65), (-1.15, 0.12, -2.75), "ply")
W("WashroomFwd", (-2.2, D, -1.75), (-1.15, C, -1.68), "sage")
W("WashroomSide", (-1.22, D, -1.68), (-1.15, C, 0.1), "sage")
W("CrewBunkBase", (1.35, D, -2.4), (2.2, -0.3, 0.08), "ply")
W("CrewBunkUpper", (1.35, 0.55, -2.4), (2.2, 0.62, 0.08), "ply", hidden=True)
W("CrewBunkEnd", (1.35, D, -2.45), (2.2, 1.3, -2.4), "ply")
W("RescueBunkFwd", (1.4, D, 0.45), (2.2, -0.2, 2.45), "sage")
W("RescueBunkAft", (1.4, D, 2.75), (2.2, -0.2, 4.75), "sage")
W("RescueBunkUpper", (1.4, 0.6, 0.45), (2.2, 0.68, 4.75), "ply", hidden=True)
W("MedicalBench", (-2.2, D, 0.45), (-1.45, 0.12, 2.35), "primer")
W("SuitRack", (-2.2, D, 4.6), (-1.55, 1.35, 5.75), "sage")
W("ToolChest", (1.55, D, 5.0), (2.2, 0.35, 6.15), "robin")
W("LifeSupportCase", (-1.8, D, 7.2), (-1.15, 0.6, 8.6), "primer")
W("BreakerCabinet", (1.3, D, 6.7), (1.8, 1.3, 7.7), "umber")
W("SpareRack", (1.25, D, 7.95), (1.8, -0.1, 8.85), "ply")
with s.inside():
    strips(-5.18, 0.08); strips(0.32, 6.23)
    for z in (-3.45, -1.0, 1.6, 3.4, 5.2):
        s.box("umber", (-1.9, C - 0.08, z - 0.05), (1.9, C, z + 0.05), 0.012)
    s.cyl("bare", (0.95, C - 0.13, -5.2), (0.95, C - 0.13, 6.2), 0.11, n=18)
    for z in (-4.4, -2.4, -0.4, 1.0, 2.6, 4.4, 5.8):
        s.ring("umber", (0.95, C - 0.13, z), (0, 0, 1), 0.113, 0.011, 18, 6)
    for x, m, r in ((0.68, "copper", 0.025), (0.61, "copper", 0.025), (0.54, "rubber", 0.018), (-1.3, "robin", 0.022)):
        s.tube(m, [(x, C - 0.05, -5.2), (x, C - 0.05, 6.2)], r)
    s.box("foil", (-1.1, C - 0.02, -3.38), (0.45, C, -1.07), 0.01)
    # galley
    s.box("dark", (1.7, 0.255, -4.75), (2.12, 0.275, -4.2), 0.006)
    for z in (-4.61, -4.34):
        s.ring("burnt", (1.91, 0.28, z), (0, 1, 0), 0.08, 0.008, 20, 6); s.ring("burnt", (1.91, 0.28, z), (0, 1, 0), 0.04, 0.008, 16, 6)
        s.cyl("chalk", (1.595, 0.16, z), (1.575, 0.16, z), 0.02, n=12)
    s.turned("enamel", (1.91, 0.285, -4.61), (1.91, 0.52, -4.61), [(0, 0.11), (0.02, 0.12), (0.17, 0.12), (0.18, 0.123), (0.19, 0.1), (0.21, 0.02), (0.235, 0.02), (0.235, 0)], 24)      # stew pot
    s.turned("robin", (1.91, 0.285, -4.34), (1.91, 0.45, -4.34), [(0, 0.085), (0.02, 0.095), (0.09, 0.085), (0.13, 0.05), (0.14, 0.012), (0.165, 0.014), (0.165, 0)], 24)      # kettle
    s.tube("robin", [(1.84, 0.34, -4.34), (1.78, 0.37, -4.34), (1.76, 0.42, -4.34)], 0.013, 0.02, 8)
    s.tube("ply", [(1.84, 0.4, -4.34), (1.84, 0.49, -4.34), (1.98, 0.49, -4.34), (1.98, 0.4, -4.34)], 0.008, 0.04, 6)
    s.box("bare", (1.7, 0.256, -3.4), (2.1, 0.266, -2.85), 0.004); s.box("dark", (1.74, 0.26, -3.36), (2.06, 0.269, -2.89), 0)
    s.tube("bare", [(2.13, 0.26, -3.12), (2.13, 0.5, -3.12), (1.96, 0.5, -3.12), (1.96, 0.44, -3.12)], 0.012, 0.05)
    s.box("ply", (1.72, 0.26, -4.05), (2.0, 0.28, -3.6), 0.006)      # bread board, loaf, knife
    s.tank("leather", (1.86, 0.33, -4.0), (1.86, 0.33, -3.76), 0.06, 14, 0.7)
    s.box("bare", (1.78, 0.281, -3.72), (1.8, 0.284, -3.5), 0)
    s.box("ply", (1.85, 0.85, -4.95), (2.2, 0.88, -2.65), 0.004)
    for k in range(7):
        s.turned(("enamel", "chalk", "robin", "teal")[k % 4], (1.95, 0.75, -4.7 + k * 0.14), (1.95, 0.84, -4.7 + k * 0.14), [(0, 0.034), (0.085, 0.037), (0.085, 0.033), (0.01, 0.03), (0.01, 0)], 16)
    for k in range(4):
        z = -4.95 + 0.575 * (k + 0.5)
        s.box("umber", (1.593, D + 0.05, z + 0.285), (1.6, 0.12, z + 0.291), 0); s.box("umber", (1.843, 0.9, z + 0.285), (1.85, 1.33, z + 0.291), 0)
        s.box("steel", (1.575, -0.05, z + 0.2), (1.6, 0.06, z + 0.215), 0.003); s.box("steel", (1.825, 0.95, z + 0.2), (1.85, 1.06, z + 0.215), 0.003)
    for k in range(5):      # jars at the back of the counter
        s.cyl("glass", (2.13, 0.26, -4.05 + k * 0.09), (2.13, 0.38, -4.05 + k * 0.09), 0.036, n=14)
        s.cyl(("ply", "leaf", "robin", "chalk", "leather")[k], (2.13, 0.263, -4.05 + k * 0.09), (2.13, 0.31 + 0.013 * (k % 3), -4.05 + k * 0.09), 0.031, n=12)
        s.cyl("bare", (2.13, 0.38, -4.05 + k * 0.09), (2.13, 0.4, -4.05 + k * 0.09), 0.037, n=14)
    # mess table: padded benches, bowls, cards, a lamp over it
    for z0, z1, back in ((-4.3, -3.85, -4.28), (-2.55, -2.1, -2.12)):
        s.box("leather", (-2.18, -0.2, z0 + 0.01), (-1.11, -0.1, z1 - 0.01), 0.03)
        s.box("leather", (-2.18, 0.0, back - 0.05), (-1.11, 0.5, back + 0.05), 0.03)
        s.bars("umber", [((x, -0.15, back), (x, 0.45, back)) for x in (-1.95, -1.35)], 0.02)
    s.cyl("umber", (-1.35, D, -3.2), (-1.35, 0.08, -3.2), 0.045, n=12)
    s.turned("enamel", (-1.85, 0.12, -3.42), (-1.85, 0.19, -3.42), [(0, 0.04), (0.06, 0.09), (0.06, 0.084), (0.01, 0.035), (0.01, 0)], 20)
    s.turned("chalk", (-1.5, 0.12, -2.98), (-1.5, 0.215, -2.98), [(0, 0.036), (0.095, 0.04), (0.095, 0.036), (0.02, 0.033), (0.02, 0)], 18)
    for k, (x, z, a) in enumerate(((-1.62, -3.3, 0.3), (-1.55, -3.25, 0.1), (-1.48, -3.28, -0.2), (-1.8, -3.0, 0.9), (-1.72, -3.12, 0.0))):
        s.cbox("paper" if k < 4 else "robin", (x, 0.123 + 0.0012 * k, z), (0.062, 0.001, 0.09), 0, (0, a, 0))
    s.tube("dark", [(-1.65, C, -3.2), (-1.65, 1.08, -3.2)], 0.006, n=6)
    s.turned("teal", (-1.65, 1.1, -3.2), (-1.65, 0.93, -3.2), [(0, 0.02), (0.03, 0.05), (0.15, 0.17), (0.15, 0.162), (0.05, 0.045), (0.05, 0)], 24)
    s.ball("lamp", (-1.65, 0.98, -3.2), 0.035, 12)
    s.cbox("paper", (-2.196, 0.8, -3.2), (0.005, 0.5, 0.75), 0)      # pinned photographs and a flag of patches
    for k in range(6):
        s.cbox(("teal", "robin", "leather", "canvas", "enamel", "ply")[k], (-2.192, 0.9 - 0.2 * (k // 3), -3.42 + 0.22 * (k % 3)), (0.004, 0.13, 0.17), 0, (0.05 * (-1) ** k, 0, 0))
    # crew bunks and their curtain rail, books, boots; washroom door
    berth(1.38, 2.18, -0.25, -2.38, 0.06, "quilt"); berth(1.38, 2.18, 0.6, -2.38, 0.06, "canvas")
    s.box("ply", (1.35, 0.55, 0.05), (1.4, 0.95, 0.08), 0.004)
    s.bars("umber", [((1.37, D, 0.06), (1.37, C, 0.06))], 0.02)
    s.tube("steel", [(1.36, 0.6, -1.2), (1.3, 0.6, -1.2), (1.3, -0.35, -1.2)], 0.012, 0.03); s.tube("steel", [(1.36, 0.6, -0.9), (1.3, 0.6, -0.9), (1.3, -0.35, -0.9)], 0.012, 0.03)
    s.bars("steel", [((1.3, y, -1.2), (1.3, y, -0.9)) for y in (-0.2, 0.05, 0.3)], 0.01)
    for y in (0.25, 1.1):
        s.ball("lamp", (2.12, y, -2.2), 0.025, 10); s.turned("umber", (2.19, y + 0.03, -2.2), (2.08, y, -2.2), [(0, 0.03), (0.05, 0.03), (0.1, 0.05), (0.1, 0.045), (0.03, 0)], 14)
    z = -1.7
    for k in range(9):
        w = 0.024 + 0.01 * (k * 7 % 4)
        s.box(("teal", "robin", "paper", "canvas", "leather")[k * 3 % 5], (2.04, 0.36, z), (2.17, 0.5 + 0.01 * (k * 5 % 4), z + w), 0.003); z += w + 0.002
    s.box("ply", (2.02, 0.34, -1.75), (2.2, 0.36, -1.2), 0.004)
    s.box("umber", (-1.148, D + 0.04, -1.3), (-1.142, 1.3, -1.294), 0); s.box("umber", (-1.148, D + 0.04, -0.6), (-1.142, 1.3, -0.594), 0); s.box("umber", (-1.148, 1.294, -1.3), (-1.142, 1.3, -0.594), 0)
    s.tube("steel", [(-1.15, 0.2, -0.68), (-1.1, 0.2, -0.68), (-1.1, 0.36, -0.68), (-1.15, 0.36, -0.68)], 0.008, 0.02, 6)
    for k in range(5):
        s.box("dark", (-1.148, -0.5 + k * 0.035, -1.1), (-1.14, -0.485 + k * 0.035, -0.8), 0)
    for x, z in ((1.2, -2.15), (1.06, -2.12)):
        s.box("dark", (x - 0.05, D, z - 0.14), (x + 0.05, D + 0.09, z + 0.12), 0.03); s.cyl("leather", (x, D + 0.07, z + 0.06), (x, D + 0.3, z + 0.07), 0.058, 0.066, 14)
    s.box("quilt", (-0.55, D, -4.3), (0.75, D + 0.012, -2.2), 0.004)
    for z in (-4.15, -4.0, -2.5, -2.35):
        s.box("wool", (-0.552, D + 0.001, z - 0.03), (0.752, D + 0.0135, z + 0.03), 0.002)
    # recovery bay: four rescue berths, medical bench with drip stand and locker, suits, chest, jump seats
    for z0, z1 in ((0.47, 2.43), (2.77, 4.73)):
        berth(1.42, 2.18, -0.15, z0, z1, "wool"); berth(1.42, 2.18, 0.65, z0, z1, "wool")
        for z in (z0 + 0.7, z1 - 0.35):      # straps
            for y in (0.0, 0.8):
                s.tube("robin", [(1.41, y - 0.1, z), (1.41, y + 0.035, z), (1.52, y + 0.045, z), (2.05, y + 0.035, z), (2.17, y - 0.05, z)], 0.012, 0.03, 6)
    s.bars("umber", [((1.42, D, z), (1.42, C, z)) for z in (0.45, 2.45, 2.75, 4.75)], 0.025, 8)
    s.box("umber", (1.4, 0.55, 2.45), (2.2, 0.68, 2.75), 0.01)
    for k in range(4):
        s.text(str(k + 1), (1.393, (0.44, -0.4)[k % 2], 1.45 + 2.3 * (k // 2)), 0.13, (0, -PI / 2, 0), "chalk")
        s.cyl("chalk", (2.19, (1.2, 0.35)[k % 2], 0.62 + 2.3 * (k // 2)), (2.12, (1.2, 0.35)[k % 2], 0.62 + 2.3 * (k // 2)), 0.05, 0.035, 14)      # oxygen masks on their hooks
        s.tube("rubber", [(2.15, (1.15, 0.3)[k % 2], 0.62 + 2.3 * (k // 2)), (2.15, (0.98, 0.13)[k % 2], 0.7 + 2.3 * (k // 2)), (2.18, (1.1, 0.25)[k % 2], 0.85 + 2.3 * (k // 2))], 0.01, 0.06, 6)
    s.box("leather", (-2.18, 0.12, 0.47), (-1.47, 0.2, 2.33), 0.03)
    s.loft("wool", [[(-1.82 + x * f, y, 0.72 + z * f) for x, z in ((0.24, -0.12), (0.26, 0), (0.24, 0.13), (-0.24, 0.13), (-0.26, 0), (-0.24, -0.12))] for y, f in ((0.19, 0.85), (0.24, 1), (0.28, 0.6))], smooth=80)
    s.box("tank", (-2.2, 0.72, 0.75), (-1.96, 1.25, 1.95), 0.012)
    for z in (1.35,):
        s.box("umber", (-1.961, 0.74, z - 0.003), (-1.955, 1.23, z + 0.003), 0); s.box("steel", (-1.96, 0.92, z + 0.04), (-1.935, 1.05, z + 0.055), 0.003)
    s.tube("steel", [(-1.4, D, 2.2), (-1.4, 1.2, 2.2), (-1.55, 1.25, 2.2)], 0.012, 0.05)
    s.box("glass", (-1.6, 0.95, 2.17), (-1.5, 1.2, 2.23), 0.01); s.tube("rubber", [(-1.55, 0.95, 2.2), (-1.55, 0.6, 2.15), (-1.7, 0.3, 1.9)], 0.005, 0.1, 5)
    s.turned("lamp", (-1.7, C - 0.32, 1.4), (-1.7, C - 0.335, 1.4), [(0, 0.12), (0.015, 0.12)], 20); s.turned("umber", (-1.7, C - 0.2, 1.4), (-1.7, C - 0.32, 1.4), [(0, 0.04), (0.1, 0.15), (0.12, 0.15)], 20)
    s.bars("umber", [((-1.7, C, 1.4), (-1.7, C - 0.2, 1.4))], 0.02)
    for k in range(3):      # suit lockers' doors: helmets behind a mesh top
        z = 4.6 + 0.383 * k
        s.box("umber", (-1.552, D + 0.05, z + 0.38), (-1.543, 1.32, z + 0.386), 0)
        s.box("dark", (-1.55, 0.72, z + 0.06), (-1.542, 1.2, z + 0.32), 0)
        s.ball("tank", (-1.62, 0.92, z + 0.19), 0.125, 16); s.ball("amber_lamp", (-1.56, 1.26, z + 0.19), 0.012, 8)
        s.box("steel", (-1.555, 0.1, z + 0.3), (-1.53, 0.24, z + 0.32), 0.004)
    for k in range(5):
        y = D + 0.1 + k * 0.17
        s.box("umber", (1.545, y + 0.14, 5.02), (1.552, y + 0.146, 6.13), 0); s.box("steel", (1.525, y + 0.05, 5.45), (1.55, y + 0.07, 5.7), 0.004)
    s.box("rubber", (1.56, 0.35, 5.02), (2.19, 0.36, 6.13), 0.003)
    s.cyl("bare", (1.85, 0.36, 5.3), (1.85, 0.52, 5.3), 0.1, n=18, c=0.01); s.ring("steel", (1.8, 0.375, 5.75), (0, 1, 0), 0.09, 0.012, 20, 6)
    s.box("ply", (2.185, 0.6, 5.0), (2.2, 1.25, 6.15), 0.003)
    for k in range(6):
        z = 5.12 + 0.18 * k
        s.cyl(("robin", "ply")[k % 2], (2.17, 1.12, z), (2.17, 0.98, z), 0.016, n=8, c=0.004); s.cyl("steel", (2.17, 0.98, z), (2.17, 0.76 - 0.02 * (k % 3), z), 0.007, n=6)
    s.box("umber", (-1.39, -0.25, 6.16), (-0.91, 0.65, 6.25), 0.015)      # folded jump seat on the aft bulkhead
    s.box("leather", (-1.36, -0.2, 6.1), (-0.94, 0.2, 6.17), 0.03)
    s.box("umber", (-0.55, D, 2.85), (0.55, D + 0.008, 3.95), 0.003); s.box("tread", (-0.5, D, 2.9), (0.5, D + 0.013, 3.9), 0.003)      # hold hatch
    s.tube("hazard", [(-0.12, D, 3.8), (-0.12, D + 0.03, 3.8), (0.12, D + 0.03, 3.8), (0.12, D, 3.8)], 0.008, 0.02, 6)
    for x in (-0.9, 0.9):      # stretcher rails
        s.box("hazard", (x - 0.03, D, 0.4), (x + 0.03, D + 0.012, 6.2), 0.003)
    # airlock: bench, bottles, stretcher on the wall, surrounds
    for x in (-2.187, -2.363):
        s.box("robin", (x - 0.013, D, 2.66), (x + 0.013, 1.44, 2.75), 0.006); s.box("robin", (x - 0.013, D, 4.05), (x + 0.013, 1.44, 4.14), 0.006); s.box("robin", (x - 0.013, 1.35, 2.66), (x + 0.013, 1.44, 4.14), 0.006)
    s.bars("steel", [((-3.75, y, 4.64), (-2.5, y, 4.64)) for y in (0.25, 0.75)], 0.018, 8); s.box("canvas", (-3.6, 0.27, 4.63), (-2.65, 0.73, 4.65), 0.004)
    s.box("umber", (-3.8, -0.22, 2.11), (-3.0, -0.18, 2.42), 0.01)
    for k in range(3):
        s.tank(("teal", "tank", "robin")[k], (-3.7 + k * 0.2, D + 0.02, 4.6), (-3.7 + k * 0.2, 0.12, 4.6), 0.08, 14)
    for z in (2.6, 4.2):
        s.box("strip", (-3.5, C - 0.03, z - 0.08), (-2.8, C, z + 0.08), 0)
    # engineering: life support, breakers, pipe wall, spares
    for sx in (-1, 1):
        s.box("strip", (sx * 1.2 - 0.03, C - 0.03, 6.8), (sx * 1.2 + 0.03, C, 8.5), 0)
    s.tank("tank", (-1.5, 0.8, 7.3), (-1.5, 0.8, 8.5), 0.19, 20)
    for z in (7.5, 8.3):
        s.tube("copper", [(-1.5, 0.95, z), (-1.5, 1.2, z), (-1.78, 1.2, z)], 0.02, 0.05)
    for k in range(9):
        s.box("dark", (-1.152, -0.45 + k * 0.05, 7.4), (-1.143, -0.425 + k * 0.05, 7.95), 0)
    with s.at((-1.15, 0.35, 8.25), (0, PI / 2, 0)):
        parts.gauge(s, (0, 0, 0), (0, 0, 0), 0.7); parts.gauge(s, (0.14, 0, 0), (0, 0, 0), 2.0)
    for j in range(4):
        for i in range(8):
            y, z = 0.95 - j * 0.28, 6.78 + i * 0.115
            s.box("dark", (1.29, y - 0.06, z - 0.035), (1.302, y + 0.06, z + 0.035), 0); s.box("robin" if (i * 3 + j) % 13 == 0 else "chalk", (1.275, y + 0.005, z - 0.012), (1.295, y + 0.04, z + 0.012), 0.003)
    for k, (x, m, r) in enumerate(((-1.0, "copper", 0.035), (-0.88, "copper", 0.035), (-0.72, "steel", 0.05), (0.75, "robin", 0.025), (0.85, "copper", 0.03), (1.0, "foil", 0.07))):
        s.tube(m, [(x, D, 8.82), (x, 0.6 + 0.1 * (k % 3), 8.82), (x + 0.1, 0.85 + 0.1 * (k % 3), 8.82), (x + 0.1, C, 8.82)], r, 0.08, 10)
    for x, y in ((-0.72, 0.1), (0.85, 0.3)):
        s.cyl("steel", (x, y, 8.8), (x, y, 8.68), 0.022, n=8); s.ring("robin", (x, y, 8.68), (0, 0, 1), 0.09, 0.012, 20, 6)
        s.bars("robin", [((x - 0.09, y, 8.68), (x + 0.09, y, 8.68)), ((x, y - 0.09, 8.68), (x, y + 0.09, 8.68))], 0.007)
    for k in range(3):
        s.box(("canvas", "teal", "primer")[k], (1.3, -0.1, 8.0 + k * 0.28), (1.7, 0.15 + 0.05 * k, 8.24 + k * 0.28), 0.02)
    for y in (0.17, 0.46):      # extinguisher bracket by the bay door
        s.box("umber", (-1.07, y - 0.015, 0.3), (-0.89, y + 0.015, 0.325), 0.004); s.ring("umber", (-0.98, y, 0.385), (0, 1, 0), 0.075, 0.007, 18, 6)
s.logo((0.65, 0.95, -5.186), 0.62)
s.logo((-1.45, 1.02, 6.234), 0.5, (0, PI, 0))
s.text("RECOVERY BAY", (0, 1.48, 0.085), 0.075, (0, PI, 0), "chalk")
s.text("MIND YOUR HEAD", (-1.25, 1.39, -5.17), 0.05, m="chalk")
s.text("OUTSIDE", (-2.172, 1.395, 3.4), 0.05, (0, PI / 2, 0), "chalk")

# --------------------------------------------------------------------------------------------- scripts
N = s.node
arr = lambda *v: "PackedStringArray(" + ", ".join(f'"{x}"' for x in v) + ")"
N("PilotSeat", "seat", (P1, -0.23, SEATZ), EyeOffset="Vector3(0, 0.85, 0.1)", ExitOffset="Vector3(0.5, -0.42, 1.05)", Role=0)
N("CoPilotSeat", "seat", (P2, -0.23, SEATZ), EyeOffset="Vector3(0, 0.85, 0.1)", ExitOffset="Vector3(-0.4, -0.42, 1.05)", Role=1, Prompt='"Sit at the winch station"')
for name, x, page in (("MfdRadar", P1 - 0.5, 1), ("MfdSystems", P1, 0), ("MfdPower", P1 + 0.48, 4), ("MfdNav", P2 - 0.45, 3), ("MfdDamage", P2 + 0.05, 2), ("MfdWinchRadar", P2 + 0.54, 1)):
    N(name, "mfd", (x, -0.02, -7.835), (tilt, 0, 0), Page=page, SizeM="Vector2(0.42, 0.32)" if name in ("MfdSystems", "MfdDamage") else "Vector2(0.38, 0.3)")
N("MfdCaution", "mfd", (P1, CP - 0.19, -7.85), (0.25, 0, 0), Page=5, SizeM="Vector2(0.3, 0.12)", Resolution="Vector2i(640, 256)")
N("MasterCaution", "caution", (P1 + 0.2, 0.2, -7.93), (-0.2, 0, 0))
N("FleetConsole", "fleet", (-0.1, 0.75, -5.17), None, {}, SizeM="Vector2(0.55, 0.37)")
N("AvionicsPanel", "repair", (1.25, 0.3, -5.17), None, Title='"Avionics access"', Slots=arr("sensors", "shield", "capacitor", "hardpoint_nose", "weapon_nose"))
N("BayPanel", "repair", (1.05, 0.5, 6.22), (0, PI, 0), Title='"Thruster and hold access"', Slots=arr("rcs", "cargo", "radiator"))
N("EngineeringPanel", "repair", (0.0, 0.45, 8.87), (0, PI, 0), Title='"Engine access"', Slots=arr("reactor", "main_engine", "decoy_dispenser", "long_range_drive", "life_support"))
N("CabinBreaches", "breaches")
N("ExtinguisherStation", "extinguisher", (-0.98, 0.33, 0.42), None, {"Ship": "..", "Mesh": "../ExtinguisherStation/Bottle"})
s.tail.append(f'[node name="Bottle" type="MeshInstance3D" parent="ExtinguisherStation"]\nposition = Vector3(0, 0, -0.035)\nmesh = {s.sub("CylinderMesh", {"material": s.material("robin", "round_part"), "top_radius": 0.07, "bottom_radius": 0.07, "height": 0.5, "radial_segments": 16})}\n')
N("CabinFires", "fires", links={"Ship": "..", "Extinguisher": "../ExtinguisherStation"})
N("Airlock", "airlock", (-3.8, 0.55, 2.4), OuterOffset="Vector3(-5.3, 0.35, 3.4)", InnerStandPoint="Vector3(-3.1, -0.65, 3.4)", AirlockId='"port_airlock"',
  OpeningCenter="Vector3(-4.12, 0.33, 3.4)", OpeningNormal="Vector3(-1, 0, 0)", OpeningSize="Vector2(1.4, 1.95)", PanelMaterial=s.material("teal", None))
N("AirlockPanel", "airlock_panel", (-2.75, 0.6, 2.13), AirlockId='"port_airlock"')
N("AirlockPanelBay", "airlock_panel", (-2.17, 0.55, 4.35), (0, PI / 2, 0), AirlockId='"port_airlock"')
door = {"Grid": "../Hull", "Ship": ".."}
N("CockpitDoor", "door", (-1.25, 0.35, -5.3), None, door, Size="Vector3(0.9, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"cockpit_door"', PanelMaterial=s.material("sage", None))
N("BayDoor", "door", (0, 0.35, 0.2), None, door, Size="Vector3(1.4, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"bay_door"', PanelMaterial=s.material("sage", None))
N("AirlockInnerDoor", "door", (-2.275, 0.35, 3.4), (0, PI / 2, 0), door, Size="Vector3(1.3, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"airlock_inner"', PanelMaterial=s.material("sage", None))
N("EngineeringDoor", "door", (0, 0.35, 6.35), None, door, Size="Vector3(0.9, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"engineering_door"', PanelMaterial=s.material("sage", None))
N("CargoAccess", "cargo", (0.0, D + 0.1, 3.4), Prompt='"Salvage hold"')
N("SuitLocker", "locker", (-1.5, 0.35, 5.17), links={})
s.lamp("CockpitLight", (PODX, 1.2, -6.1), 5.0, 0.8)
s.lamp("MessLightFwd", (0.0, 1.3, -3.8), 5.5, 0.9)
s.lamp("MessLightAft", (0.2, 1.3, -1.2), 4.5, 0.8)
s.lamp("BayLightFwd", (0.0, 1.3, 1.7), 5.0, 0.9)
s.lamp("BayLightAft", (0.0, 1.3, 4.7), 5.0, 0.9)
s.lamp("AirlockLight", (-3.1, 1.35, 3.4), 3.0, 0.8)
s.lamp("EngineeringLight", (0.0, 1.3, 7.6), 4.0, 0.8)
s.glow("TableGlow", (-1.65, 0.85, -3.2), 1.8, 0.7)
s.work_light("HatchLight", (-4.25, 1.8, 3.4), (-1.2, PI / 2, 0), 7, 4, 62)
s.work_light("GantryLight", (1.6, 4.0, -7.9), (-1.0, 0, 0), 25, 6, 40)
s.work_light("NoseLight", (PODX, -0.3, -9.55), (-0.12, 0, 0), 50, 7, 34)
s.probe("MessProbe", (-2.2, D, -5.2), (2.2, C, 0.1))
s.probe("BayProbe", (-2.2, D, 0.3), (2.2, C, 6.25))

s.walkable((0, D, -1.5), [(-1.25, -5.8), (0.9, -4.0), (0, 2.0), (-3.1, 3.4), (-4.3, 3.4), (0, 7.5), (0, 8.4), (-0.9, 1.4), (-1.1, 5.2), (1.1, 5.6)], D)
s.write((0, D, -1.5), [
    ("CabinHull", (-2.6, -1.45, -5.6), (2.6, 2.25, 6.5)), ("EngineeringHull", (-2.3, -1.1, 6.5), (2.3, 1.95, 9.2)), ("Wheelhouse", (-4.45, -1.2, -9.2), (0.1, 1.8, -4.9)),
    ("AirlockPod", (-4.1, -0.9, 1.85), (-2.6, 1.95, 4.95)), ("SalvageCage", (-3.85, -0.9, -3.35), (-2.6, 1.35, 1.25)), ("FlankTanks", (2.6, -1.1, -2.7), (3.98, 1.65, 4.2)),
    ("GrappleTruss", (0.65, -0.75, -9.0), (2.6, 1.3, -5.6)), ("Claw", (0.3, -0.95, -11.2), (2.9, 1.75, -9.0)), ("Gantry", (0.6, 2.25, -8.0), (2.5, 4.5, -0.3)),
    ("Engine", (-1.75, -1.3, 9.2), (1.75, 2.1, 14.4)), ("Fin", (2.0, 2.2, 3.0), (3.5, 6.0, 8.3))])
