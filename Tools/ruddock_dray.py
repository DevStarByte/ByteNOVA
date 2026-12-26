#!/usr/bin/env python3
"""Generates Scenes/Ships/Dray.tscn: Ruddock Yard's cargo hauler. Run from the repo root: python3 Tools/ruddock_dray.py

Ship frame: +X starboard, +Y up, -Z forward; deck top at y = -0.65, feet at y = -1.62. Data: Data/Ships/ruddock_dray.json.
The Tinker's big brother: wheelhouse to port, tanks on the starboard flank, one fin and one bell, and a flat rack on the
roof carrying the last owner's crates. Under the rack: mess, hold, port airlock and engineering.
"""
import math

import ruddock_parts as parts
from ruddock import Ship, add3, lerp, mul3, octagon, sub3

D, C, CP = -0.65, 1.55, 1.45      # deck top, cabin ceiling, wheelhouse ceiling
s = Ship("Dray", "ruddock_dray")
PI = math.pi
PODX, PODW, TUCK, AFT = -2.05, 1.9, -2.25, -3.4      # wheelhouse pod; AFT is where the pod meets the forward bulkhead
P1, P2, SEATZ = -3.05, -1.25, -6.65                  # pilot, load master, seat centre

# --------------------------------------------------------------------------------------------- walls and floors (solid)
W = s.wall
W("FloorMess", (-2.1, D - 0.1, -4.8), (2.1, D, 0.6), "tread")
W("FloorHold", (-2.1, D - 0.1, 0.6), (2.1, D, 3.4), "tread")
W("FloorEngineering", (-1.75, D - 0.1, 3.4), (1.75, D, 6.0), "grating")
W("FloorCockpit", (-3.9, D - 0.1, -8.0), (-0.2, D, -4.8), "tread")
W("FloorAirlock", (-3.65, D - 0.1, 1.5), (-2.1, D, 3.8), "grating")
W("CeilingMess", (-2.1, C, -4.8), (2.1, C + 0.1, 0.6), "cream")
W("CeilingHold", (-2.1, C, 0.6), (2.1, C + 0.1, 3.4), "cream")
W("CeilingEngineering", (-1.7, C, 3.4), (1.7, C + 0.1, 6.0), "cream")
W("CeilingCockpit", (-3.85, CP, -7.7), (-0.25, CP + 0.1, -4.8), "cream")
W("CeilingAirlock", (-3.55, C, 1.5), (-2.1, C + 0.1, 3.8), "cream")
for x0, x1 in ((-3.95, -3.85), (-0.25, -0.15)):
    W("CockpitWallLow", (x0, D, -8.0), (x1, 0.18, -4.7), "sage")
    W("CockpitWallAft", (x0, 0.18, -6.2), (x1, CP, -4.7), "sage")
    W("CockpitGlazing", (x0 * 0.5 + x1 * 0.5 - 0.03, 0.18, -8.0), (x0 * 0.5 + x1 * 0.5 + 0.03, CP, -6.2), "dark", hidden=True)
W("CockpitFront", (-3.85, D, -8.05), (-0.25, 0.1, -7.95), "dark")
W("CockpitFrontGlazing", (-3.85, 0.1, -8.01), (-0.25, CP, -7.95), "dark", hidden=True)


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


bulkhead("BulkheadFwd", -4.8, -4.0, 2.1, -1.05, 0.4, C + 0.1)
bulkhead("BulkheadHold", 0.6, -2.1, 2.1, 0.0, 0.55, C)
bulkhead("BulkheadAft", 3.4, -2.1, 2.1, 0.0, 0.4, C)
W("MessWallPort", (-2.1, D, -4.7), (-1.95, C, 0.5), "cream")
W("CabinWallStarboard", (1.95, D, -4.7), (2.1, C, 3.3), "cream")
W("HoldWallPortFwd", (-2.1, D, 0.7), (-1.95, C, 2.33), "cream")
W("HoldWallPortAft", (-2.1, D, 3.17), (-1.95, C, 3.3), "cream")
W("HoldWallPortHeader", (-2.1, 1.35, 2.33), (-1.95, C, 3.17), "cream")
for x0, x1 in ((-1.82, -1.7), (1.7, 1.82)):
    W("EngineeringWall", (x0, D, 3.5), (x1, C, 5.9), "sage")
W("EngineeringAft", (-1.8, D, 5.9), (1.8, C, 6.0), "sage")
W("AirlockFwd", (-3.65, D, 1.45), (-2.1, C, 1.6), "cream")
W("AirlockAft", (-3.65, D, 3.7), (-2.1, C, 3.85), "cream")
W("AirlockOuterFwd", (-3.65, D, 1.45), (-3.5, C, 2.3), "umber")
W("AirlockOuterAft", (-3.65, D, 3.2), (-3.5, C, 3.85), "umber")
W("AirlockOuterHeader", (-3.65, 1.35, 2.3), (-3.5, C, 3.2), "umber")
W("Doorstep", (-4.15, D - 0.06, 2.3), (-3.65, D, 3.2), "grating")

# --------------------------------------------------------------------------------------------- pressure hull
sec = lambda z, i=0.0: octagon(-2.25 + i, 2.25 - i, -1.3 + i, 2.1 - i, 0.42, z, 0.5)
s.loft("putty", [sec(-4.82), sec(1.35), sec(3.95), sec(5.75), sec(6.15, 0.28), sec(6.3, 0.55)], (False, True), skip={(1, 4)}, smooth=20)
front = [(0.02, -1.3), (1.83, -1.3), (2.25, -0.88), (2.25, 1.68), (1.83, 2.1), (0.02, 2.1)]
s.loft("putty", [[(x, y, -4.8) for x, y in front], [(x, y, -4.95) for x, y in front],
                 [(0.02 + (x - 0.02) * 0.9, 0.35 + (y - 0.35) * 0.88, -5.2) for x, y in front]], (False, True))
for z, i in ((-4.82, 0), (-3.1, 0), (-1.0, 0), (0.6, 0), (1.35, 0), (3.95, 0), (5.75, 0), (6.15, 0.28)):
    hoop = octagon(-2.27 + i, 2.27 - i, -1.32 + i, 2.12 - i, 0.42, z, 0.5)
    for k, (a, b) in enumerate(zip(hoop, hoop[1:] + hoop[:1])):
        if not (z == -4.82 and k in (3, 4, 5, 6)):
            s.tube("umber", [a, b], 0.045, n=6)
with s.at((0, 0, AFT)):
    parts.cockpit_pod(s, PODX, PODW, TUCK)
    s.tube("umber", [(PODX, 0.2, -5.4), (PODX, 1.5, -4.78)], 0.045, n=8)      # centre bar of the wide windscreen

# Port airlock pod, the hatch and the rails it hangs on
air = lambda x, i: [(x, y, z) for y, z in ((-0.9 + i, 1.82), (-0.45, 1.38 + i), (1.35, 1.38 + i), (1.8 - i, 1.82),
                                            (1.8 - i, 3.55), (1.35, 3.95 - i), (-0.45, 3.95 - i), (-0.9 + i, 3.55))]
s.loft("putty", [air(-2.1, 0), air(-3.45, 0)], (False, False))
hole = [(-3.66, D, 2.3), (-3.66, D, 2.3), (-3.66, 1.3, 2.3), (-3.66, 1.3, 2.3),
        (-3.66, 1.3, 3.2), (-3.66, 1.3, 3.2), (-3.66, D, 3.2), (-3.66, D, 3.2)]
s.loft("robin", [air(-3.45, 0), air(-3.66, 0.06), hole], (False, False))
for y0, y1 in ((D - 0.06, D), (1.34, 1.43)):
    s.box("umber", (-3.79, y0, 2.2), (-3.66, y1, 4.65), 0.01)
for z in (4.2, 4.6):
    s.bars("umber", [((-3.72, 1.4, z), (-2.2, 1.2, z)), ((-3.72, -0.68, z), (-2.2, -0.6, z))], 0.035)
