#!/usr/bin/env python3
"""Generates Scenes/Ships/Tinker.tscn: Ruddock Yard's starter runabout. Run from the repo root: python3 Tools/ruddock_tinker.py

Ship frame: +X starboard, +Y up, -Z forward; deck top at y = -0.65, feet at y = -1.62 (a pad's deck). Data: Data/Ships/ruddock_tinker.json.
The cockpit pod sits to port with the propellant beside it, the airlock is a port pod, the one radiator fin leans to starboard.
"""
import math

from ruddock import Ship, add3, lerp, octagon

D, C = -0.65, 1.45      # deck top, ceiling
s = Ship("Tinker", "ruddock_tinker")
PI = math.pi

# --------------------------------------------------------------------------------------------- walls and floors (solid)
W = s.wall
W("FloorCabin", (-1.6, D - 0.1, -1.7), (1.6, D, 3.5), "tread")
W("FloorCockpit", (-2.4, D - 0.1, -4.6), (0, D, -1.7), "tread")
W("FloorAirlock", (-3.1, D - 0.1, 0.5), (-1.6, D, 2.3), "grating")
W("CeilingCabin", (-1.6, C, -1.7), (1.6, C + 0.1, 3.5), "cream")
W("CeilingCockpit", (-2.45, C, -4.3), (0.05, C + 0.1, -1.7), "cream")
W("CeilingAirlock", (-2.95, C, 0.5), (-1.6, C + 0.1, 2.3), "cream")
# cockpit
for x0, x1 in ((-2.5, -2.3), (-0.1, 0.1)):
    W("CockpitWallLow", (x0, D, -4.6), (x1, 0.18, -1.6), "sage")
    W("CockpitWallAft", (x0, 0.18, -2.9), (x1, C, -1.6), "sage")
    W("CockpitGlazing", (x0 * 0.5 + x1 * 0.5 - 0.03, 0.18, -4.6), (x0 * 0.5 + x1 * 0.5 + 0.03, C, -2.9), "dark", hidden=True)
W("CockpitFront", (-2.5, D, -4.7), (0.1, 0.1, -4.5), "dark")
W("CockpitFrontGlazing", (-2.5, 0.1, -4.62), (0.1, C, -4.56), "dark", hidden=True)
# bulkhead with the door at x = -0.8
W("BulkheadPort", (-2.5, D, -1.8), (-1.25, C, -1.6), "sage")
W("BulkheadStarboard", (-0.35, D, -1.8), (1.6, C, -1.6), "sage")
W("BulkheadHeader", (-1.25, 1.35, -1.8), (-0.35, C, -1.6), "sage")
# cabin; the port wall has the airlock door at z = 1.4
W("CabinWallPortFwd", (-1.7, D, -1.6), (-1.5, C, 0.95), "cream")
W("CabinWallPortAft", (-1.7, D, 1.85), (-1.5, C, 3.4), "cream")
W("CabinWallPortHeader", (-1.7, 1.35, 0.95), (-1.5, C, 1.85), "cream")
W("CabinWallStarboard", (1.5, D, -1.6), (1.6, C, 3.4), "cream")
W("CabinAftBulkhead", (-1.7, D, 3.4), (1.6, C, 3.5), "sage")
# airlock chamber, hatch opening 1.0 x 1.9 at z = 1.4
W("AirlockFwd", (-3.05, D, 0.45), (-1.7, C, 0.6), "cream")
W("AirlockAft", (-3.05, D, 2.2), (-1.7, C, 2.35), "cream")
W("AirlockOuterFwd", (-3.05, D, 0.45), (-2.9, C, 0.9), "umber")
W("AirlockOuterAft", (-3.05, D, 1.9), (-2.9, C, 2.35), "umber")
W("AirlockOuterHeader", (-3.05, 1.3, 0.9), (-2.9, C, 1.9), "umber")
W("Doorstep", (-3.55, D - 0.06, 0.85), (-3.05, D, 1.95), "grating")

# --------------------------------------------------------------------------------------------- pressure hull
# Cabin: a cut-cornered barrel, open to port where the airlock pod plugs in
sec = lambda z, i=0.0: octagon(-1.85 + i, 1.85 - i, -1.15 + i, 1.85 - i, 0.42, z, 0.5)
s.loft("putty", [sec(-1.64), sec(0.4), sec(2.4), sec(3.5), sec(3.62, 0.07), sec(3.8, 0.3)], (False, True), skip={(1, 4)}, smooth=25)
front = [(0.16, -1.15), (1.35, -1.15), (1.85, -0.65), (1.85, 1.43), (1.43, 1.85), (0.16, 1.85)]
s.loft("putty", [[(x, y, -1.6) for x, y in front], [(x, y, -1.8) for x, y in front], [(0.16 + (x - 0.16) * 0.9, 0.35 + (y - 0.35) * 0.9, -1.98) for x, y in front]], (False, True))
for z in (-1.66, 0.36, 2.5, 3.46):      # hoop frames outside the skin
    hoop = [p for p in octagon(-1.87, 1.87, -1.17, 1.87, 0.42, z, 0.5)]
    for k, (a, b) in enumerate(zip(hoop, hoop[1:] + hoop[:1])):
        if not (z == -1.66 and k in (3, 4, 5, 6)):
            s.tube("umber", [a, b], 0.045, n=6)
# Cockpit pod: a stack of plan outlines, glazed between the belt and the brow
plan = [(-1.85, -0.35), (-2.6, -1.5), (-2.6, -2.9), (-2.6, -4.7), (-1.95, -5.4), (-0.45, -5.4), (0.2, -4.7), (0.2, -2.9), (0.2, -1.72)]
def pod(y, grow=0.0, nose=0.0, rear=None):
    """The pod's outline at height y, grown outward and its nose pushed forward."""
    out = []
    for i, (x, z) in enumerate(plan):
        side = -1 if x < -1.2 else 1
        out.append((x + side * grow * (0 if i == 0 else 1), y, z - (nose if i in (4, 5) else nose * 0.35 if i in (3, 6) else 0) - (grow if 3 <= i <= 6 else 0)))
    return out
belt, brow = pod(0.2), [(-1.85, 1.5, -0.35), (-2.52, 1.5, -1.5), (-2.52, 1.5, -2.9), (-2.52, 1.5, -4.4), (-1.88, 1.5, -4.78), (-0.52, 1.5, -4.78), (0.12, 1.5, -4.4), (0.12, 1.5, -2.9), (0.12, 1.5, -1.72)]
s.loft("putty", [pod(-1.15, -0.45, -0.1), pod(-0.95, -0.12, 0.2), pod(-0.55, 0.0, 0.42)], (True, False), closed=False, smooth=25)
s.loft("robin", [pod(-0.55, 0.0, 0.42), pod(-0.2, 0.0, 0.42)], (False, False), closed=False)      # the robin's breast: Ruddock's red band round the nose
s.loft("putty", [pod(-0.2, 0.0, 0.42), pod(0.08, 0.0, 0.16), belt], (False, False), closed=False, smooth=25)
panes = {(0, k) for k in (2, 3, 4, 5, 6)}
s.loft("putty", [belt, brow], (False, False), closed=False, skip=panes)
for k in (2, 3, 4, 5, 6):
    s.add("glass", [(brow[k], brow[k + 1], belt[k + 1], belt[k])], outward=False)
s.loft("putty", [[add3(p, (0, -0.02, 0)) for p in brow], *[[(-1.2 + (x + 1.2) * f, y, -2.6 + (z + 2.6) * g) for x, _, z in brow] for y, f, g in ((1.5, 1.05, 1.07), (1.6, 1.05, 1.07), (1.74, 0.94, 0.95), (1.82, 0.7, 0.8))]], (True, True), smooth=20)
for k in range(2, 8):      # window frame, seals and corner castings
    s.tube("umber", [belt[k], brow[k]], 0.05, n=8)
    s.ball("umber", belt[k], 0.065, 8)
for k in range(2, 7):
    s.tube("umber", [belt[k], belt[k + 1]], 0.045, n=8)
    s.tube("umber", [brow[k], brow[k + 1]], 0.045, n=8)
for a, b in ((4, 5),):      # bar guard and wiper on the big pane
    for t in (0.33, 0.67):
        s.tube("umber", [add3(lerp(belt[a], belt[b], t), (0, 0, -0.03)), add3(lerp(brow[a], brow[b], t), (0, 0, -0.03))], 0.014, n=6)
