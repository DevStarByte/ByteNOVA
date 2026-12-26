#!/usr/bin/env python3
"""Generates Scenes/Ships/Solenne.tscn and its meshes: Averline's personal tourer.

Run from the repo root: python3 Tools/averline_solenne.py ; then godot-mono --headless --path . --import
Ship frame: +X starboard, +Y up, -Z forward, floor top at y = -0.5; data in Data/Ships/averline_solenne.json.
"""
import json
import math

from averline_common import TAU, Body, Coach, Meshes, Scene, check_clear, curve, lerp, unit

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


C = Coach(M, S, HULL, LINER, SHEER, ARC, NOSE, TAIL, CANOPY, {1: [WINDOW[:2]], -1: [WINDOW[:2]]}, WINDOW[2:], DOOR, FLOOR)

# ------------------------------------------------------------------------------------------------------ the outside
C.shell([NOSE, -8.3, -7.0, -5.1, -3.2, -2.75, -0.55, 0.95, 2.05, 3.4, 5.0, 6.6, 8.0, TAIL], aft=5.0)
C.canopy(-5.6)
C.brightwork()
C.headlamps(-9.12, -8.15)
C.grille(3.55, 7, 1.12, 1.5)
C.service_hatches(((-4.5, -3.9, -0.35, 0.05), (-6.6, -6.1, -0.25, 0.05), (5.3, 6.1, 1.05, 1.35)))
C.nose_lens()
C.surrounds(door_x=-1.90)
C.nozzle((0, 0.42, 0), TAIL, HULL.half_w(TAIL))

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


C.paint_hoop(hoop)
blade = C.blade
FINS = [(blade((1.98, 0.10, 2.7, 6.9), (4.62, 0.98, 5.0, 7.2), 0.42, 0.20, (0, 1), 0.10), -1, "teal"),
        (blade((-1.98, 0.10, 2.7, 6.9), (-4.62, 0.98, 5.0, 7.2), 0.42, 0.20, (0, 1), 0.10), 1, "teal"),
        (blade((0, 1.35, 5.2, 8.4), (0, RC + RY - 0.03, 7.15, 8.55), 0.30, 0.13, (1, 0)), 1, "pearl"),
        (blade((0, -0.35, 5.4, 7.6), (0, RC - RY + 0.03, 6.2, 7.5), 0.26, 0.13, (1, 0)), -1, "pearl")]
for fin in FINS:
    C.paint_fin(*fin)

# lights, thrusters, gun, underside
for side, mat in ((-1, "red_light"), (1, "green_light")):
    M.pillow("gunmetal", (side * (RX + 0.13), RC, 5.35), (0.10, 0.12, 0.62), 2.4)
    M.pillow(mat, (side * (RX + 0.17), RC, 5.30), (0.07, 0.07, 0.34), 2.4)
M.pillow("white_light", (0, RC + RY + 0.05, 8.62), (0.34, 0.07, 0.10), 2.4)


for z in (-7.6, 7.35):
    for side in (-1, 1):
        for dz in ((0, 0.30, 0.60) if z < 0 else (0, 0.28)):
            y = HULL.waist(z) + 0.06
            C.thruster((side * (HULL.x_at(z + dz, y) + 0.004), y, z + dz), "x", side)
    for dz in (0, 0.30):
        C.thruster((0.0, HULL.bottom(z + dz) - 0.004, z + dz), "y", -1)
for dz in (0, 0.3):
    C.thruster((0.0, HULL.top(4.2 + dz) + 0.004, 4.2 + dz), "y", 1)
M.pillow("teal", (0, HULL.bottom(-6.6) - 0.04, -6.55), (0.62, 0.46, 2.3), 2.3, seg=(12, 28))
GUN = (0, -1.16)
M.tube("gunmetal", [(*GUN, -7.0), (*GUN, -7.95)], 0.085, 16)
M.tube("steel", [(*GUN, -7.9), (*GUN, -8.6)], 0.042, 14)
M.tube("gunmetal", [(*GUN, -8.44), (*GUN, -8.6)], 0.062, 14)
M.tube("void", [(*GUN, -8.58), (*GUN, -8.605)], 0.026, 10)
C.gear_doors(((0, -5.0, -3.6), (1.1, 1.0, 2.6), (-1.1, 1.0, 2.6)))
C.spine_grips((0.2, 1.2, 2.2, 3.2))
C.hatch_rails((0.75, 2.25))
M.tube("steel", [(0.25, HULL.top(3.9) - 0.05, 3.9), (0.25, HULL.top(3.9) + 0.35, 4.05)], [0.02, 0.006], 8)