s.tube("hazard", [(-3.66, -0.3, 2.02), (-3.82, -0.3, 2.02), (-3.82, 1.15, 2.02), (-3.66, 1.15, 2.02)], 0.022, 0.05)
s.bars("umber", [((-4.15, D - 0.03, z), (-3.5, -0.88, z)) for z in (2.3, 2.75, 3.2)], 0.03)
for z in (2.5, 3.0):
    s.box("dark", (-3.78, 1.72, z - 0.22), (-3.6, 1.86, z + 0.22))
    s.box("lamp", (-3.785, 1.74, z - 0.19), (-3.775, 1.84, z + 0.19), 0)
for x in (-3.55, -2.2):      # brackets from the ceiling to the hatch rails
    s.bars("umber", [((x, C, 4.3), (x, 1.41, 4.3)), ((x, C, 4.65), (x, 1.43, 4.65))], 0.025, 6)

# --------------------------------------------------------------------------------------------- roof cargo rack
RX0, RX1 = -1.6, 1.6
for x in (-1.55, 1.55):
    s.box("umber", (x - 0.05, 2.28, 1.0), (x + 0.05, 2.38, 3.22), 0.015)
    for z in (1.08, 1.75, 2.48, 3.14):
        s.bars("umber", [((x, 2.06, z), (x, 2.34, z))], 0.05)
for z in (1.04, 1.74, 2.47, 3.18):
    s.box("umber", (RX0, 2.26, z - 0.045), (RX1, 2.38, z + 0.045), 0.012)
for x, m in ((-1.18, "steel"), (-0.42, "ply"), (0.38, "ply"), (1.15, "steel")):
    s.box(m, (x - 0.12, 2.2, 1.05), (x + 0.12, 2.26, 3.16), 0.006)
# The last owner's load: a big crate, a teal one, a small one, jerrycans and a coil of hose
s.box("ply", (-1.38, 2.26, 1.22), (-0.22, 3.0, 2.32), 0.025)
for y in (2.5, 2.82):
    s.box("umber", (-1.395, y, 1.2), (-0.205, y + 0.055, 1.22), 0.01)
    s.box("umber", (-1.395, y, 2.32), (-0.205, y + 0.055, 2.34), 0.01)
for x in (-1.385, -0.235):
    s.box("umber", (x, 2.25, 1.205), (x + 0.018, 3.02, 1.222), 0.004)
    s.box("umber", (x, 2.25, 2.32), (x + 0.018, 3.02, 2.337), 0.004)
s.box("tank", (-0.82, 3.0, 1.3), (-0.74, 3.005, 2.24), 0.003)      # a painted stripe on the lid
s.box("teal", (0.02, 2.26, 1.25), (1.2, 2.78, 2.08), 0.022)
for z in (1.52, 1.82):
    s.box("hazard", (0.01, 2.44, z), (1.21, 2.48, z + 0.045), 0.006)
    s.box("umber", (0.01, 2.44, z + 0.045), (1.21, 2.48, z + 0.06), 0.004)
s.box("primer", (-1.28, 2.26, 2.5), (-0.56, 2.62, 3.08), 0.018)
s.box("hazard", (-1.29, 2.55, 2.49), (-0.55, 2.6, 2.51), 0.006)
for k, m in enumerate(("robin", "robin", "teal")):
    x = 0.08 + k * 0.31
    s.box(m, (x, 2.26, 2.48), (x + 0.25, 2.74, 3.02), 0.025)
    s.tube("umber", [(x + 0.125, 2.73, 2.62), (x + 0.125, 2.8, 2.66), (x + 0.125, 2.8, 2.86), (x + 0.125, 2.73, 2.9)], 0.014, 0.02, 6)
    s.box("chalk", (x + 0.05, 2.45, 2.475), (x + 0.2, 2.6, 2.482), 0.002)
for k in range(3):      # coiled hose on the rack's aft edge
    s.ring("rubber", (1.35, 2.34 + 0.035 * k, 2.48), (0, 1, 0), 0.14, 0.02, 18, 6)
# Tarpaulin over the corner of the teal crate and the big one, with two ratchet straps
tarp = [[(-1.4, 3.02, 1.9), (-0.95, 3.11, 1.65), (-0.4, 3.08, 1.72), (-0.18, 3.04, 2.02), (-0.2, 3.02, 2.3), (-0.7, 3.02, 2.36), (-1.36, 3.02, 2.3)],
        [(-1.42, 2.95, 1.95), (-0.96, 3.02, 1.72), (-0.42, 3.0, 1.8), (-0.22, 2.96, 2.04), (-0.24, 2.95, 2.26), (-0.7, 2.96, 2.32), (-1.38, 2.95, 2.26)]]
s.loft("canvas", tarp, (False, False), smooth=60)
for z in (1.58, 1.98):
    s.tube("rubber", [(-1.58, 2.38, z), (-1.39, 3.05, z), (-0.22, 3.07, z), (0.02, 2.86, z + 0.03), (1.2, 2.86, z + 0.03), (1.58, 2.38, z)], 0.018, 0.07, 6)
    s.box("steel", (1.5, 2.35, z - 0.04), (1.59, 2.44, z + 0.05), 0.006)
# Net over the jerrycans and the small crate: a few taut lines and their hooks
for z in (2.42, 2.7, 2.98, 3.18):
    s.tube("rubber", [(-1.57, 2.38, z), (-1.28, 2.66 if z < 2.6 else 2.74, z), (-0.56, 2.68 if z < 2.6 else 2.78, z), (0.02, 2.8, z), (1.3, 2.8, z), (1.57, 2.38, z)], 0.011, 0.04, 5)
for x in (-1.3, -0.55, 0.05, 0.65, 1.3):
    s.tube("rubber", [(x, 2.4, 1.04), (x, 2.78, 2.08), (x, 2.78, 2.44), (x, 2.8, 3.18), (x, 2.38, 3.2)], 0.01, 0.03, 5)
s.bars("steel", [((-1.6, 2.34, 1.05), (-1.66, 2.62, 1.05)), ((1.6, 2.34, 1.05), (1.66, 2.62, 1.05))], 0.018, 6)
s.box("flood", (1.64, 2.6, 1.05), (1.7, 2.68, 1.13), 0)

# --------------------------------------------------------------------------------------------- starboard flank, fin, engine
for y, m, band, z0, z1 in ((0.92, "tank", "robin", -1.55, 2.65), (-0.42, "teal", "hazard", -1.25, 2.95)):
    parts.flank_tank(s, m, band, 3.2, y, z0, z1, (-0.8, 0.75, 2.2), 0.6)
    s.tube("copper", [(3.2, y, z1 - 0.05), (3.2, y, z1 + 0.35), (2.7, y, z1 + 0.6), (2.7, y, 5.6), (1.95, 0.3 + y * 0.4, 6.7), (1.15, 0.3 + y * 0.4, 7.06)], 0.05, 0.2, 10)
rackz = (-0.8, 0.75, 2.2)
s.bars("umber", [((2.45, 1.66, z), (3.86, 1.6, z)) for z in rackz] + [((3.86, 1.6, z), (3.86, -1.08, z)) for z in rackz] +
       [((3.86, -1.08, z), (2.2, -1.15, z)) for z in rackz] + [((3.86, y, -1.6), (3.86, y, 3.0)) for y in (1.6, 0.25, -1.08)] +
       [((3.86, -1.08, -1.6), (3.86, 1.6, 0.8))], 0.042, 8)
s.box("tank", (3.88, -0.02, 0.15), (3.9, 1.44, 1.85), 0.004)      # signboard
s.logo((3.904, 0.86, 1.0), 1.0, (0, PI / 2, 0))
s.text("RUDDOCK YARD", (3.903, 0.16, 1.0), 0.13, (0, PI / 2, 0))
s.text("He-3 / D", (3.806, 0.92, -1.1), 0.11, (0, PI / 2, 0), "chalk")
s.text("STILL NOT YOURS", (3.806, -0.42, -0.4), 0.05, (0, PI / 2, 0))
with s.at((1.78, 2.02, 4.55), (0, 0, -0.35), 1.3):
    parts.fin(s)