# nose: bumper, tow eyes, floodlights, handrails
s.tube("umber", [(-2.55, -0.9, -4.5), (-2.4, -0.8, -5.5), (-1.95, -0.75, -6.1), (-0.45, -0.75, -6.1), (0.05, -0.8, -5.5), (0.15, -0.9, -4.5)], 0.055, 0.15, 10)
for x in (-1.75, -0.65):
    s.tube("umber", [(x, -0.75, -6.1), (x, -0.9, -5.4)], 0.04)
    s.ring("hazard", (x, -0.86, -6.14), (1, 0, 0), 0.07, 0.022, 14, 6)
    s.cyl("dark", (x, -0.36, -5.72), (x, -0.36, -5.92), 0.11, 0.13, 16, 0.01)
    s.cyl("flood", (x, -0.36, -5.915), (x, -0.36, -5.925), 0.105, n=16)
s.box("umber", (-1.75, 1.62, -4.95), (-0.65, 1.7, -4.75))      # light bar on the brow
for k in range(4):
    x = -1.62 + k * 0.28
    s.box("dark", (x - 0.11, 1.69, -4.98), (x + 0.11, 1.86, -4.8), 0.02)
    s.box("flood" if k != 2 else "dark", (x - 0.09, 1.71, -4.99), (x + 0.09, 1.84, -4.975), 0)     # one lamp is dead

# Airlock pod
air = lambda x, i: [(x, y, z) for y, z in ((-0.85 + i, 0.75), (-0.4, 0.33 + i), (1.3, 0.33 + i), (1.72 - i, 0.7), (1.72 - i, 2.1), (1.3, 2.47 - i), (-0.4, 2.47 - i), (-0.85 + i, 2.05))]
s.loft("putty", [air(-1.6, 0), air(-2.85, 0), air(-3.06, 0.06)], (False, False))
rim = air(-3.06, 0.06)
hole = [(-3.06, D, 0.9), (-3.06, D, 0.9), (-3.06, 1.3, 0.9), (-3.06, 1.3, 0.9), (-3.06, 1.3, 1.9), (-3.06, 1.3, 1.9), (-3.06, D, 1.9), (-3.06, D, 1.9)]
s.loft("robin", [rim, hole], (False, False))
for y in (D - 0.02, 1.38):      # the hatch hangs on rails like a barn door
    s.box("umber", (-3.19, y - 0.04, 0.8), (-3.06, y + 0.02 if y < 0 else y + 0.05, 3.15), 0.01)
for z in (2.75, 3.1):
    s.bars("umber", [((-3.12, 1.4, z), (-1.85, 1.2, z)), ((-3.12, -0.68, z), (-1.85, -0.5, z))], 0.03)
for z in (0.62,):
    s.tube("hazard", [(-3.06, -0.2, z), (-3.2, -0.2, z), (-3.2, 1.1, z), (-3.06, 1.1, z)], 0.02, 0.05)
s.bars("umber", [((-3.5, D - 0.03, 0.95), (-3.0, -0.84, 0.95)), ((-3.5, D - 0.03, 1.85), (-3.0, -0.84, 1.85))], 0.025)
s.box("dark", (-3.16, 1.5, 1.2), (-3.0, 1.62, 1.6))
s.box("lamp", (-3.165, 1.52, 1.23), (-3.155, 1.6, 1.57), 0)

# --------------------------------------------------------------------------------------------- what hangs outside
# Starboard flank: two long tanks in cradles, the lower a second-hand replacement
for y, m, band, z0, z1 in ((0.78, "tank", "robin", -1.55, 2.75), (-0.22, "teal", "hazard", -1.2, 2.95)):
    s.tank(m, (2.36, y, z0), (2.36, y, z1), 0.45, 28)
    for z in (-0.75, 0.75, 2.2):
        s.ring("steel", (2.36, y, z), (0, 0, 1), 0.455, 0.016, 28, 6)
        s.box("steel", (1.82, y - 0.09, z - 0.05), (2.0, y + 0.09, z + 0.05))
    s.turned(band, (2.36, y, 0), (2.36, y, 0.4), [(0, 0.45), (0.002, 0.454), (0.398, 0.454), (0.4, 0.45)], 28)
    s.cyl("steel", (2.36, y, z0 - 0.1), (2.36, y, z0 + 0.06), 0.07, n=12, c=0.01)      # valve head and wheel
    s.ring("robin", (2.36, y, z0 - 0.14), (0, 0, 1), 0.09, 0.012, 16, 6)
    s.bars("steel", [((2.27, y, z0 - 0.14), (2.45, y, z0 - 0.14)), ((2.36, y - 0.09, z0 - 0.14), (2.36, y + 0.09, z0 - 0.14))], 0.008)
    s.tube("copper", [(2.36, y, z1 - 0.05), (2.36, y, 3.35), (2.05, y, 3.75), (1.2, 0.35 + y * 0.3, 3.95), (0.9, 0.35 + y * 0.3, 4.2)], 0.035, 0.12)
s.bars("umber", [((1.85, 1.36, z), (2.85, 1.3, z)) for z in (-0.75, 0.75, 2.2)] + [((2.85, 1.3, z), (2.85, -0.75, z)) for z in (-0.75, 0.75, 2.2)] +
       [((2.85, -0.75, z), (1.6, -0.85, z)) for z in (-0.75, 0.75, 2.2)] + [((2.85, y, -0.75), (2.85, y, 2.2)) for y in (1.3, -0.75)] + [((2.85, -0.75, -0.75), (2.85, 1.3, 0.75))], 0.032)
# Beside the cockpit: the main propellant sphere in its cage, sensors and the gun ahead of it
s.ball("foil", (1.15, 0.32, -2.95), 0.78, 28)
s.ring("steel", (1.15, 0.32, -2.95), (0, 1, 0), 0.79, 0.025, 32, 6)
s.ring("steel", (1.15, 0.32, -2.95), (1, 0, 0), 0.79, 0.02, 32, 6)
s.cyl("steel", (1.15, 1.06, -2.95), (1.15, 1.24, -2.95), 0.16, n=14, c=0.02)
s.tube("copper", [(1.15, 1.2, -2.95), (1.15, 1.42, -2.95), (1.15, 1.42, -2.2), (1.15, 1.2, -1.9)], 0.045, 0.12)
s.tube("steel", [(1.3, 1.18, -2.95), (1.62, 1.3, -2.8), (1.62, 1.3, -2.1), (1.62, 0.9, -1.85)], 0.022, 0.1)
cage = [(0.32, -0.72), (2.0, -0.72), (2.0, 1.32), (0.32, 1.32)]
near, far = [(x, y, -1.9) for x, y in cage], [(0.42 + (x - 0.42) * 0.85, y * 0.85 + 0.04, -4.05) for x, y in cage]
s.bars("umber", [(near[k], far[k]) for k in range(4)] + [(far[k], far[(k + 1) % 4]) for k in range(4)] + [(far[0], far[2]), (near[1], far[2])], 0.045, 8)
for p in far:
    s.ball("umber", p, 0.07, 8)
s.cyl("umber", (1.1, 0.3, -4.0), (1.1, 0.3, -4.35), 0.12, n=14, c=0.01)      # sensor head on the cage: dish and boom
s.turned("tank", (1.1, 0.3, -4.3), (1.1, 0.3, -4.62), [(0, 0.08), (0.02, 0.2), (0.1, 0.36), (0.2, 0.44), (0.21, 0.42), (0.11, 0.33), (0.05, 0.0)], 28)
s.cyl("steel", (1.1, 0.3, -4.35), (1.1, 0.3, -4.75), 0.018, n=8)
s.cyl("dark", (1.1, 0.3, -4.72), (1.1, 0.3, -4.8), 0.045, 0.03, 10)
s.bars("steel", [((1.1 + 0.4 * math.cos(a), 0.3 + 0.4 * math.sin(a), -4.48), (1.1, 0.3, -4.74)) for a in (0.5, 2.6, 4.7)], 0.008)
s.box("umber", (0.9, -1.1, -3.6), (1.3, -0.72, -1.9), 0.03)      # AC-20 slung under the cage
s.cyl("dark", (1.1, -0.95, -3.55), (1.1, -0.95, -4.05), 0.085, n=14, c=0.01)
s.cyl("steel", (1.1, -0.95, -4.0), (1.1, -0.95, -4.78), 0.038, n=12)
s.cyl("dark", (1.1, -0.95, -4.74), (1.1, -0.95, -4.9), 0.06, n=12, c=0.01)
s.box("primer", (1.3, -1.05, -3.1), (1.62, -0.75, -2.3), 0.02)      # ammunition box
s.bars("umber", [((1.1, -0.72, -3.3), (1.2, far[0][1], -4.05)), ((1.1, -0.72, -3.4), (0.4, far[0][1], -4.05))], 0.03)