# ============================================================================================== the interior
M.group = "interior"


# -- linings
lining, ceiling, floor, bulkhead, seat = C.lining, C.ceiling, C.floor, C.bulkhead, C.seat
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
# floors follow the lining
floor("carpet", BULK_FWD, 0.95, lambda z: -C.edge_x(z), C.edge_x)
floor("walnut", 0.95, BULK_AFT, -0.5, C.edge_x)
floor("rubber", BULK_AFT, STERN, lambda z: -C.edge_x(z), C.edge_x)
M.box("black", (-1.45, FLOOR - 0.02, -6.42), (1.45, 0.45, -6.38), 0.0)      # end of the footwell
floor("carpet", -6.42, BULK_FWD, lambda z: -HULL.x_at(z, FLOOR) + 0.08, lambda z: HULL.x_at(z, FLOOR) - 0.08)


# bulkheads fill the section from the hull's inside face to a rounded doorway
bulkhead(BULK_FWD - 0.06, BULK_FWD + 0.06, 0.55, FLOOR - 0.3, 1.5, "tan", "walnut")
bulkhead(BULK_AFT - 0.06, BULK_AFT + 0.06, 0.45, FLOOR - 0.3, 1.5, "walnut", "white")
bulkhead(0.92, 0.97, 0.46, FLOOR - 0.3, 1.68, "walnut", "white")
bulkhead(STERN, STERN + 0.05, 0, 0, 0, "white", "gunmetal")

C.cockpit_lining((-7.9, -6.6, -5.2, -3.26))
C.cockpit()

# -- saloon, port: a day berth under the window, and a lounge chair
M.box("walnut", (-1.80, FLOOR, -2.95), (-1.02, -0.13, -0.85), 0.012)
M.box("copper", (-1.80, -0.135, -2.955), (-1.012, -0.12, -0.845), 0.003)
for k in range(3):
    M.box("walnut", (-1.02, FLOOR + 0.06, -2.88 + 0.69 * k), (-1.005, -0.19, -2.25 + 0.69 * k), 0.006)
    M.tube("copper", [(-1.0, -0.23, -2.64 + 0.69 * k), (-1.0, -0.23, -2.49 + 0.69 * k)], 0.007, 8)
M.pillow("linen", (-1.40, -0.02, -1.90), (0.80, 0.24, 2.08), 7.0, seg=(12, 32))
for k in range(3):
    M.pillow("tan", (-1.74, 0.22, -2.55 + 0.65 * k), (0.17, 0.36, 0.64), 4.5)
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
solid("CanopyTop", (-1.35, 1.75, -5.0), (1.35, 1.85, -3.2))
solid("BulkFwdHead", (-0.55, 1.5, BULK_FWD - 0.06), (0.55, 1.85, BULK_FWD + 0.06))
solid("BulkAftHead", (-0.45, 1.5, BULK_AFT - 0.06), (0.45, 1.85, BULK_AFT + 0.06))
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
S.probe("SaloonProbe", (-1.9, -0.5, -3.14), (1.9, 1.9, 0.93))
S.probe("CockpitProbe", (-1.7, -0.5, -7.0), (1.7, 2.0, -3.26))


for side in (1, -1):
    n = "Starboard" if side > 0 else "Port"
    right = (0, 0, -side)
    C.decal(f"Logo{n}", "logo", (side * 2.02, 0.32, -4.55), (side, 0, 0), right, (0.62, 0.62), 0.5)
    C.decal(f"Wordmark{n}", "wordmark", (side * 2.42, -0.10, -1.55), (side, 0, 0), right, (2.0, 2.0 * 280 / 1012), 0.5)
C.decal("LogoSaloon", "logo", (0, 1.67, BULK_AFT - 0.06), (0, 0, -1), (-1, 0, 0), (0.24, 0.24), 0.1)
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