s.bars("umber", [((1.05, 2.15, z), (2.45, 3.83, z)) for z in (3.5, 5.45)], 0.055, 8)
s.bars("umber", [((2.1, 2.08, 3.7), (2.7, 3.2, 3.7)), ((2.1, 2.08, 5.0), (2.7, 3.2, 5.0))], 0.05, 8)
with s.at((0, -0.01, 1.1725), scale=1.35):
    parts.engine(s)

# Port side aft of the airlock: a lashed-down spare tank and tie points
s.tank("primer", (-2.72, 0.25, 4.35), (-2.72, 0.25, 5.45), 0.32, 22)
for z in (4.58, 5.22):
    s.ring("steel", (-2.72, 0.25, z), (0, 0, 1), 0.325, 0.014, 22, 6)
    s.box("umber", (-2.25, 0.12, z - 0.05), (-2.4, 0.38, z + 0.05), 0.012)
    s.bars("umber", [((-2.42, 0.25, z), (-2.1, 0.25, z))], 0.03, 6)
s.tube("rubber", [(-2.72, 0.58, 4.5), (-2.25, 1.2, 4.5), (-2.25, 1.2, 4.62), (-2.72, 0.58, 4.62)], 0.014, 0.04, 6)
s.tube("rubber", [(-2.72, 0.58, 5.18), (-2.25, 1.2, 5.18), (-2.25, 1.2, 5.3), (-2.72, 0.58, 5.3)], 0.014, 0.04, 6)
s.tube("copper", [(-2.72, 0.25, 5.42), (-2.72, 0.25, 5.7), (-2.3, 0.5, 5.8), (-2.1, 0.7, 5.9)], 0.028, 0.1)

# Roof clutter away from the rack: aerial, vents, a spare beacon, hand rails
s.cyl("umber", (-1.55, 2.1, -1.2), (-1.55, 2.75, -1.2), 0.075, n=14)
s.tube("steel", [(-1.55, 2.7, -1.2), (-1.55, 3.9, -1.05)], 0.012, n=6)
s.tube("steel", [(-1.42, 2.2, -0.9), (-1.42, 3.2, -0.78)], 0.009, n=6)
s.cyl("burnt", (1.25, 2.1, -2.2), (1.25, 2.36, -2.2), 0.13, n=16, c=0.01)
s.cyl("umber", (1.25, 2.4, -2.2), (1.25, 2.46, -2.2), 0.2, 0.06, 16)
s.box("dark", (-0.65, 2.1, -4.1), (0.3, 2.2, -3.45), 0.02)
s.box("lamp", (-0.5, 2.2, -4.0), (0.15, 2.24, -3.55), 0.01)
s.turned("tank", (0.9, 2.1, -4.3), (0.9, 2.4, -4.3), [(0, 0.3), (0.07, 0.3), (0.18, 0.2), (0.22, 0.0)], 24)
s.tank("robin", (0.25, 2.25, -4.55), (0.6, 2.25, -4.55), 0.09, 16, 0.5)      # a spare raft canister
s.bars("umber", [((0.22, 2.24, -4.42), (0.22, 2.33, -4.42)), ((0.63, 2.24, -4.42), (0.63, 2.33, -4.42))], 0.014, 6)
for x in (-1.35, 1.25):
    s.tube("steel", [(x, 2.14, -2.9), (x, 2.42, -2.9), (x, 2.42, -0.9), (x, 2.14, -0.9)], 0.018, 0.05, 8)
s.tube("rubber", [(-1.15, 1.85, -4.7), (-1.15, 1.85, 5.95), (-1.05, 1.5, 6.1), (-0.9, 0.8, 6.14)], 0.035, 0.15)
s.tube("copper", [(-1.03, 1.85, -4.7), (-1.03, 1.85, 5.95), (-0.93, 1.5, 6.1), (-0.78, 0.7, 6.15)], 0.03, 0.15)
for z in (-3.9, -2.2, -0.5, 0.4):
    s.box("steel", (-1.17, 1.78, z - 0.05), (-1.01, 1.95, z + 0.05))

# Patches, doublers and the maker's plate
def side_plate(m, x, y0, y1, z0, z1, t=0.02):
    q = [(x, y0, z1), (x, y0 + 0.02, z0), (x, y1, z0 + 0.02), (x, y1 - 0.02, z1)] if x > 0 else [(x, y0, z0), (x, y0 + 0.02, z1), (x, y1, z1 - 0.02), (x, y1 - 0.02, z0)]
    s.plate(m, q, t, "steel")


side_plate("primer", 2.25, 0.0, 1.4, -4.3, -3.05)
side_plate("bare", 2.25, -0.6, 0.55, 4.0, 5.45)
side_plate("teal", -2.25, 0.2, 1.3, 4.1, 5.3)
side_plate("bare", 2.25, -0.5, 0.5, 3.6, 4.5)
top_plate = lambda m, x0, x1, z0, z1: s.plate(m, [(x0, 2.1, z1), (x1, 2.1, z1), (x1, 2.1, z0), (x0, 2.1, z0)], 0.02, "steel")
top_plate("teal", -1.6, -0.7, -3.4, -2.5)
top_plate("bare", -0.3, 0.5, -4.25, -3.55)
top_plate("primer", 0.7, 1.5, -3.8, -3.0)
lean = lambda y: -3.95 + 0.08 * (y - 0.2) / 1.3
s.plate("tank", [(lean(0.36), 0.36, -6.95), (lean(0.36), 0.36, -5.82), (lean(1.36), 1.36, -5.82), (lean(1.36), 1.36, -6.95)], 0.018, "steel")
s.logo((lean(0.86) - 0.022, 0.86, -6.38), 0.95, (-0.0615, -PI / 2, 0))
s.text("DRAY", (-3.975, -0.01, -7.35), 0.22, (0, -PI / 2, 0))
s.text("RUDDOCK YARD", (PODX, -0.375, AFT - 5.825), 0.13, (0, PI, 0), "chalk")
s.text("AIRLOCK", (-3.67, 1.62, 2.75), 0.14, (0, -PI / 2, 0), "chalk")
s.text("KESSIN CLAIM", (-0.8, 2.66, 2.338), 0.1, (0, 0, 0), "chalk")
s.text("DRAY", (0.61, 2.52, 1.242), 0.13, (0, PI, 0), "chalk")

# Under the hull: legs, gun, lights
for x, z, hx, hy in ((-3.2, -7.25, -2.85, -0.95), (-0.7, -7.25, -1.05, -0.95), (1.95, -6.3, 1.55, -0.7),
                     (-2.45, -0.2, -1.5, -1.15), (2.45, -0.2, 1.5, -1.15), (-2.3, 5.35, -1.45, -1.15), (2.3, 5.35, 1.45, -1.15)):
    parts.leg(s, x, z, hx, hy)
s.box("umber", (-2.32, -1.43, -6.9), (-1.78, -1.08, -5.6), 0.03)      # AC-20 under the wheelhouse
s.cyl("dark", (-2.05, -1.3, -6.85), (-2.05, -1.3, -7.5), 0.085, n=14, c=0.01)
s.cyl("steel", (-2.05, -1.3, -7.45), (-2.05, -1.3, -8.42), 0.038, n=12)
s.cyl("dark", (-2.05, -1.3, -8.39), (-2.05, -1.3, -8.58), 0.06, n=12, c=0.01)
s.box("primer", (-1.65, -1.42, -5.5), (-1.25, -1.1, -4.7), 0.02)      # ammunition locker
s.box("umber", (0.25, -1.36, 0.9), (0.95, -1.28, 2.95), 0.02)
s.box("hazard", (0.3, -1.38, 1.1), (0.9, -1.34, 1.24), 0.006)
for x in (-0.9, 0.9):
    s.box("umber", (x - 0.08, -1.34, -4.1), (x + 0.08, -1.22, 5.85), 0.02)