# The one radiator fin, canted to starboard
with s.at((1.35, 1.72, 2.0), (0, 0, -0.38)):
    trap = lambda x, i: [(x, 0.2 + i, -1.55 + i), (x, 2.5 - i, -0.75 + i), (x, 2.5 - i, 1.55 - i), (x, 0.2 + i, 1.55 - i)]
    s.loft("fin", [trap(-0.035, 0.05), trap(-0.02, 0.0), trap(0.02, 0.0), trap(0.035, 0.05)])
    edge = trap(0, -0.01)
    for a, b in zip(edge, edge[1:] + edge[:1]):
        s.tube("umber", [a, b], 0.05, n=8)
        s.ball("umber", a, 0.055, 8)
    for x in (-0.06, 0.06):
        for y in (0.45, 0.95, 1.45, 1.95, 2.3):      # coolant runs
            z0 = -1.55 + 0.8 * (y - 0.2) / 2.3
            s.tube("copper", [(x, y, z0 + 0.08), (x, y, 1.45)], 0.018, n=6)
        s.tube("copper", [(x, 0.0, 1.4), (x, 2.3, 1.4)], 0.028)
        s.tube("copper", [(x, 0.0, -1.35), (x, 0.45, -1.38), (x, 2.3, -0.68)], 0.028, 0.06)
    with s.at((0.036, 1.2, 0.55), (0, PI / 2, 0)):      # a patched leak
        s.plate("bare", [(-0.35, -0.3, 0), (0.33, -0.28, 0), (0.35, 0.3, 0), (-0.33, 0.27, 0)], 0.012, "steel", 0.16)
    for z in (-1.1, 0.0, 1.1):
        s.box("umber", (-0.09, -0.12, z - 0.12), (0.09, 0.26, z + 0.12), 0.02)
s.bars("umber", [((0.75, 1.86, z), (1.95, 3.05, z)) for z in (1.3, 3.0)], 0.035)

# Port roof: a rack with the owner's cargo under a tarpaulin, whip aerials, vents
s.bars("umber", [((-1.35, 2.02, z), (0.25, 2.02, z)) for z in (-0.3, 0.6, 1.5, 2.4)] + [((x, 2.02, -0.3), (x, 2.02, 2.4)) for x in (-1.35, -0.55, 0.25)] +
       [((x, 1.84, z), (x, 2.02, z)) for x in (-1.3, 0.2) for z in (-0.3, 0.6, 1.5, 2.4)], 0.022)
s.loft("canvas", [[(-0.55 + dx * f, y, 0.35 + dz * f) for dx, dz in ((0.68, -0.42), (0.7, 0.1), (0.6, 0.55), (-0.1, 0.6), (-0.66, 0.5), (-0.72, 0), (-0.6, -0.5), (0.1, -0.55))]
                  for y, f in ((2.03, 1.0), (2.2, 1.03), (2.42, 0.93), (2.5, 0.6))], smooth=70)
for x in (-0.95, -0.2):
    s.tube("rubber", [(x, 2.03, -0.28), (x, 2.4, -0.2), (x, 2.53, 0.1), (x, 2.53, 0.6), (x, 2.4, 0.92), (x, 2.03, 1.0)], 0.014, 0.08, 6)
for k, m in enumerate(("robin", "teal", "robin")):      # jerrycans
    s.box(m, (-1.3 + k * 0.24, 2.04, 1.6), (-1.09 + k * 0.24, 2.5, 1.98), 0.03)
    s.tube("umber", [(-1.195 + k * 0.24, 2.49, 1.68), (-1.195 + k * 0.24, 2.55, 1.72), (-1.195 + k * 0.24, 2.55, 1.86), (-1.195 + k * 0.24, 2.49, 1.9)], 0.012, 0.02, 6)
s.box("ply", (-0.45, 2.04, 1.65), (0.15, 2.32, 2.3), 0.012)
s.tube("steel", [(-1.5, 1.6, -0.9), (-1.5, 3.7, -0.75)], 0.012)
s.cyl("umber", (-1.5, 1.55, -0.9), (-1.5, 1.85, -0.9), 0.045, n=10)
s.tube("steel", [(-1.35, 1.6, -0.7), (-1.35, 2.9, -0.55)], 0.009)
s.turned("tank", (-0.6, 1.8, -0.9), (-0.6, 2.05, -0.9), [(0, 0.33), (0.08, 0.33), (0.18, 0.24), (0.22, 0.0)], 24)      # deflector emitter
s.cyl("burnt", (0.55, 1.8, -0.8), (0.55, 2.08, -0.8), 0.13, n=16, c=0.01)      # cabin vent with a rain hat, an old boat part
s.cyl("umber", (0.55, 2.12, -0.8), (0.55, 2.18, -0.8), 0.2, 0.06, 16)
s.bars("umber", [((0.55 + 0.1 * math.cos(a), 2.05, -0.8 + 0.1 * math.sin(a)), (0.55 + 0.1 * math.cos(a), 2.14, -0.8 + 0.1 * math.sin(a))) for a in (0, 2.1, 4.2)], 0.01)

# Patches, hatches and doublers on the skin
def side_plate(m, x, y0, y1, z0, z1, t=0.02, skew=0.02):
    q = [(x, y0, z1), (x, y0 + skew, z0), (x, y1, z0 + skew), (x, y1 - skew, z1)] if x > 0 else [(x, y0, z0), (x, y0 + skew, z1), (x, y1, z1 - skew), (x, y1 - skew, z0)]
    s.plate(m, q, t, "steel")
side_plate("bare", -1.85, 0.1, 0.9, 2.62, 3.4)
side_plate("primer", -2.6, -0.95 + 0.42, 0.05, -2.75, -1.75)
lean = lambda y: -2.6 + 0.08 * (y - 0.2) / 1.3
s.plate("tank", [(lean(0.36), 0.36, -2.78), (lean(0.36), 0.36, -1.72), (lean(1.36), 1.36, -1.72), (lean(1.36), 1.36, -2.78)], 0.018, "steel")      # the maker's plate
s.logo((lean(0.86) - 0.022, 0.86, -2.25), 0.92, (-0.0615, -PI / 2, 0))
s.box("tank", (2.89, 0.12, 0.72), (2.905, 1.3, 2.24), 0.004)      # signboard on the tank rack
s.logo((2.909, 0.82, 1.48), 0.86, (0, PI / 2, 0))
s.logo((-0.1, 0.98, 3.394), 0.42, (0, PI, 0))
side_plate("primer", 1.85, 0.3, 1.2, 2.7, 3.35)
top_plate = lambda m, x0, x1, z0, z1, t=0.02: s.plate(m, [(x0, 1.85, z1), (x1, 1.85, z1), (x1, 1.85, z0), (x0, 1.85, z0)], t, "steel")
top_plate("teal", -1.2, -0.3, 2.55, 3.35)
top_plate("bare", 0.0, 0.75, -0.35, 0.3)
top_plate("primer", -0.2, 0.55, 2.7, 3.3)
for z in (-1.2, 0.0, 3.0):      # spine conduit
    s.box("steel", (0.62, 1.84, z - 0.05), (0.92, 1.96, z + 0.05))
s.tube("rubber", [(0.7, 1.91, -1.5), (0.7, 1.91, 3.3), (0.6, 1.6, 3.7), (0.45, 1.0, 4.1)], 0.035, 0.15)
s.tube("copper", [(0.82, 1.91, -1.5), (0.82, 1.91, 3.3), (0.75, 1.6, 3.7), (0.6, 0.9, 4.3)], 0.03, 0.15)

# --------------------------------------------------------------------------------------------- engine: an open thrust frame, potbelly reactor, one bell
Y = 0.35
corners = [(-1.15, -0.75), (1.15, -0.75), (1.15, 1.45), (-1.15, 1.45)]
a4, b4 = [(x, y, 3.65) for x, y in corners], [(x * 0.72, Y + (y - Y) * 0.72, 5.35) for x, y in corners]
s.bars("umber", [(a4[k], b4[k]) for k in range(4)] + [(b4[k], b4[(k + 1) % 4]) for k in range(4)] + [(a4[k], b4[(k + 1) % 4]) for k in range(4)], 0.055, 8)
for p in a4 + b4:
    s.ball("umber", p, 0.085, 8)
s.turned("steel", (0, Y, 3.75), (0, Y, 5.3), [(0, 0.35), (0.1, 0.55), (0.3, 0.74), (0.6, 0.8), (0.95, 0.76), (1.25, 0.6), (1.5, 0.4)], 32)
for t, r in ((0.35, 0.77), (0.65, 0.81), (0.95, 0.78)):
    s.ring("copper", (0, Y, 3.75 + t), (0, 0, 1), r, 0.035, 36, 8)
for k in range(8):
    a = k * PI / 4 + 0.2
    s.tube("burnt", [(0.5 * math.cos(a), Y + 0.5 * math.sin(a), 3.8), (0.86 * math.cos(a), Y + 0.86 * math.sin(a), 4.2), (0.86 * math.cos(a), Y + 0.86 * math.sin(a), 4.6), (0.42 * math.cos(a), Y + 0.42 * math.sin(a), 5.3)], 0.022, 0.12, 6)