s.box("red_lamp", (-3.94, 0.26, -4.82), (-3.86, 0.34, -4.72), 0)
s.box("green_lamp", (3.85, 1.56, -1.63), (3.92, 1.68, -1.5), 0)
s.box("flood", (-0.05, 2.07, 6.22), (0.05, 2.13, 6.28), 0)
s.box("amber_lamp", (1.6, 2.7, 1.0), (1.68, 2.76, 1.08), 0.01)

# --------------------------------------------------------------------------------------------- wheelhouse
tilt = -0.437
with s.inside():
    glare = lambda y: parts.ring(parts.outline(PODX, PODW, TUCK), y)[3:7]
    for x, n in ((-3.72, "FUEL"), (-2.2, "AIR"), (-2.05, "HEAT"), (-1.9, "CHARGE"), (-0.42, "HOLD")):
        parts.gauge(s, (x, 0.04, AFT - 4.288), (tilt, 0, 0), n)
    with s.at((0, 0, AFT)):
        s.loft("dark", [glare(y) + [(-0.2, y, -4.3), (-3.92, y, -4.3)] for y in (0.13, 0.17)])
        s.tube("leather", [(-3.9, 0.16, -4.31), (-0.22, 0.16, -4.31)], 0.035)
        s.loft("sage", [[(x, 0.13, -4.42), (x, 0.13, -4.33), (x, -0.32, -4.12), (x, -0.4, -4.16), (x, -0.4, -4.5)] for x in (-3.85, -0.25)])
        for k in range(26):
            if k % 6 != 5:
                with s.at((-3.62 + k * 0.13, -0.262, -4.147), (tilt, 0, 0)):
                    s.cyl("steel", (0, 0, 0), (0, 0, 0.012), 0.014, n=8)
                    s.cyl("robin" if k % 7 == 3 else "chalk", (0, 0, 0.01), (0, 0.012 * (-1) ** k, 0.04), 0.005, 0.007, 6)
        for x in (P1, P2):      # overhead panels
            s.box("sage", (x - 0.55, CP - 0.1, -4.15), (x + 0.55, CP, -3.5), 0.02)
            for i in range(9):
                for j in range(3):
                    a, z = x - 0.42 + i * 0.105, -4.0 + j * 0.18
                    s.box("dark", (a - 0.03, CP - 0.108, z - 0.05), (a + 0.03, CP - 0.099, z + 0.05), 0)
                    s.box("robin" if (i * 5 + j * 3) % 11 == 0 else "hazard" if (i + j * 2) % 7 == 0 else "chalk",
                          (a - 0.012, CP - 0.125, z - 0.02), (a + 0.012, CP - 0.1, z + 0.015), 0.003)
        for x0, x1 in ((-3.85, -3.45), (-2.55, -1.75), (-0.65, -0.25)):      # consoles
            s.loft("sage", [[(x, D, -4.2), (x, 0.0, -4.2), (x, 0.05, -4.12), (x, 0.05, -3.1), (x, -0.05, -2.95), (x, D, -2.95)] for x in (x0, x1)])
        for dx in (P1 + 1.2, P2 + 1.2):
            with s.at((dx, 0, 0)):
                parts.seat(s)
                parts.throttle(s)
                parts.stick(s)
        for x0, x1 in ((-3.78, -3.52), (-2.42, -2.1), (-0.58, -0.32)):
            s.box("leather", (x0, 0.05, -3.24), (x1, 0.085, -3.02), 0.015)
        for k in range(4):      # load-master's levers: lash, release, ramp, hold light
            x = -2.4 + k * 0.14
            s.box("dark", (x - 0.035, 0.048, -3.98), (x + 0.035, 0.056, -3.72), 0)
            s.tube("steel", [(x, 0.05, -3.85), (x, 0.2, -3.9 + 0.05 * (k % 3))], 0.009, n=6)
            s.ball(("robin", "hazard", "chalk", "robin")[k], (x, 0.215, -3.905 + 0.05 * (k % 3)), 0.024, 10)
        s.ring("steel", (-0.34, 0.12, -3.62), (0, 1, 0), 0.045, 0.006, 16, 6)
        s.turned("enamel", (-0.34, 0.055, -3.62), (-0.34, 0.15, -3.62), [(0, 0.036), (0.095, 0.04), (0.095, 0.036), (0.02, 0.033), (0.02, 0)], 18)
        with s.at((PODX - 0.3, 0.175, -4.5), (0, 0.4, 0), 1.0):      # the tin robin
            s.tank("ply", (0, 0.035, 0.05), (0, 0.06, -0.055), 0.032, 12, 0.9)
            s.ball("robin", (0, 0.052, -0.035), 0.027, 10)
            s.ball("ply", (0, 0.092, -0.035), 0.021, 10)
            s.cyl("dark", (0, 0.092, -0.055), (0, 0.09, -0.072), 0.005, 0.001, 6)
        for z in (-3.38, -2.55, -1.85):
            s.box("umber", (-3.85, CP - 0.06, z - 0.035), (-0.25, CP, z + 0.035), 0.01)
        for x in (-3.55, -2.15, -0.55):
            s.box("strip", (x - 0.025, CP - 0.03, -3.2), (x + 0.025, CP, -1.9), 0)
        s.tube("copper", [(-3.82, CP - 0.12, -4.2), (-3.82, CP - 0.12, -1.65)], 0.022)
        s.tube("rubber", [(-3.82, CP - 0.2, -4.0), (-3.82, CP - 0.2, -1.65)], 0.018)
        s.tube("hazard", [(-0.27, 1.0, -2.8), (-0.35, 1.0, -2.8), (-0.35, 1.0, -1.95), (-0.27, 1.0, -1.95)], 0.016, 0.04)
        s.cbox("paper", (-3.05, 0.75, -4.592), (0.7, 0.5, 0.006), 0)      # route chart on the bulkhead
        for r in (0.06, 0.12, 0.19):
            s.ring("robin", (-3.05, 0.75, -4.598), (0, 0, 1), r, 0.002, 28, 4)
W("ChartLocker", (-3.84, D, -6.0), (-3.35, 0.0, -5.4), "ply")
for x in (P1, P2):
    W("SeatBody", (x - 0.26, D, SEATZ - 0.05), (x + 0.26, 0.6, SEATZ + 0.5), "dark", hidden=True)
for x0, x1 in ((-3.85, -3.45), (-2.55, -1.75), (-0.65, -0.25)):
    W("Console", (x0, D, -7.6), (x1, 0.05, -6.35), "dark", hidden=True)
W("InstrumentPanel", (-3.85, -0.4, -7.9), (-0.25, 0.15, -7.47), "dark", hidden=True)

# --------------------------------------------------------------------------------------------- cabin (mess, galley, bunk, table)
W("GalleyCounter", (1.3, D, -4.5), (1.95, 0.2, -2.1), "sage")
W("GalleyTop", (1.26, 0.2, -4.55), (1.95, 0.24, -2.05), "ply")
W("GalleyCabinet", (1.6, 0.88, -4.5), (1.95, 1.32, -2.1), "sage")
W("MessBenchFwd", (-2.0, D, -4.0), (-1.05, -0.2, -3.55), "ply")
W("MessBenchAft", (-2.0, D, -2.35), (-1.05, -0.2, -1.9), "ply")
W("MessTable", (-2.0, 0.08, -3.45), (-1.1, 0.12, -2.45), "ply")
W("SuitRack", (-2.0, D, -1.5), (-1.55, 1.35, -0.5), "sage")
W("BunkBase", (1.1, D, -1.45), (1.95, -0.25, 0.45), "ply")
W("BunkEnd", (1.1, D, -1.5), (1.95, 1.25, -1.45), "ply")
W("BunkUpper", (1.1, 0.62, -1.45), (1.95, 0.7, 0.45), "ply", hidden=True)


def berth(x0, x1, y, z0, z1, m, head=1):
    """A made-up bunk: board, mattress, blanket, pillow at the z0 (head = 1) or z1 end, leeboard towards the aisle."""
    aisle = x0 if x0 > 0 else x1
    wall = x1 if x0 > 0 else x0
    k = -1 if x0 > 0 else 1
    s.box("ply", (x0, y - 0.05, z0), (x1, y, z1), 0.006)
    s.box("wool", (x0 + 0.02, y, z0 + 0.02), (x1 - 0.02, y + 0.12, z1 - 0.02), 0.04)
    a, b = (z0 + 0.55, z1 - 0.03) if head > 0 else (z0 + 0.03, z1 - 0.55)
    zs = [a + (b - a) * i / 5 for i in range(6)]
    s.loft(m, [[(aisle - k * 0.005, y + 0.02, z), (aisle - k * 0.005, y + 0.12 + 0.012 * (i % 2), z), (aisle - k * 0.12, y + 0.16 + 0.012 * (i % 2), z),
                (wall + k * 0.12, y + 0.16, z), (wall + k * 0.02, y + 0.12, z), (wall + k * 0.02, y + 0.02, z)] for i, z in enumerate(zs)], smooth=60)
    c = (x0 + x1) / 2, (z0 + 0.3 if head > 0 else z1 - 0.3)
    s.loft("wool", [[(c[0] + x * f, h, c[1] + z * f) for x, z in ((0.27, -0.12), (0.29, 0), (0.27, 0.13), (0, 0.15), (-0.27, 0.13), (-0.29, 0), (-0.27, -0.12), (0, -0.14))]
                    for h, f in ((y + 0.11, 0.8), (y + 0.16, 1), (y + 0.21, 0.96), (y + 0.24, 0.6))], smooth=80)
    s.box("umber", (aisle - 0.012, y - 0.05, z0 + 0.6), (aisle + 0.012, y + 0.22, z1 - 0.15), 0.006)


def strips(z0, z1, half=1.9):
    for sx in (-1, 1):
        s.loft("cream", [[(sx * half, C - 0.3, z), (sx * (half - 0.3), C, z), (sx * half, C, z)] for z in (z0, z1)])
        n = max(1, round((z1 - z0) / 2.4))
        for k in range(n):
            a, b = z0 + (z1 - z0) * (k + 0.12) / n, z0 + (z1 - z0) * (k + 0.88) / n
            s.cbox("strip", (sx * (half - 0.165), C - 0.165, (a + b) / 2), (0.055, 0.012, b - a), 0, (0, 0, sx * -0.785))