s.box("dark", (-0.35, -0.75, 3.95), (0.35, -0.4, 5.0), 0.03)      # long-range drive core
s.box("hazard", (-0.36, -0.62, 4.2), (0.36, -0.56, 4.3), 0)
s.box("primer", (-1.45, -0.75, 3.7), (-1.1, -0.42, 4.15), 0.02)      # decoy dispenser
for k in range(4):
    s.cyl("dark", (-1.37 + k * 0.065, -0.58, 4.14), (-1.37 + k * 0.065, -0.58, 4.19), 0.024, n=10)
s.cyl("umber", (0, Y, 5.25), (0, Y, 5.45), 1.0, n=36, c=0.04)      # thrust plate
for k in range(12):
    a = k * math.tau / 12
    s.cyl("steel", (0.9 * math.cos(a), Y + 0.9 * math.sin(a), 5.44), (0.9 * math.cos(a), Y + 0.9 * math.sin(a), 5.49), 0.035, n=6)
s.turned("burnt", (0, Y, 5.45), (0, Y, 7.1), [(0, 0.42), (0.15, 0.36), (0.35, 0.44), (0.7, 0.68), (1.1, 0.86), (1.6, 0.97), (1.63, 0.97), (1.63, 0.92), (1.1, 0.80), (0.7, 0.62), (0.4, 0.4), (0.38, 0.0)], 40)
s.cyl("plume", (0, Y, 5.86), (0, Y, 5.88), 0.38, n=28)
for z, r in ((5.95, 0.66), (6.35, 0.89), (6.8, 1.02)):      # magnetic nozzle coils on stand-offs
    s.ring("copper" if z != 6.35 else "teal", (0, Y, z), (0, 0, 1), r + 0.06, 0.06, 40, 8)
for k in range(6):
    a = k * math.tau / 6 + 0.26
    p = lambda r, z: (r * math.cos(a), Y + r * math.sin(a), z)
    s.tube("umber", [p(0.9, 5.4), p(0.98, 5.9), p(1.17, 6.8)], 0.032, 0.1)
s.tube("copper", [(-0.85, 0.9, 3.7), (-1.05, 0.95, 4.2), (-1.0, 0.8, 5.2), (-0.62, 0.6, 5.65)], 0.05, 0.15, 10)
s.tube("foil", [(-0.6, 1.3, 3.7), (-0.75, 1.3, 4.6), (-0.6, 1.0, 5.3)], 0.07, 0.2, 10)
s.hose("rubber", (0.9, 1.2, 3.7), (0.75, 1.0, 5.3), 0.12, 0.022)
s.hose("rubber", (1.0, 1.0, 3.7), (0.85, 0.75, 5.3), 0.16, 0.018)

# RCS quads on outriggers, and four legs with round pads
for x, y, z, base in ((-2.72, 0.95, -4.05, (-2.5, 1.52, -4.05)), (2.25, 1.28, -3.75, (1.9, 1.15, -3.7)), (-1.98, 1.2, 3.35, (-1.7, 1.4, 3.35)), (2.0, -0.95, 3.3, (1.6, -0.9, 3.3))):
    side = 1 if x > 0 else -1
    if (x, z) == (-2.72, -4.05):
        x, y, base = -2.66, 1.72, (-2.3, 1.68, -4.05)
    s.tube("umber", [base, (x, y, z)], 0.045)
    s.box("umber", (x - 0.1, y - 0.12, z - 0.14), (x + 0.1, y + 0.12, z + 0.14), 0.025)
    for d in ((side, 0, 0), (0, 1, 0), (0, 0, 1), (0, 0, -1)):
        p = add3((x, y, z), tuple(v * h for v, h in zip(d, (0.09, 0.11, 0.13))))
        s.cyl("burnt", p, add3(p, tuple(v * 0.1 for v in d)), 0.03, 0.055, 12)
for x, z, hx, hy in ((-1.2, -4.3, -1.2, -1.05), (1.4, -2.6, 1.25, -0.72), (-1.95, 2.95, -1.35, -0.95), (1.95, 2.6, 1.35, -0.95)):
    s.cyl("bare", (x, -1.45, z), (hx, hy, z), 0.05, n=12)
    s.cyl("umber", lerp((x, -1.45, z), (hx, hy, z), 0.45), (hx, hy + 0.05, z), 0.085, n=12)
    s.tube("umber", [(x, -1.42, z), (hx, hy - 0.02, z + 0.65)], 0.032)
    s.turned("umber", (x, -1.62, z), (x, -1.42, z), [(0, 0.24), (0.04, 0.27), (0.08, 0.24), (0.14, 0.1), (0.2, 0.07)], 20)
s.box("umber", (1.2, -0.98, 1.9), (1.75, -0.88, 3.2))
for x in (-0.6, 0.6):      # keel rails and belly pan
    s.box("umber", (x - 0.07, -1.24, -1.5), (x + 0.07, -1.12, 3.4), 0.02)
s.plate("primer", [(-0.45, -1.15, -0.4), (0.45, -1.15, -0.4), (0.45, -1.15, 1.5), (-0.45, -1.15, 1.5)], 0.03, "steel")
s.box("red_lamp", (-2.66, 0.3, -1.62), (-2.6, 0.36, -1.52), 0)
s.box("green_lamp", (2.86, 1.24, -0.82), (2.92, 1.36, -0.7), 0)
s.box("flood", (-0.05, 1.86, 3.42), (0.05, 1.92, 3.48), 0)