with s.inside():
    strips(-4.7, 0.52)
    strips(0.68, 3.32)
    strips(3.52, 5.88, 1.6)
    for z in (-4.35, -3.1, -1.85, -0.55, 0.72, 1.95, 3.28, 4.3, 5.35):
        s.box("umber", (-1.72 if z > 3.4 else -1.9, C - 0.08, z - 0.045), (1.72 if z > 3.4 else 1.9, C, z + 0.045), 0.012)
    s.cyl("bare", (0.9, C - 0.13, -4.7), (0.9, C - 0.13, 3.3), 0.1, n=18)
    for z in (-4.1, -2.7, -1.3, 0.1, 1.1, 2.2, 3.2):
        s.ring("umber", (0.9, C - 0.13, z), (0, 0, 1), 0.103, 0.011, 18, 6)
    for x, m, r in ((0.64, "copper", 0.025), (0.57, "copper", 0.025), (0.5, "rubber", 0.018), (-1.3, "robin", 0.022)):
        s.tube(m, [(x, C - 0.05, -4.7), (x, C - 0.05, 3.35)], r)
    s.box("foil", (-1.05, C - 0.02, -3.2), (0.2, C, -1.35), 0.01)      # a ceiling panel left out
    # floor runners
    for x0, x1, a, b in ((-0.55, 0.55, -4.7, 0.52), (-0.42, 0.42, 0.68, 3.32)):
        s.box("rubber", (x0, D + 0.004, a), (x1, D + 0.014, b), 0.003)
        for x in (x0 - 0.018, x1 + 0.018):
            s.box("hazard", (x, D + 0.003, a), (x + 0.025, D + 0.012, b), 0.002)
    # galley: hob, kettle, pot, sink, tap, jars, mugs, shelf, cabinet doors
    s.box("dark", (1.36, 0.235, -4.35), (1.88, 0.255, -3.68), 0.006)
    for z in (-4.17, -3.88):
        s.ring("burnt", (1.62, 0.258, z), (0, 1, 0), 0.085, 0.008, 20, 6)
        s.ring("burnt", (1.62, 0.258, z), (0, 1, 0), 0.042, 0.008, 16, 6)
        s.cyl("chalk", (1.275, 0.14, z), (1.258, 0.14, z), 0.02, n=12)
    s.turned("robin", (1.62, 0.265, -3.88), (1.62, 0.44, -3.88), [(0, 0.085), (0.02, 0.095), (0.09, 0.085), (0.13, 0.05), (0.14, 0.012), (0.165, 0.014), (0.165, 0)], 24)
    s.tube("robin", [(1.55, 0.32, -3.88), (1.49, 0.35, -3.88), (1.47, 0.4, -3.88)], 0.013, 0.02, 8)
    s.tube("ply", [(1.55, 0.38, -3.88), (1.55, 0.47, -3.88), (1.69, 0.47, -3.88), (1.69, 0.38, -3.88)], 0.008, 0.04, 6)
    s.turned("enamel", (1.62, 0.265, -4.17), (1.62, 0.47, -4.17), [(0, 0.11), (0.02, 0.12), (0.17, 0.12), (0.18, 0.123), (0.19, 0.1), (0.21, 0.02), (0.235, 0.02), (0.235, 0)], 24)
    s.box("bare", (1.36, 0.236, -2.95), (1.88, 0.246, -2.25), 0.004)
    s.box("dark", (1.4, 0.24, -2.91), (1.84, 0.249, -2.29), 0)
    s.tube("bare", [(1.9, 0.24, -2.6), (1.9, 0.48, -2.6), (1.72, 0.48, -2.6), (1.72, 0.42, -2.6)], 0.012, 0.05)
    s.box("ply", (1.6, 0.79, -4.5), (1.95, 0.82, -2.1), 0.004)
    for z in (-3.95, -3.3, -2.65):
        s.box("umber", (1.593, D + 0.05, z), (1.6, 0.11, z + 0.5), 0)
        s.box("umber", (1.593, 0.9, z), (1.6, 1.3, z + 0.5), 0)
        s.box("steel", (1.575, -0.05, z + 0.18), (1.6, 0.06, z + 0.21), 0.003)
        s.box("steel", (1.58, 0.96, z + 0.3), (1.6, 1.06, z + 0.33), 0.003)
        s.box("steel", (1.58, 0.54, z + 0.3), (1.6, 0.64, z + 0.33), 0.003)
    for k, m in enumerate(("enamel", "chalk", "robin")):
        s.turned(m, (1.78, 0.7, -3.95 + k * 0.15), (1.78, 0.79, -3.95 + k * 0.15), [(0, 0.034), (0.085, 0.037), (0.085, 0.033), (0.01, 0.03), (0.01, 0)], 16)
        s.ring(m, (1.78, 0.745, -3.995 + k * 0.15), (1, 0, 0), 0.022, 0.005, 12, 6)
    for k in range(4):
        z = -3.35 + k * 0.09
        s.cyl("glass", (1.88, 0.24, z), (1.88, 0.36, z), 0.034, n=14)
        s.cyl(("ply", "leaf", "robin", "chalk")[k], (1.88, 0.243, z), (1.88, 0.29 + 0.012 * k, z), 0.03, n=12)
        s.cyl("bare", (1.88, 0.36, z), (1.88, 0.38, z), 0.035, n=14)
    # mess table (fixed to the deck) and benches: padded seats, bowls, cards, lamp
    for z0, z1, back in ((-4.0, -3.55, -3.98), (-2.35, -1.9, -1.92)):
        s.box("leather", (-1.98, -0.2, z0 + 0.01), (-1.07, -0.1, z1 - 0.01), 0.03)
        s.box("leather", (-1.98, 0.0, back - 0.05), (-1.07, 0.5, back + 0.05), 0.03)
        s.bars("umber", [((x, -0.15, back), (x, 0.45, back)) for x in (-1.78, -1.25)], 0.02)
    s.cyl("umber", (-1.25, D, -2.95), (-1.25, 0.08, -2.95), 0.045, n=12)
    s.turned("enamel", (-1.72, 0.12, -3.18), (-1.72, 0.19, -3.18), [(0, 0.04), (0.06, 0.09), (0.06, 0.084), (0.01, 0.035), (0.01, 0)], 20)
    s.turned("chalk", (-1.42, 0.12, -2.74), (-1.42, 0.215, -2.74), [(0, 0.036), (0.095, 0.04), (0.095, 0.036), (0.02, 0.033), (0.02, 0)], 18)
    for k, (x, z, a) in enumerate(((-1.58, -3.02, 0.3), (-1.51, -2.97, 0.1), (-1.44, -3.0, -0.2), (-1.8, -2.72, 0.9), (-1.72, -2.84, 0.0))):
        s.cbox("paper" if k < 4 else "robin", (x, 0.123 + 0.0012 * k, z), (0.062, 0.001, 0.09), 0, (0, a, 0))
    s.tube("dark", [(-1.5, C, -2.95), (-1.5, 1.06, -2.95)], 0.006, n=6)
    s.turned("teal", (-1.5, 1.08, -2.95), (-1.5, 0.91, -2.95), [(0, 0.02), (0.03, 0.05), (0.15, 0.17), (0.15, 0.162), (0.05, 0.045), (0.05, 0)], 24)
    s.ball("lamp", (-1.5, 0.96, -2.95), 0.035, 12)
    s.cbox("paper", (-1.946, 0.82, -2.95), (0.005, 0.5, 0.8), 0)      # pinned photographs and a flag of patches
    for k in range(6):
        s.cbox(("teal", "robin", "leather", "canvas", "enamel", "ply")[k], (-1.942, 0.92 - 0.2 * (k // 3), -3.18 + 0.22 * (k % 3)), (0.004, 0.13, 0.17), 0, (0.05 * (-1) ** k, 0, 0))
    # bunk, shelf of books, curtain, lamp, boots; gear locker
    berth(1.13, 1.93, -0.24, -1.42, 0.42, "quilt")
    s.bars("umber", [((1.11, D, 0.47), (1.11, C, 0.47)), ((1.11, 0.62, 0.47), (1.11, C, 0.47))], 0.02, 8)
    s.box("ply", (1.3, 0.75, -1.3), (1.95, 0.78, 0.2), 0.004)
    z = -1.18
    for k in range(11):
        w = 0.024 + 0.011 * (k * 7 % 4)
        s.box(("teal", "robin", "paper", "canvas", "leather", "enamel")[k * 5 % 6], (1.45, 0.781, z), (1.58, 0.781 + 0.14 + 0.012 * (k * 5 % 4), z + w), 0.003)
        z += w + 0.002
    s.tube("steel", [(1.44, 0.782, -1.24), (1.44, 0.782, 0.18)], 0.006, n=6)
    s.turned("teal", (1.86, 1.02, -1.18), (1.84, 0.93, -1.18), [(0, 0.02), (0.03, 0.03), (0.09, 0.07), (0.09, 0.065), (0.04, 0.02), (0.04, 0)], 16)
    s.ball("lamp", (1.845, 0.955, -1.18), 0.02, 10)
    for k in range(4):      # boots under the bunk
        x, z = 1.32 + 0.2 * (k % 2), -0.95 - 0.28 * (k // 2)
        s.box("dark", (x - 0.055, D, z - 0.14), (x + 0.055, D + 0.09, z + 0.12), 0.03)
        s.cyl("leather", (x, D + 0.07, z + 0.06), (x, D + 0.3, z + 0.07), 0.058, 0.066, 14)
    s.cbox("paper", (1.944, 0.42, -0.2), (0.004, 0.3, 0.42), 0)
    s.cbox("robin", (1.941, 0.42, -0.2), (0.003, 0.16, 0.16), 0, (0.785, 0, 0))
    s.cbox("paper", (1.944, 0.38, -0.9), (0.004, 0.2, 0.15), 0, (0.06, 0, 0))
    # gear locker front: double doors, louvres, a helmet hook
    s.box("umber", (-1.956, D + 0.05, -1.0), (-1.948, 1.3, -0.994), 0)
    for z in (-1.25, -0.75):
        s.box("dark", (-1.948, 0.12, z - 0.21), (-1.94, 1.22, z + 0.21), 0)
        s.box("teal", (-1.94, 0.14, z - 0.19), (-1.934, 1.2, z + 0.19), 0.006)
        for i in range(7):
            s.box("dark", (-1.932, 0.86 + i * 0.03, z - 0.14), (-1.928, 0.872 + i * 0.03, z + 0.14), 0)
        s.box("steel", (-1.934, 0.35, z + 0.1), (-1.905, 0.42, z + 0.14), 0.005)
        s.box("steel", (-1.934, 0.62, z + 0.1), (-1.905, 0.69, z + 0.14), 0.005)
    # hooks and a folded work coat by the cockpit door
    for z in (-4.55, -4.2):
        s.box("umber", (-0.55, 1.15, z), (-0.5, 1.2, z + 0.05), 0.008)
        s.tube("steel", [(-0.54, 1.17, z + 0.025), (-0.48, 1.14, z + 0.025), (-0.47, 1.2, z + 0.025)], 0.008, 0.02, 6)
    s.loft("canvas", [[(-0.56 + i, 0.5, -4.48), (-0.56 + i, 0.5, -4.26), (-0.5 + i, 0.56, -4.26), (-0.44 + i, 0.5, -4.26), (-0.44 + i, 0.5, -4.48)]
                      for i in (0, 0.03, 0.06, 0.09)], (True, True), smooth=60)
    # extinguisher bracket on the forward bulkhead
    for y in (0.17, 0.42):
        s.box("umber", (-0.51, y - 0.015, -4.69), (-0.19, y + 0.015, -4.665), 0.004)
        s.ring("umber", (-0.35, y, -4.61), (0, 1, 0), 0.075, 0.007, 18, 6)

    # ---- cargo hold: hatch, crates, lashings, tie-downs
    s.box("umber", (-0.62, D, 1.45), (0.62, D + 0.008, 2.55), 0.003)
    s.box("tread", (-0.57, D, 1.5), (0.57, D + 0.013, 2.5), 0.003)
    s.tube("hazard", [(-0.12, D, 2.39), (-0.12, D + 0.03, 2.39), (0.12, D + 0.03, 2.39), (0.12, D, 2.39)], 0.008, 0.02, 6)
    for x in (-0.62, 0.62):
        s.box("umber", (x - 0.025, D, 1.42), (x + 0.025, D + 0.018, 2.58), 0.004)
    for i in range(8):
        s.box("dark", (-0.55 + i * 0.15, D + 0.014, 1.52), (-0.53 + i * 0.15, D + 0.017, 2.48), 0.001)
    # starboard forward crate, stacked small crate above it, lashing straps
    s.box("ply", (1.35, D, 0.75), (1.95, 0.2, 1.55), 0.02)
    s.box("teal", (1.4, 0.2, 0.85), (1.92, 0.52, 1.45), 0.02)
    for y in (-0.42, 0.02):
        s.box("umber", (1.33, y, 0.73), (1.95, y + 0.045, 0.77), 0.006)
    s.tube("rubber", [(1.3, D, 1.15), (1.3, 0.22, 1.15), (1.36, 0.56, 1.15), (1.92, 0.56, 1.15), (1.98, 0.22, 1.15), (1.98, D, 1.15)], 0.018, 0.05, 6)
    s.tube("hazard", [(1.32, 0.6, 0.98), (1.32, 0.93, 0.98), (1.32, 0.93, 1.34), (1.32, 0.6, 1.34)], 0.012, 0.04, 6)
    s.bars("umber", [((1.35, 0.93, 0.98), (1.35, 0.93, 1.34))], 0.012, 6)
    # starboard aft shelf with netted parcels
    s.box("ply", (1.42, D, 2.0), (1.95, 0.32, 3.25), 0.02)
    s.box("umber", (1.4, 0.3, 1.96), (1.95, 0.36, 3.28), 0.012)
    for k, (z, m, h) in enumerate(((2.15, "canvas", 0.35), (2.52, "primer", 0.28), (2.9, "robin", 0.32))):
        s.box(m, (1.48, 0.36, z), (1.9, 0.36 + h, z + 0.3), 0.02)
    for z in (2.25, 2.65, 3.05):
        s.tube("rubber", [(1.45, 0.36, z), (1.44, 0.7, z + 0.05), (1.9, 0.72, z + 0.05), (1.94, 0.54, z)], 0.008, 0.04, 5)
    for x in (1.48, 1.68, 1.88):
        s.tube("rubber", [(x, 0.36, 2.05), (x, 0.7, 2.55), (x, 0.36, 3.15)], 0.008, 0.04, 5)
    # port forward lashing locker (ahead of the airlock doorway)
    s.box("teal", (-1.95, D, 0.75), (-1.45, 0.32, 1.55), 0.02)
    s.box("umber", (-1.95, 0.3, 0.73), (-1.45, 0.36, 1.57), 0.012)
    s.box("hazard", (-1.46, 0.03, 0.92), (-1.44, 0.28, 1.1), 0.004)
    s.ring("steel", (-1.44, 0.2, 1.32), (1, 0, 0), 0.07, 0.01, 18, 6)
    for z in (0.85, 1.1, 1.35):
        s.box("dark", (-1.46, 0.36, z - 0.025), (-1.44, 0.5, z + 0.025), 0.004)
    # tie-down rings in the floor, a ratchet strap left on the hatch, hazard edges
    for x, z in ((-1.55, 1.0), (1.5, 1.75), (-1.55, 3.05), (1.1, 2.85), (0.95, 1.0), (-1.25, 2.2)):
        s.ring("steel", (x, D + 0.012, z), (0, 1, 0), 0.055, 0.009, 16, 6)
        s.box("umber", (x - 0.07, D, z - 0.04), (x + 0.07, D + 0.014, z + 0.04), 0.003)
    s.tube("rubber", [(-1.5, D + 0.03, 0.98), (-0.9, D + 0.03, 1.35), (-0.4, D + 0.03, 2.6), (0.4, D + 0.03, 2.95), (1.05, D + 0.03, 2.85)], 0.018, 0.12, 6)
    s.box("steel", (-0.98, D + 0.012, 1.26), (-0.84, D + 0.05, 1.4), 0.004)
    for x in (-1.9, 1.9):
        s.box("hazard", (x - 0.025, D, 0.7), (x + 0.025, D + 0.012, 3.3), 0.003)
    # hold labels and wall netting
    for k in (0, 3, 6):
        s.tube("rubber", [(-1.942, 0.2 + k * 0.1, 0.75), (-1.92, 0.25 + k * 0.1, 1.5), (-1.942, 0.2 + k * 0.1, 2.25)], 0.007, 0.03, 5)
    # airlock inner surround and hold-side hand rail
    for x in (-2.03, -2.165):
        s.box("robin", (x - 0.013, D, 2.26), (x + 0.013, 1.44, 2.34), 0.006)
        s.box("robin", (x - 0.013, D, 3.16), (x + 0.013, 1.44, 3.24), 0.006)
        s.box("robin", (x - 0.013, 1.35, 2.26), (x + 0.013, 1.44, 3.24), 0.006)
    s.tube("hazard", [(-1.93, 0.95, 0.75), (-1.93, 0.95, 1.4), (-1.93, 0.95, 2.2)], 0.016, 0.05, 8)
    s.text("CARGO HOLD", (0, 1.43, 3.282), 0.075, (0, PI, 0), "chalk")
    s.text("AIRLOCK", (-1.94, 1.4, 2.75), 0.05, (0, PI / 2, 0), "chalk")
    s.text("CARGO HATCH", (0, 1.43, 0.708), 0.075, (0, 0, 0), "chalk")
    s.text("COCKPIT", (-1.05, 1.43, -4.69), 0.05, (0, 0, 0), "chalk")
    s.text("ENGINEERING", (0, 1.43, 3.515), 0.06, (0, 0, 0), "chalk")

    # ---- airlock chamber: bench, bottles, hatch surrounds
    s.box("umber", (-3.5, -0.22, 1.62), (-2.2, -0.18, 1.9), 0.01)
    s.box("strip", (-3.25, C - 0.03, 2.5), (-2.65, C, 2.66), 0)
    for x in (-3.38, -3.2):
        s.tank(("teal", "tank")[0 if x < -3.3 else 1], (x, D + 0.02, 3.7), (x, 0.15, 3.7), 0.08, 14)
        s.cyl("steel", (x, 0.14, 3.7), (x, 0.2, 3.7), 0.02, n=8)
    s.ring("umber", (-3.3, 0.62, 1.6), (0, 1, 0), 0.075, 0.007, 18, 6)
    s.tube("hazard", [(-2.35, 0.1, 3.76), (-2.35, 0.1, 3.68), (-2.35, 0.9, 3.68), (-2.35, 0.9, 3.76)], 0.016, 0.04, 6)

    # ---- engineering: life support, breakers, pipe wall, spares
    for sx in (-1, 1):
        s.box("strip", (sx * 1.15 - 0.03, C - 0.03, 4.0), (sx * 1.15 + 0.03, C, 5.5), 0)
    s.tank("tank", (-1.45, 0.8, 4.55), (-1.45, 0.8, 5.25), 0.19, 20)
    for z in (4.67, 5.13):
        s.tube("copper", [(-1.45, 0.98, z), (-1.45, 1.2, z), (-1.69, 1.2, z)], 0.02, 0.05)
    for k in range(9):
        s.box("dark", (-1.152, -0.45 + k * 0.05, 4.55), (-1.143, -0.425 + k * 0.05, 5.16), 0)
    parts.gauge(s, (-1.15, 0.38, 4.9), (0, PI / 2, 0), "HEAT")
    parts.gauge(s, (-1.15, 0.38, 4.76), (0, PI / 2, 0), "FUEL")
    parts.gauge(s, (-1.15, 0.1, 5.45), (0, PI / 2, 0), "AIR")
    for j in range(4):
        for i in range(8):
            y, z = 0.95 - j * 0.26, 4.02 + i * 0.112
            s.box("dark", (1.252, y - 0.06, z - 0.035), (1.264, y + 0.06, z + 0.035), 0)
            s.box("robin" if (i * 3 + j) % 13 == 0 else "chalk", (1.238, y + 0.005, z - 0.012), (1.258, y + 0.04, z + 0.012), 0.003)
    for k, (x, m, r) in enumerate(((-1.0, "copper", 0.035), (-0.88, "copper", 0.035), (-0.72, "steel", 0.05), (0.75, "robin", 0.025), (0.85, "copper", 0.03), (1.0, "foil", 0.07))):
        s.tube(m, [(x, D, 5.82), (x, 0.55 + 0.1 * (k % 3), 5.82), (x + 0.1, 0.8 + 0.1 * (k % 3), 5.82), (x + 0.1, C, 5.82)], r, 0.08, 10)
    for x, y in ((-0.72, 0.1), (0.85, 0.3)):
        s.cyl("steel", (x, y, 5.8), (x, y, 5.68), 0.022, n=8)
        s.ring("robin", (x, y, 5.68), (0, 0, 1), 0.09, 0.012, 20, 6)
        s.bars("robin", [((x - 0.09, y, 5.68), (x + 0.09, y, 5.68)), ((x, y - 0.09, 5.68), (x, y + 0.09, 5.68))], 0.007)
    for k in range(3):
        s.box(("canvas", "teal", "primer")[k], (1.3, -0.1, 5.25 + k * 0.18), (1.68, 0.13 + 0.04 * k, 5.42 + k * 0.18), 0.02)

s.logo((0.45, 0.95, -4.691), 0.55)
s.text("GEAR", (-1.543, 1.24, -1.0), 0.055, (0, PI / 2, 0), "chalk")
s.text("GALLEY", (1.294, 1.28, -3.3), 0.06, (0, -PI / 2, 0), "chalk")

# --------------------------------------------------------------------------------------------- scripts
N = s.node
arr = lambda *v: "PackedStringArray(" + ", ".join(f'"{x}"' for x in v) + ")"
N("PilotSeat", "seat", (P1, -0.23, SEATZ), EyeOffset="Vector3(0, 0.85, 0.1)", ExitOffset="Vector3(0.5, -0.42, 1.05)", Role=0)
N("LoadMasterSeat", "seat", (P2, -0.23, SEATZ), EyeOffset="Vector3(0, 0.85, 0.1)", ExitOffset="Vector3(-0.4, -0.42, 1.05)", Role=1, Prompt='"Sit at the load station"')
for name, x, page in (("MfdRadar", P1 - 0.5, 1), ("MfdSystems", P1, 0), ("MfdPower", P1 + 0.48, 4),
                      ("MfdNav", P2 - 0.46, 3), ("MfdDamage", P2 + 0.04, 2), ("MfdLoadRadar", P2 + 0.52, 1)):
    N(name, "mfd", (x, -0.02, AFT - 4.235), (tilt, 0, 0), Page=page, SizeM="Vector2(0.42, 0.32)" if name in ("MfdSystems", "MfdDamage") else "Vector2(0.38, 0.3)")
N("MfdCaution", "mfd", (P1, CP - 0.19, AFT - 4.25), (0.25, 0, 0), Page=5, SizeM="Vector2(0.3, 0.12)", Resolution="Vector2i(640, 256)")
N("MasterCaution", "caution", (P1 + 0.2, 0.2, AFT - 4.35), (-0.2, 0, 0))
N("FleetConsole", "fleet", (-0.1, 0.82, -4.67), None, {}, SizeM="Vector2(0.55, 0.37)")
N("AvionicsPanel", "repair", (0.85, 0.3, -4.67), None, Title='"Avionics and gun access"', Slots=arr("sensors", "shield", "capacitor", "hardpoint_nose", "weapon_nose"))
N("HoldPanel", "repair", (-0.95, 0.5, 3.345), (0, PI, 0), Title='"Hold and thruster access"', Slots=arr("cargo", "rcs", "radiator"))
N("EngineeringPanel", "repair", (0.0, 0.45, 5.875), (0, PI, 0), Title='"Engine access"', Slots=arr("reactor", "main_engine", "decoy_dispenser", "long_range_drive", "life_support"))
N("CabinBreaches", "breaches")
N("ExtinguisherStation", "extinguisher", (-0.35, 0.33, -4.66), None, {"Ship": "..", "Mesh": "../ExtinguisherStation/Bottle"})
s.tail.append(f'[node name="Bottle" type="MeshInstance3D" parent="ExtinguisherStation"]\nposition = Vector3(0, 0, -0.035)\nmesh = {s.sub("CylinderMesh", {"material": s.material("robin", "round_part"), "top_radius": 0.07, "bottom_radius": 0.07, "height": 0.44, "radial_segments": 16})}\n')
N("CabinFires", "fires", links={"Ship": "..", "Extinguisher": "../ExtinguisherStation"})
N("Airlock", "airlock", (-3.35, 0.55, 2.75), OuterOffset="Vector3(-4.9, 0.35, 2.75)", InnerStandPoint="Vector3(-2.6, -0.65, 2.75)", AirlockId='"port_airlock"',
  OpeningCenter="Vector3(-3.72, 0.325, 2.75)", OpeningNormal="Vector3(-1, 0, 0)", OpeningSize="Vector2(0.9, 1.95)", PanelMaterial=s.material("teal", None))
N("AirlockPanel", "airlock_panel", (-2.85, 0.6, 1.63), AirlockId='"port_airlock"')
N("AirlockPanelHold", "airlock_panel", (-1.92, 0.55, 2.15), (0, PI / 2, 0), AirlockId='"port_airlock"')
door = {"Grid": "../Hull", "Ship": ".."}
N("CockpitDoor", "door", (-1.05, 0.35, -4.8), None, door, Size="Vector3(0.8, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"cockpit_door"', PanelMaterial=s.material("sage", None))
N("HoldDoor", "door", (0.0, 0.35, 0.6), None, door, Size="Vector3(1.1, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"hold_door"', PanelMaterial=s.material("sage", None))
N("AirlockInnerDoor", "door", (-2.025, 0.35, 2.75), (0, PI / 2, 0), door, Size="Vector3(0.84, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"airlock_inner"', PanelMaterial=s.material("sage", None))
N("EngineeringDoor", "door", (0.0, 0.35, 3.4), None, door, Size="Vector3(0.8, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"engineering_door"', PanelMaterial=s.material("sage", None))
N("CargoAccess", "cargo", (0.0, D + 0.1, 2.0), Prompt='"Cargo hold"')
N("SuitLocker", "locker", (-1.5, 0.35, -1.0), links={})
s.lamp("CockpitLight", (PODX, 1.15, -6.2), 5.5, 0.8)
s.lamp("MessLightFwd", (0.0, 1.2, -3.6), 5.5, 0.9)
s.lamp("MessLightAft", (0.2, 1.2, -0.8), 4.5, 0.8)
s.lamp("HoldLightFwd", (0.0, 1.2, 1.3), 4.5, 0.85)
s.lamp("HoldLightAft", (0.0, 1.2, 2.8), 4.5, 0.85)
s.lamp("AirlockLight", (-3.0, 1.25, 2.7), 3.0, 0.8)
s.lamp("EngineeringLight", (0.0, 1.2, 4.7), 4.2, 0.8)
s.glow("TableGlow", (-1.5, 0.85, -2.95), 1.8, 0.65)
s.glow("BunkGlow", (1.72, 0.82, -0.4), 1.6, 0.5)
s.work_light("HatchLight", (-3.8, 1.78, 2.75), (-1.2, PI / 2, 0), 7, 4, 62)
s.work_light("NoseLight", (PODX, -0.3, AFT - 5.9), (-0.12, 0, 0), 50, 7, 34)
s.work_light("RackLight", (2.0, 3.1, 2.6), (-0.7, 0, 0), 6, 2.5, 55)
s.probe("MessProbe", (-2.1, D, -4.8), (2.1, C, 0.6))
s.probe("HoldProbe", (-2.1, D, 0.6), (2.1, C, 3.4))
s.probe("CockpitProbe", (-3.85, D, -8.0), (-0.25, CP, -4.8))

s.walkable((0, D, -1.5), [(-1.05, -5.8), (0.85, -2.9), (-0.8, -2.9), (0, 2.0), (-2.55, 2.75), (-3.35, 2.75), (0, 4.8), (0.8, -1.0), (1.25, 2.4), (-1.2, 1.2)], D)
with open("Data/Ships/ruddock_dray.json") as f:
    import json
    zones = json.load(f)["cabin"]["zones"]
s.check()
s.write((0, D, -1.5), [
    ("CabinHull", (-2.45, -1.45, -4.95), (2.4, 2.2, 6.3)), ("Wheelhouse", (-4.0, -1.2, -9.5), (0.05, 1.85, -4.8)),
    ("AirlockPod", (-3.72, -0.9, 1.3), (-2.45, 1.9, 4.0)), ("RoofRack", (-1.75, 2.2, 0.95), (1.75, 3.2, 3.3)),
    ("FlankTanks", (2.45, -1.1, -1.8), (3.9, 1.65, 3.3)), ("SpareTank", (-3.1, -0.1, 4.0), (-2.25, 0.6, 5.6)),
    ("Fin", (1.4, 2.1, 3.25), (3.4, 5.5, 5.95)), ("Engine", (-2.0, -1.3, 6.1), (2.0, 2.1, 10.9))])