# --------------------------------------------------------------------------------------------- cockpit
SX, SZ = -1.2, -3.3      # the seat
with s.inside():
    s.loft("dark", [[(x, y, z) for x, y, z in pod(0.13)[3:7]] + [(0.1, 0.13, -4.3), (-2.5, 0.13, -4.3)], [(x, y, z) for x, y, z in pod(0.17)[3:7]] + [(0.1, 0.17, -4.32), (-2.5, 0.17, -4.32)]])      # glare shield
    s.tube("leather", [(-2.3, 0.16, -4.31), (-0.1, 0.16, -4.31)], 0.035)
    s.loft("sage", [[(x, 0.13, -4.42), (x, 0.13, -4.33), (x, -0.32, -4.12), (x, -0.4, -4.16), (x, -0.4, -4.5)] for x in (-2.29, -0.11)])      # instrument panel
    face = lambda x, t: (x, 0.13 - 0.45 * t, -4.33 + 0.21 * t)
    tilt = -0.437
    for k, x in enumerate((-2.17, -2.03, -0.37, -0.23)):      # steam gauges either side of the screens
        for t in (0.2,):
            with s.at(face(x, t), (tilt, 0, 0)):
                s.cyl("dark", (0, 0, 0), (0, 0, 0.02), 0.058, n=18, c=0.004)
                s.cyl("dial", (0, 0, 0.018), (0, 0, 0.022), 0.047, n=18)
                s.cbox("robin", (0.012, 0.012, 0.024), (0.045, 0.005, 0.003), 0, (0, 0, 0.6 + k + t * 4))
    for k in range(15):      # toggles under the screens
        if k % 5 != 4:
            with s.at(face(-1.83 + k * 0.09, 0.87), (tilt, 0, 0)):
                s.cyl("steel", (0, 0, 0), (0, 0, 0.012), 0.014, n=8)
                s.cyl("robin" if k in (3, 11) else "chalk", (0, 0, 0.01), (0, 0.012 * (-1) ** k, 0.04), 0.005, 0.007, 6)
    # overhead panel, the swing-arm screen's arm, grab rail
    s.box("sage", (-1.75, C - 0.1, -4.2), (-0.65, C, -3.5), 0.02)
    for i in range(9):
        for j in range(3):
            x, z = -1.62 + i * 0.105, -4.05 + j * 0.2
            s.box("dark", (x - 0.03, C - 0.108, z - 0.05), (x + 0.03, C - 0.099, z + 0.05), 0)
            s.box(("chalk", "chalk", "hazard", "robin")[(i * 5 + j * 3) % 4 if (i + j) % 3 == 0 else 0], (x - 0.012, C - 0.125, z - 0.02), (x + 0.012, C - 0.1, z + 0.015), 0.003)
    s.box("amber_lamp", (-0.72, C - 0.106, -4.1), (-0.68, C - 0.098, -4.05), 0)
    s.tube("umber", [(-2.28, 1.2, -4.1), (-2.12, 1.2, -4.18), (-2.12, 0.72, -4.3)], 0.018, 0.04)
    s.tube("hazard", [(-0.12, 1.0, -2.8), (-0.2, 1.0, -2.8), (-0.2, 1.0, -1.95), (-0.12, 1.0, -1.95)], 0.016, 0.04)
    # side consoles: throttle to port, stick to starboard (where the pilot's hands rest)
    for x0, x1 in ((-2.3, -1.86), (-0.54, -0.1)):
        s.loft("sage", [[(x, D, z0), (x, 0.0, z0), (x, 0.05, z0 + 0.08), (x, 0.05, -3.1), (x, -0.05, -2.95), (x, D, -2.95)] for x in (x0, x1) for z0 in (-4.2,)])
        s.box("leather", (x0 + 0.06, 0.05, -3.4), (x1 - 0.06, 0.09, -3.02), 0.018)
    s.box("dark", (-2.14, 0.05, -3.62), (-1.96, 0.075, -3.42))
    s.tube("steel", [(-2.05, 0.07, -3.5), (-2.05, 0.2, -3.36)], 0.012)
    s.cyl("robin", (-2.12, 0.22, -3.345), (-1.98, 0.22, -3.345), 0.026, n=12, c=0.008)
    s.turned("rubber", (-0.35, 0.05, -3.32), (-0.35, 0.13, -3.32), [(0, 0.06), (0.02, 0.05), (0.04, 0.055), (0.06, 0.035), (0.08, 0.03)], 14)
    s.tube("dark", [(-0.35, 0.12, -3.32), (-0.35, 0.2, -3.31), (-0.35, 0.33, -3.34)], 0.021, 0.03, 10)
    for k in range(6):
        s.box("dark", (-2.24, 0.048, -4.05 + k * 0.07), (-1.92, 0.056, -4.0 + k * 0.07), 0)
        s.cyl("chalk", (-0.45 + (k % 3) * 0.12, 0.05, -4.0 + (k // 3) * 0.14), (-0.45 + (k % 3) * 0.12, 0.075, -4.0 + (k // 3) * 0.14), 0.022, 0.018, 12)
    # mug in a pipe-clamp holder, checklist on a clip, a tin robin on the glare shield
    s.ring("steel", (-0.2, 0.12, -3.62), (0, 1, 0), 0.045, 0.006, 16, 6)
    s.turned("enamel", (-0.2, 0.055, -3.62), (-0.2, 0.15, -3.62), [(0, 0.036), (0.095, 0.04), (0.095, 0.036), (0.02, 0.033), (0.02, 0)], 18)
    s.cbox("paper", (-2.27, 0.42, -2.6), (0.01, 0.3, 0.21), 0, (0, 0, 0.0))
    s.box("steel", (-2.28, 0.55, -2.66), (-2.25, 0.58, -2.54))
    with s.at((-0.62, 0.175, -4.45), (0, 0.5, 0)):
        s.tank("ply", (0, 0.035, 0.05), (0, 0.06, -0.055), 0.032, 12, 0.9)
        s.ball("robin", (0, 0.052, -0.035), 0.027, 10)
        s.ball("ply", (0, 0.092, -0.035), 0.021, 10)
        s.cyl("dark", (0, 0.092, -0.055), (0, 0.09, -0.072), 0.005, 0.001, 6)
        s.bars("steel", [((x, 0, -0.005), (x, 0.03, -0.005)) for x in (-0.012, 0.012)], 0.002, 5)
    # pilot's seat: sprung pedestal, patched leather
    s.turned("umber", (SX, D, -3.12), (SX, -0.2, -3.12), [(0, 0.2), (0.03, 0.2), (0.05, 0.09), (0.45, 0.075)], 20)
    s.box("umber", (SX - 0.24, -0.23, -3.38), (SX + 0.24, -0.17, -2.86), 0.015)
    cushion = lambda y, i: [(SX + x * (1 - i), y, -3.12 + z * (1 - i)) for x, z in ((0.26, -0.26), (0.28, 0.1), (0.24, 0.27), (-0.24, 0.27), (-0.28, 0.1), (-0.26, -0.26), (-0.18, -0.31), (0.18, -0.31))]
    s.loft("leather", [cushion(-0.17, 0.06), cushion(-0.13, 0), cushion(-0.08, 0.01), cushion(-0.045, 0.14)], smooth=60)
    with s.at((SX, -0.06, -2.87), (0.14, 0, 0)):
        back = lambda z, i: [(x * (1 - i), 0.42 + (y - 0.42) * (1 - i), z) for x, y in ((0.25, 0.02), (0.27, 0.4), (0.2, 0.74), (0.12, 0.8), (-0.12, 0.8), (-0.2, 0.74), (-0.27, 0.4), (-0.25, 0.02))]
        s.loft("leather", [back(0.02, 0.0), back(-0.05, 0.02), back(-0.09, 0.14)], smooth=60)
        s.loft("umber", [back(0.02, 0.02), back(0.05, 0.05)])
        s.tank("leather", (-0.13, 0.92, -0.02), (0.13, 0.92, -0.02), 0.075, 14)
        s.bars("steel", [((x, 0.72, 0.0), (x, 0.92, 0.0)) for x in (-0.07, 0.07)], 0.01)
        s.cbox("robin", (0.1, 0.3, -0.093), (0.14, 0.12, 0.006), 0.002, (0.0, 0, 0.2))      # patch
        for x in (-0.13, 0.13):      # harness
            s.tube("canvas", [(x, 0.78, -0.02), (x, 0.6, -0.1), (x * 0.6, 0.1, -0.13)], 0.016, 0.05, 6)
    s.box("canvas", (SX - 0.17, 0.02, -2.83), (SX + 0.17, 0.27, -2.79), 0.015)      # pocket with a rolled chart
    s.cyl("paper", (SX - 0.08, 0.1, -2.795), (SX - 0.05, 0.42, -2.79), 0.02, n=10)
    # aft of the seat: chart locker, a net with charts, conduit
    s.tube("copper", [(-2.27, C - 0.12, -4.2), (-2.27, C - 0.12, -1.65)], 0.022)
    s.tube("rubber", [(-2.27, C - 0.2, -4.0), (-2.27, C - 0.2, -1.65)], 0.018)
    s.box("strip", (-2.0, C - 0.03, -3.2), (-1.95, C, -1.9), 0)
    s.box("strip", (-0.45, C - 0.03, -3.2), (-0.4, C, -1.9), 0)
    for z in (-3.38, -2.55, -1.85):
        s.box("umber", (-2.3, C - 0.06, z - 0.035), (-0.1, C, z + 0.035), 0.01)
W("ChartLocker", (-2.3, D, -2.5), (-1.85, -0.05, -1.82), "ply")
W("PilotSeatBody", (SX - 0.26, D, -3.35), (SX + 0.26, 0.6, -2.8), "dark", hidden=True)
W("ConsolePort", (-2.3, D, -4.2), (-1.86, 0.05, -2.95), "dark", hidden=True)
W("ConsoleStarboard", (-0.54, D, -4.2), (-0.1, 0.05, -2.95), "dark", hidden=True)
W("InstrumentPanel", (-2.3, -0.4, -4.55), (-0.1, 0.15, -4.12), "dark", hidden=True)

# --------------------------------------------------------------------------------------------- cabin
W("SuitLockerBox", (0.8, D, -1.58), (1.5, 1.3, -0.85), "sage")
W("Workbench", (-1.5, -0.02, -0.45), (-1.02, 0.03, 0.62), "ply")
W("WorkbenchDrawers", (-1.5, D, 0.12), (-1.06, -0.02, 0.6), "robin")
W("GalleyCounter", (0.95, D, -0.6), (1.5, 0.2, 0.95), "sage")
W("GalleyTop", (0.91, 0.2, -0.64), (1.5, 0.24, 0.99), "ply")
W("GalleyCabinet", (1.16, 0.82, -0.6), (1.5, 1.32, 0.95), "sage")
W("BunkBase", (0.72, D, 1.15), (1.5, -0.12, 3.38), "ply")
W("BunkEnd", (0.72, D, 1.1), (1.5, 0.95, 1.15), "ply")
W("LifeSupportCase", (-1.5, D, 2.45), (-0.95, 0.45, 3.38), "primer")
with s.inside():
    # coves with the light strips, ribs, exposed quilted insulation between them
    for sx in (-1, 1):
        s.loft("cream", [[(sx * 1.5, 1.18, z), (sx * 1.23, C, z), (sx * 1.5, C, z)] for z in (-1.6, 3.4)])
        s.cbox("strip", (sx * 1.35, 1.3, -0.35), (0.05, 0.012, 1.7), 0, (0, 0, sx * -0.785))
        s.cbox("strip", (sx * 1.35, 1.3, 2.2), (0.05, 0.012, 1.7), 0, (0, 0, sx * -0.785))
    for z in (-1.5, 0.78, 2.32, 3.3):
        s.box("umber", (-1.24, C - 0.07, z - 0.04), (1.24, C, z + 0.04), 0.012)
    s.box("foil", (-0.35, C - 0.02, 0.86), (0.9, C, 2.24), 0.01)      # a missing ceiling panel nobody put back
    s.tube("copper", [(-0.9, C - 0.05, -1.6), (-0.9, C - 0.05, 3.4)], 0.025)
    s.tube("rubber", [(-0.98, C - 0.045, -1.6), (-0.98, C - 0.045, 3.4)], 0.018)
    s.cyl("bare", (-0.62, C - 0.12, -1.6), (-0.62, C - 0.12, 3.4), 0.1, n=18)      # air duct
    for z in (-1.0, 0.2, 1.4, 2.6):
        s.ring("umber", (-0.62, C - 0.12, z), (0, 0, 1), 0.103, 0.01, 18, 6)
    s.cyl("dark", (-0.62, C - 0.24, 0.9), (-0.62, C - 0.18, 0.9), 0.08, 0.06, 16)
    # workbench: vice, pegboard with tools, a stripped pump, lamp, stool
    s.box("ply", (-1.5, 0.25, -0.45), (-1.485, 0.98, 0.62), 0.003)
    for k, (kind, y, z) in enumerate((("spanner", 0.75, -0.35), ("spanner", 0.73, -0.24), ("spanner", 0.71, -0.14), ("hammer", 0.8, 0.0), ("driver", 0.72, 0.12), ("driver", 0.72, 0.19), ("driver", 0.7, 0.26), ("saw", 0.78, 0.44))):
        x = -1.472
        if kind == "spanner":
            s.box("steel", (x - 0.006, y - 0.24 + k * 0.03, z - 0.012), (x + 0.004, y, z + 0.012), 0.002)
            s.ring("steel", (x, y + 0.02, z), (1, 0, 0), 0.02, 0.008, 12, 6)
        elif kind == "hammer":
            s.cyl("ply", (x, y - 0.3, z), (x, y, z), 0.013, n=8)
            s.box("steel", (x - 0.018, y, z - 0.06), (x + 0.018, y + 0.035, z + 0.06), 0.006)
        elif kind == "driver":
            s.cyl("robin", (x, y, z), (x, y - 0.1, z), 0.014, n=8, c=0.004)
            s.cyl("steel", (x, y - 0.1, z), (x, y - 0.22, z), 0.004, n=6)
        else:
            s.box("steel", (x - 0.002, y - 0.3, z - 0.05), (x + 0.001, y - 0.05, z + 0.05), 0)
            s.box("ply", (x - 0.01, y - 0.06, z - 0.055), (x + 0.012, y + 0.05, z + 0.055), 0.008)
    s.box("umber", (-1.16, 0.03, -0.38), (-1.0, 0.08, -0.2))      # vice
    s.box("umber", (-1.15, 0.08, -0.38), (-1.01, 0.17, -0.32)); s.box("umber", (-1.15, 0.08, -0.27), (-1.01, 0.17, -0.21))
    s.cyl("steel", (-1.08, 0.11, -0.4), (-1.08, 0.11, -0.52), 0.012, n=8)
    s.cyl("steel", (-1.16, 0.11, -0.5), (-1.0, 0.11, -0.5), 0.006, n=6)
    s.cyl("bare", (-1.32, 0.03, 0.12), (-1.32, 0.14, 0.12), 0.08, n=18, c=0.01)      # pump, in pieces
    s.ring("copper", (-1.14, 0.045, 0.1), (0, 1, 0), 0.05, 0.01, 18, 6)
    for k in range(5):
        s.cyl("steel", (-1.2 + 0.03 * k, 0.03, 0.26 + 0.02 * (k % 2)), (-1.2 + 0.03 * k, 0.045, 0.26 + 0.02 * (k % 2)), 0.01, n=6)
    s.tube("umber", [(-1.46, 0.03, 0.5), (-1.46, 0.4, 0.5), (-1.25, 0.55, 0.42)], 0.01, 0.03)      # lamp
    s.turned("robin", (-1.25, 0.56, 0.42), (-1.21, 0.46, 0.41), [(0, 0.025), (0.03, 0.03), (0.1, 0.075), (0.1, 0.07), (0.05, 0.03), (0.05, 0)], 18)
    s.ball("lamp", (-1.222, 0.485, 0.413), 0.022, 10)
    for k in range(3):
        s.box("umber", (-1.05, D + 0.05 + k * 0.19, 0.16), (-1.045, D + 0.055 + k * 0.19, 0.56), 0)
        s.box("steel", (-1.055, D + 0.14 + k * 0.19, 0.3), (-1.03, D + 0.16 + k * 0.19, 0.42), 0.004)
    s.bars("umber", [((-1.07, D, -0.4), (-1.07, -0.02, -0.4)), ((-1.45, D, -0.4), (-1.45, -0.02, -0.4))], 0.02)
    s.turned("umber", (-1.2, D, -0.12), (-1.2, D + 0.44, -0.12), [(0, 0.15), (0.02, 0.15), (0.03, 0.03), (0.38, 0.03), (0.39, 0.14), (0.44, 0.14)], 18)      # stool, pushed under
    # galley: hob, kettle, sink, mugs, jars, a strung lamp line
    s.box("dark", (1.02, 0.235, -0.5), (1.42, 0.255, -0.05), 0.006)
    for z in (-0.39, -0.16):
        s.ring("burnt", (1.24, 0.258, z), (0, 1, 0), 0.07, 0.008, 20, 6)
        s.ring("burnt", (1.24, 0.258, z), (0, 1, 0), 0.035, 0.008, 16, 6)
        s.cyl("chalk", (0.945, 0.14, z), (0.93, 0.14, z), 0.02, n=12)
    s.turned("enamel", (1.24, 0.265, -0.39), (1.24, 0.43, -0.39), [(0, 0.085), (0.02, 0.095), (0.09, 0.085), (0.13, 0.05), (0.14, 0.012), (0.165, 0.014), (0.165, 0)], 24)      # kettle
    s.tube("enamel", [(1.17, 0.32, -0.39), (1.11, 0.35, -0.39), (1.09, 0.4, -0.39)], 0.013, 0.02, 8)
    s.tube("ply", [(1.17, 0.38, -0.39), (1.17, 0.47, -0.39), (1.31, 0.47, -0.39), (1.31, 0.38, -0.39)], 0.008, 0.04, 6)
    s.turned("burnt", (1.24, 0.265, -0.16), (1.24, 0.3, -0.16), [(0, 0.09), (0.035, 0.105), (0.035, 0.1), (0.008, 0.085), (0.008, 0)], 22)      # pan
    s.box("umber", (1.05, 0.285, -0.175), (1.15, 0.297, -0.145), 0.004)
    s.box("bare", (1.05, 0.236, 0.35), (1.42, 0.246, 0.8), 0.004)      # sink with its tap
    s.box("dark", (1.09, 0.24, 0.39), (1.38, 0.249, 0.76), 0)
    s.tube("bare", [(1.43, 0.24, 0.57), (1.43, 0.48, 0.57), (1.28, 0.48, 0.57), (1.28, 0.42, 0.57)], 0.012, 0.05)
    for k, m in enumerate(("enamel", "chalk", "robin")):      # mugs on hooks
        s.turned(m, (1.24, 0.7, 0.1 + k * 0.13), (1.24, 0.79, 0.1 + k * 0.13), [(0, 0.034), (0.085, 0.037), (0.085, 0.033), (0.01, 0.03), (0.01, 0)], 16)
        s.ring(m, (1.24, 0.745, 0.055 + k * 0.13), (1, 0, 0), 0.022, 0.005, 12, 6)
    s.box("ply", (1.16, 0.79, -0.6), (1.5, 0.82, 0.95), 0.004)
    for z in (-0.08, 0.44):
        s.box("umber", (1.153, 0.84, z - 0.003), (1.16, 1.3, z + 0.003), 0)
        s.box("steel", (1.14, 1.0, z - 0.06), (1.16, 1.1, z - 0.045), 0.003)
    for z in (-0.08, 0.44):
        s.box("umber", (0.943, D + 0.05, z - 0.003), (0.95, 0.1, z + 0.003), 0)
        s.box("steel", (0.93, -0.05, z + 0.03), (0.95, 0.05, z + 0.045), 0.003)
    for k in range(4):      # jars
        s.cyl("glass", (1.42, 0.24, 0.02 + k * 0.08), (1.42, 0.35, 0.02 + k * 0.08), 0.033, n=14)
        s.cyl(("ply", "leaf", "robin", "chalk")[k], (1.42, 0.243, 0.02 + k * 0.08), (1.42, 0.29 + 0.012 * k, 0.02 + k * 0.08), 0.029, n=12)
        s.cyl("bare", (1.42, 0.35, 0.02 + k * 0.08), (1.42, 0.37, 0.02 + k * 0.08), 0.034, n=14)
    # bunk: mattress, quilt with a turned-down edge, pillow, shelf of books, reading lamp, drawers
    s.box("wool", (0.74, -0.12, 1.17), (1.49, 0.03, 3.36), 0.05)
    s.loft("quilt", [[(0.70 + i, 0.0 + y, 1.75), (0.70 + i, 0.03 + y, 1.75), (0.8, 0.075 + y, 1.75), (1.1, 0.09 + y, 1.75), (1.46, 0.06 + y, 1.75), (1.46, 0.0, 1.75)] if k == 0 else
                     [(0.70 + i, -0.14, z), (0.70 + i, 0.03 + y, z), (0.8, 0.075 + y, z), (1.1, 0.09 + y, z), (1.46, 0.06 + y, z), (1.46, 0.0, z)]
                     for k, (z, y, i) in enumerate(((1.75, 0.02, 0), (1.9, 0.0, -0.01), (2.2, 0.022, 0.0), (2.5, 0.004, -0.012), (2.8, 0.02, 0.0), (3.1, 0.0, -0.01), (3.37, 0.0, 0.0)))], smooth=60)
    s.box("wool", (0.71, 0.085, 1.68), (1.47, 0.12, 1.86), 0.02)
    s.loft("wool", [[(1.12 + x * f, y, 1.42 + z * f) for x, z in ((0.28, -0.12), (0.3, 0), (0.28, 0.13), (0, 0.15), (-0.28, 0.13), (-0.3, 0), (-0.28, -0.12), (0, -0.14))] for y, f in ((0.03, 0.8), (0.08, 1.0), (0.13, 0.96), (0.17, 0.6))], smooth=80)
    s.box("ply", (1.28, 0.72, 1.2), (1.5, 0.74, 2.9), 0.004)
    s.box("ply", (1.28, 0.74, 2.86), (1.5, 0.9, 2.9), 0.004)
    z = 1.62
    for k in range(17):
        w, h = 0.022 + 0.011 * (k * 7 % 4), 0.15 + 0.012 * (k * 5 % 6)
        s.box(("teal", "robin", "paper", "canvas", "enamel", "leather")[k * 5 % 6], (1.34, 0.741, z), (1.47, 0.741 + h, z + w), 0.003)
        z += w + 0.002
    s.tube("steel", [(1.27, 0.79, 1.2), (1.27, 0.79, 2.88)], 0.006, n=6)      # so the books stay put
    s.turned("teal", (1.42, 0.92, 2.7), (1.4, 0.83, 2.7), [(0, 0.02), (0.03, 0.03), (0.09, 0.07), (0.09, 0.065), (0.04, 0.02), (0.04, 0)], 16)
    s.ball("lamp", (1.405, 0.855, 2.7), 0.02, 10)
    for z in (1.5, 2.26, 3.02):
        s.box("umber", (0.713, D + 0.06, z + 0.36), (0.72, -0.16, z + 0.366), 0)
        s.tube("steel", [(0.72, -0.35, z - 0.06), (0.695, -0.35, z - 0.06), (0.695, -0.35, z + 0.06), (0.72, -0.35, z + 0.06)], 0.006, 0.01, 6)
    s.cbox("paper", (1.494, 0.42, 1.75), (0.004, 0.3, 0.42), 0)      # pinned prints
    s.cbox("robin", (1.491, 0.42, 1.75), (0.003, 0.16, 0.16), 0, (0.785, 0, 0))
    s.cbox("paper", (1.494, 0.38, 2.3), (0.004, 0.2, 0.15), 0, (0.06, 0, 0))
    # plant in a tin, rug, boots
    s.cyl("bare", (1.4, 0.741, 1.32), (1.4, 0.85, 1.32), 0.05, 0.055, 16)
    for k in range(14):
        a, l = k * 2.4, 0.1 + 0.05 * (k % 3)
        tip = (1.4 + math.cos(a) * l * 0.9, 0.86 + l * 0.9 - 0.04 * (k % 2), 1.32 + math.sin(a) * l)
        tip = (min(tip[0], 1.48), tip[1], max(tip[2], 1.2))
        s.add("leaf", [((1.4, 0.85, 1.32), add3(lerp((1.4, 0.85, 1.32), tip, 0.6), (0, 0.02, 0.022)), tip, add3(lerp((1.4, 0.85, 1.32), tip, 0.6), (0, 0.02, -0.022)))], outward=False)
        s.add("leaf", [(tip, add3(lerp((1.4, 0.85, 1.32), tip, 0.6), (0, 0.02, 0.022)), (1.4, 0.85, 1.32))], outward=False)
    s.box("quilt", (-0.45, D, 1.9), (0.5, D + 0.012, 3.1), 0.004)
    for z in (2.05, 2.2, 2.8, 2.95):
        s.box("wool", (-0.452, D + 0.001, z - 0.03), (0.502, D + 0.0135, z + 0.03), 0.002)
    for x in (0.42, 0.56):
        s.box("dark", (x - 0.05, D, 1.0), (x + 0.05, D + 0.09, 1.26), 0.03)
        s.cyl("leather", (x, D + 0.07, 1.2), (x, D + 0.3, 1.21), 0.058, 0.066, 14)
    # life support: canister, filters, gauge; cargo-deck hatch frame; aft wall pipework
    s.tank("tank", (-1.4, 0.62, 2.92), (-1.05, 0.62, 2.92), 0.16, 18)
    s.tube("copper", [(-1.22, 0.76, 2.92), (-1.22, 0.98, 2.92), (-1.22, 0.98, 3.35)], 0.018, 0.05)
    for k in range(7):
        s.box("dark", (-0.952, -0.4 + k * 0.05, 2.6), (-0.945, -0.375 + k * 0.05, 3.0), 0)
    s.cyl("dial", (-0.95, 0.25, 3.15), (-0.94, 0.25, 3.15), 0.05, n=18); s.ring("steel", (-0.945, 0.25, 3.15), (1, 0, 0), 0.052, 0.008, 18, 6)
    for x, m, r in ((-0.72, "copper", 0.025), (-0.62, "copper", 0.025), (0.5, "steel", 0.035), (0.62, "robin", 0.02)):
        s.tube(m, [(x, D, 3.34), (x, 0.9, 3.34), (x + 0.08, 1.1, 3.34), (x + 0.08, C, 3.34)], r, 0.06)
        for y in (-0.3, 0.4):
            s.box("umber", (x - 0.05, y - 0.015, 3.33), (x + 0.05, y + 0.015, 3.4), 0.004)
    for y in (0.1,):
        s.cyl("steel", (0.5, y, 3.34), (0.5, y, 3.24), 0.02, n=8)
        s.ring("robin", (0.5, y, 3.24), (0, 0, 1), 0.07, 0.01, 18, 6)
        s.bars("robin", [((0.43, y, 3.24), (0.57, y, 3.24)), ((0.5, y - 0.07, 3.24), (0.5, y + 0.07, 3.24))], 0.006)
    # suit locker front, coat hooks by the door
    s.box("umber", (0.79, D + 0.05, -1.22), (0.8, 1.25, -1.21), 0)
    for k in range(5):
        for z in (-1.4, -1.03):
            s.box("dark", (0.792, 0.95 + k * 0.04, z - 0.1), (0.8, 0.965 + k * 0.04, z + 0.1), 0)
    s.box("steel", (0.77, 0.25, -1.27), (0.8, 0.4, -1.25), 0.004)
    # strung warm bulbs
    s.tube("dark", [(-1.2 + 2.4 * k / 12, C - 0.1 - 0.07 * math.sin(PI * (k % 4) / 4), -0.9 + 0.16 * k) for k in range(13)], 0.004, 0.02, 5)
    for k in range(1, 12):
        s.ball("lamp", (-1.2 + 2.4 * k / 12, C - 0.125 - 0.07 * math.sin(PI * (k % 4) / 4), -0.9 + 0.16 * k), 0.016, 8)
    # airlock: bench, helmet hook, pressure bottles, lamp, floor lip
    s.box("umber", (-2.85, -0.22, 0.61), (-1.75, -0.18, 0.85), 0.01)
    s.box("strip", (-2.6, C - 0.03, 1.32), (-2.0, C, 1.48), 0)
    for x in (-2.68, -2.5):
        s.tank("teal" if x < -2.6 else "tank", (x, D + 0.02, 2.1), (x, 0.15, 2.1), 0.08, 14)
        s.cyl("steel", (x, 0.14, 2.1), (x, 0.2, 2.1), 0.02, n=8)
    s.box("umber", (-2.78, -0.1, 2.0), (-2.4, -0.06, 2.2), 0.004)
    s.tube("hazard", [(-2.05, 0.1, 2.2), (-2.05, 0.1, 2.12), (-2.05, 0.9, 2.12), (-2.05, 0.9, 2.2)], 0.016, 0.04)
    # door surrounds
    for z in (-1.59, -1.81):
        s.box("robin", (-1.33, D, z - 0.015), (-1.25, 1.43, z + 0.015), 0.006); s.box("robin", (-0.35, D, z - 0.015), (-0.27, 1.43, z + 0.015), 0.006); s.box("robin", (-1.33, 1.35, z - 0.015), (-0.27, 1.43, z + 0.015), 0.006)
    for x in (-1.49, -1.71):
        s.box("robin", (x - 0.015, D, 0.87), (x + 0.015, 1.43, 0.95), 0.006); s.box("robin", (x - 0.015, D, 1.85), (x + 0.015, 1.43, 1.93), 0.006); s.box("robin", (x - 0.015, 1.35, 0.87), (x + 0.015, 1.43, 1.93), 0.006)
    for y in (0.17, 0.42):      # the extinguisher's wall bracket
        s.box("umber", (-0.33, y - 0.015, -1.6), (-0.15, y + 0.015, -1.575), 0.004)
        s.ring("umber", (-0.24, y, -1.52), (0, 1, 0), 0.075, 0.007, 18, 6)

# --------------------------------------------------------------------------------------------- lettering
s.text("RUDDOCK YARD", (-1.2, -0.375, -5.825), 0.1, (0, PI, 0), "chalk")
s.text("TINKER", (-2.603, 0.0, -3.75), 0.2, (0, -PI / 2, 0))
s.text("RUDDOCK YARD", (2.908, 0.25, 1.48), 0.115, (0, PI / 2, 0))
s.text("He-3 / D", (2.818, 0.78, 0.2), 0.09, (0, PI / 2, 0), "chalk")
s.text("NOT YOURS", (2.818, -0.22, 0.2), 0.07, (0, PI / 2, 0), "print")
s.text("NO STEP", (-0.75, 1.875, 2.95), 0.12, (-PI / 2, 0, 0), "chalk")
s.text("MIND YOUR HEAD", (-0.8, 1.40, -1.572), 0.045, m="chalk")
s.text("OUTSIDE", (-1.472, 1.39, 1.4), 0.045, (0, PI / 2, 0), "chalk")

# --------------------------------------------------------------------------------------------- scripts
N = s.node
N("PilotSeat", "seat", (SX, -0.23, SZ), EyeOffset="Vector3(0, 0.85, 0.1)", ExitOffset="Vector3(0.4, -0.42, 1.05)", Role=0)
for name, pos, rot, page, size in (("MfdRadar", (-1.71, -0.02, -4.235), (tilt, 0.0, 0), 1, (0.38, 0.3)), ("MfdSystems", (-1.2, -0.02, -4.235), (tilt, 0, 0), 0, (0.42, 0.32)),
                                   ("MfdPower", (-0.69, -0.02, -4.235), (tilt, 0, 0), 4, (0.38, 0.3)), ("MfdNav", (-2.02, 0.5, -4.18), (-0.1, 0.75, 0), 3, (0.36, 0.28)),
                                   ("MfdDamage", (-0.17, 0.42, -3.85), (-0.1, -1.1, 0), 2, (0.32, 0.26))):
    N(name, "mfd", pos, rot, Page=page, SizeM=f"Vector2{size}")
N("MfdCaution", "mfd", (-1.2, C - 0.19, -4.27), (0.25, 0, 0), Page=5, SizeM="Vector2(0.3, 0.12)", Resolution="Vector2i(640, 256)")
N("MasterCaution", "caution", (-1.0, 0.2, -4.33), (-0.2, 0, 0))
N("FleetConsole", "fleet", (-1.44, 0.72, -1.0), (0, PI / 2, 0), {}, SizeM="Vector2(0.5, 0.34)")
arr = lambda *v: "PackedStringArray(" + ", ".join(f'"{x}"' for x in v) + ")"
N("EngineeringPanel", "repair", (-0.1, 0.35, 3.36), (0, PI, 0), Title='"Engine access"', Slots=arr("reactor", "main_engine", "rcs", "radiator", "decoy_dispenser", "long_range_drive", "life_support"))
N("AvionicsPanel", "repair", (0.3, 0.3, -1.56), None, Title='"Avionics access"', Slots=arr("sensors", "shield", "capacitor", "hardpoint_nose", "weapon_nose", "cargo"))
N("CabinBreaches", "breaches")
N("ExtinguisherStation", "extinguisher", (-0.05, 0.3, -1.5), None, {"Ship": "..", "Mesh": "../ExtinguisherStation/Bottle"})
s.tail.append(f'[node name="Bottle" type="MeshInstance3D" parent="ExtinguisherStation"]\nposition = Vector3(-0.19, 0.02, -0.02)\nmesh = {s.sub("CylinderMesh", {"material": s.material("robin", "round_part"), "top_radius": 0.07, "bottom_radius": 0.07, "height": 0.44, "radial_segments": 16})}\n')
N("CabinFires", "fires", links={"Ship": "..", "Extinguisher": "../ExtinguisherStation"})
N("Airlock", "airlock", (-2.8, 0.55, 0.72), OuterOffset="Vector3(-4.3, 0.35, 1.4)", InnerStandPoint="Vector3(-2.3, -0.65, 1.4)", AirlockId='"port_airlock"',
  OpeningCenter="Vector3(-3.12, 0.33, 1.4)", OpeningNormal="Vector3(-1, 0, 0)", OpeningSize="Vector2(1, 1.95)")
N("AirlockPanel", "airlock_panel", (-2.2, 0.6, 0.63), AirlockId='"port_airlock"')
N("AirlockPanelCabin", "airlock_panel", (-1.47, 0.55, 2.15), (0, PI / 2, 0), AirlockId='"port_airlock"')
N("CockpitDoor", "door", (-0.8, 0.35, -1.7), None, {"Grid": "../Hull", "Ship": ".."}, Size="Vector3(0.9, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"cockpit_door"')
N("AirlockInnerDoor", "door", (-1.6, 0.35, 1.4), (0, PI / 2, 0), {"Grid": "../Hull", "Ship": ".."}, Size="Vector3(0.9, 1.98, 0.05)", SlideAxis="Vector3(1, 0, 0)", PressureDoorId='"airlock_inner"')
N("CargoAccess", "cargo", (0.0, D + 0.1, 0.55), Prompt='"Cargo bay"')
N("SuitLocker", "locker", (0.75, 0.35, -1.2), links={})
with s.inside():
    s.box("umber", (-0.42, D, 0.13), (0.42, D + 0.008, 0.97), 0.003)      # cargo hatch
    s.box("tread", (-0.38, D, 0.17), (0.38, D + 0.013, 0.93), 0.003)
    s.tube("hazard", [(-0.1, D, 0.84), (-0.1, D + 0.03, 0.84), (0.1, D + 0.03, 0.84), (0.1, D, 0.84)], 0.008, 0.02, 6)
s.lamp("CockpitLight", (SX, 1.2, -2.5), 4.0, 0.8)
s.lamp("CabinLightFwd", (0.1, 1.1, -0.3), 4.5, 0.9)
s.lamp("CabinLightAft", (0.0, 1.1, 2.2), 4.5, 0.9)
s.lamp("AirlockLight", (-2.3, 1.2, 1.4), 2.5, 0.8)
s.glow("BunkGlow", (1.25, 0.78, 2.7), 1.6, 0.5)
s.glow("BenchGlow", (-1.15, 0.42, 0.4), 1.4, 0.5)
s.work_light("HatchLight", (-3.2, 1.6, 1.4), (-1.2, PI / 2, 0), 6, 3, 60)
s.work_light("NoseLight", (-1.2, -0.3, -5.95), (-0.12, 0, 0), 40, 6, 32)
s.probe("CabinProbe", (-1.5, D, -1.6), (1.5, C, 3.4))

s.walkable((-0.2, D, 1.2), [(-0.8, -2.25), (-2.3, 1.4), (-3.3, 1.4), (0.45, 0.2), (0.4, -1.2), (0.3, 3.0), (-0.65, 0.0)], D)
s.write((-0.2, D, 1.2), [
    ("CabinHull", (-1.87, -1.24, -1.9), (1.87, 1.9, 3.75)), ("CockpitPod", (-2.65, -1.15, -5.6), (0.2, 1.8, -1.0)), ("Nose", (-2.0, -0.9, -6.15), (-0.4, 0.1, -5.6)),
    ("AirlockPod", (-3.1, -0.85, 0.33), (-1.85, 1.72, 2.47)), ("FlankTanks", (1.85, -0.8, -1.6), (2.88, 1.35, 3.0)), ("TankBay", (0.3, -1.1, -4.4), (2.0, 1.3, -1.9)),
    ("Engine", (-1.15, -0.8, 3.75), (1.15, 1.5, 7.1)), ("Fin", (1.6, 1.85, 0.5), (2.35, 4.1, 3.5))])
