#!/usr/bin/env python3
"""Generates Scenes/Ships/Courant.tscn: Skerrow's Courant SC-2, a fast one- or two-seat courier (data: Data/Ships/courant_sc2.json).

It carries the Squall's nose, cockpit and tail (skerrow_squall.mount) on a longer, wider pressure hull. From the nose: cockpit,
cabin (navigator's station, bunk, galley), a passage beside the port airlock, secure hold, machinery.
Run from the repo root: python3 Tools/skerrow_courant.py, then import (godot-mono --headless --path . --import).
"""
import json
import math

import skerrow_squall as squall
from skerrow import (Hull, I, S, Ship, both_sides, box, cyl, flipped, grown, mirrored, nacelle, outlined, pads, quad_rcs, region, ring, seat, side,
                     smooth, solid, split, switches, tube)

DATA = "Data/Ships/courant_sc2.json"
DECK, CEIL, WALL = squall.DECK, squall.CEIL, 1.2
COCKPIT, TAIL = -3.4, 2.5           # how far the Squall's front and tail sit from where they are on the Squall
HATCH = -0.75                       # the port hatch's middle, along the ship
WINDOW = (-4.75, -3.90, 0.22, 0.66)  # starboard, across from the navigator: z and y edges
ENGINE, K = (4.2, 0.0, 2.2), 1.2
ship = Ship("Courant", "courant")
hull = Hull([(z + TAIL, *r) for z, *r in squall.hull.stations if z > 3.0] +
            [(4.8, 0.03, 1.45, 1.38, -1.30, 3.4), (3.0, 0.0, 1.72, 1.52, -1.46, 4.1), (-1.5, 0.0, 1.74, 1.54, -1.48, 4.2), (-4.6, 0.0, 1.70, 1.52, -1.46, 4.0)] +
            [(z + COCKPIT, *r) for z, *r in squall.hull.stations if z < -2.0], rings=100, segments=64)


def ext(material, faces, both=False):
    ship.add("ext", material, faces, both)


def inn(material, faces, both=False):
    ship.add("int", material, faces, both)


def shifted(faces, dz):
    return [[((p[0], p[1], p[2] + dz), n) for p, n in f] for f in smooth(faces)]


# --- exterior -------------------------------------------------------------------------------------------------------

def fuselage():
    z0, z1, y1 = HATCH - 0.45, HATCH + 0.45, DECK + 1.9
    frame, skin = split(hull.faces, region(-9, 0, DECK - 0.09, y1 + 0.09, z0 - 0.09, z1 + 0.09))
    ext("citron", split(frame, region(-9, 0, DECK, y1, z0, z1))[1])
    squall.mount(ship, hull, COCKPIT)
    skin = shifted(squall.canopy_cut(shifted(skin, -COCKPIT)), COCKPIT)

    # The cabin window, its frame proud of the skin
    a, b, c, d = WINDOW
    frame, skin = split(skin, region(0, 9, c - 0.045, d + 0.045, a - 0.045, b + 0.045))
    pane, frame = split(frame, region(0, 9, c, d, a, b))
    ext("graphite", grown(frame, 0.012)), ext("glass", pane), ext("glass_in", flipped(grown(pane, -0.02)))

    for z in (-8.55, -5.30, 0.20, 3.40, 6.30):
        gap, skin = split(skin, region(z0=z, z1=z + 0.014))
        ext("dark", gap)
    tub, skin = split(skin, region(y1=-0.86, z0=-9.0, z1=7.7))
    gap, tub = split(tub, region(y0=-0.875))
    ext("dark", gap), ext("graphite", tub)
    nose, skin = split(skin, [(0, 0.55, 1, -8.82)])
    line, skin = split(skin, [(0, 0.55, 1, -8.70)])
    ext("white", nose), ext("citron", line)
    tail, skin = split(skin, region(z0=8.05))
    line, skin = split(skin, region(z0=7.97))
    ext("graphite", tail), ext("citron", line)
    # The secure hold's loading door, starboard: armoured, edged in citron
    line, skin = split(skin, region(0, 9, -0.80, 0.98, 0.55, 2.95))
    door, line = split(line, region(0, 9, -0.76, 0.94, 0.59, 2.91))
    ext("citron", line)
    for i in range(3):
        z = 0.59 + i * 2.32 / 3
        gap, plate, door = outlined(door, region(0, 9, -0.76, 0.94, z, z + 2.32 / 3))
        ext("dark", gap), ext("graphite", plate)
        for y in (-0.55, 0.72):
            ext("metal", box(hull.x(y, z + 0.39), y, z + 0.39, 0.03, 0.06, 0.18, 0.01))
    # The flank blade, rising forward
    for lo, hi, material in ((-0.72, -0.36, "white"), (-0.36, -0.31, "citron")):
        band, skin = split(skin, [(0, -1, -0.07, -lo), (0, 1, 0.07, hi), (0, 0.8, 1, 3.3), (0, -1, -1, 8.6)])
        ext(material, band)
    spine, skin = split(skin, region(-0.42, 0.42, 0.5, 9, -6.05, 6.4))
    inside, edge = split(spine, region(-0.39, 0.39))
    ext("citron", edge), ext("graphite", inside)
    for i in range(13):
        for s in (-1, 1):
            z = 3.70 + i * 0.17
            slot, skin = split(skin, [(-s, 0, 0, -0.56), (s, 0, 0, 1.05), (0, -1, 0, -0.4), (0, 0, -1, -z), (0, 0, 1, z + 0.10)])
            ext("dark", slot), ext("metal", grown(split(slot, region(z1=z + 0.045))[0], 0.018))
    for z0, z1, y0, y1 in ((-7.2, -6.3, -0.84, -0.55), (-4.6, -3.4, -0.84, -0.50), (-3.2, -2.2, -0.84, -0.50), (3.6, 4.7, -0.84, -0.40), (4.9, 6.1, -0.10, 0.26)):
        for s in (-1, 1):
            gap, plate, skin = outlined(skin, [(0, -1, 0, -y0), (0, 1, 0, y1), (0, 0, -1, -z0), (0, 0, 1, z1), (-s, 0, 0, 0)])
            ext("dark", gap), ext("teal" if y1 > 0 else "graphite", plate)
            for z in (z0 + 0.09, z1 - 0.09):
                for y in (y0 + 0.05, y1 - 0.05):
                    ext("metal", box(s * hull.x(y, z), y, z, 0.012, 0.035, 0.07, 0.004))
    ext("teal", skin)


def outriggers():
    ex, ey, ez = ENGINE
    nacelle(ship, ex, ey, ez, K)
    squall.mount(ship, hull, 0.0)
    squall.pod_blades(ex, ey, ez, K)
    for k, (root, tip) in enumerate((
            (((0.85, 0.85, 3.95), (0.85, 0.85, 5.50), 0.20), ((3.62, 0.42, 3.35), (3.62, 0.42, 4.45), 0.15)),
            (((0.85, -0.75, 3.95), (0.85, -0.75, 5.35), 0.18), ((3.62, -0.40, 3.35), (3.62, -0.40, 4.35), 0.14)),
            (((0.60, 0.10, 6.45), (0.60, 0.10, 7.35), 0.17), ((3.30, 0.02, 5.90), (3.30, 0.02, 6.65), 0.13)))):
        squall.wishbone(root, tip, 1.80 if k < 2 else 1.30, 3.02, "white" if k == 0 else "graphite")
    for dz, r, m in ((0.0, 0.038, "foil"), (0.10, 0.028, "metal"), (0.18, 0.020, "rubber"), (0.24, 0.020, "copper")):
        ext(m, tube([(1.0, -0.78, 5.43 + dz), (1.55, -0.68, 5.32 + dz), (3.05, -0.45, 4.62 + dz), (3.45, -0.36, 4.55 + dz)], r, 10), True)
    for i in range(5):
        t = 0.08 + i * 0.21
        ext("trim", box(1.55 + 1.5 * t, -0.68 + 0.23 * t, 5.43 - 0.70 * t, 0.05, 0.11, 0.38, 0.012), True)
    quad_rcs(ship, hull.x(-0.62, 3.32), -0.62, 3.32)


def fittings():
    squall.hatch(HATCH, 0.27)
    squall.shoes(-5.6, -1.2, 3.0)
    for x, y, z, h in ((0.80, 1.36, -2.0, 0.8), (-0.80, 1.36, -2.6, 0.55), (0.80, 1.36, 0.8, 0.5)):
        ext("trim", cyl(x, y + 0.08, z, 0.035, 0.12, "y", 12))
        ext("metal", tube([(x, y + 0.05, z), (x, y + 0.05 + h, z + h * 0.18)], 0.011, 8))
    # Flat antenna blister on the spine
    ext("white", solid([[(w * math.cos(t), y, 1.7 + d * math.sin(t)) for t in (math.tau * k / 28 for k in range(28))] for y, w, d in ((1.45, 0.30, 0.95), (1.60, 0.27, 0.88), (1.67, 0.18, 0.66), (1.69, 0.06, 0.3))]))


# --- interior -------------------------------------------------------------------------------------------------------

def structure():
    z0, z1 = HATCH - 0.45, HATCH + 0.45
    out = WALL + 0.12
    # The neck behind the pilot, as wide as the Squall's cabin
    ship.span(S, "FloorNeck", (-1.05, DECK - 0.1, -7.3), (1.05, DECK, -5.3), "deck")
    ship.span(S, "CeilingNeck", (-1.07, CEIL, -6.15), (1.07, CEIL + 0.08, -5.25), "liner")
    for s in (-1, 1):
        ship.span(S, "WallNeck", (s * 0.95, DECK, -6.15), (s * 1.07, CEIL, -5.3), "liner")
        ship.span(S, "BulkheadCockpit", (s * 0.42, DECK, -5.35), (s * out, CEIL, -5.25), "liner")
    ship.span(S, "BulkheadCockpitHeader", (-0.42, DECK + 1.9, -5.35), (0.42, CEIL, -5.25), "liner")
    ship.span(S, "Floor", (-out, DECK - 0.1, -5.3), (out, DECK, 3.4), "deck")
    ship.span(S, "Ceiling", (-out, CEIL, -5.25), (out, CEIL + 0.08, 3.4), "liner")
    # Starboard wall round the window
    a, b, c, d = WINDOW
    ship.span(S, "WallStbdFwd", (WALL, DECK, -5.25), (out, CEIL, a), "liner")
    ship.span(S, "WallStbdLow", (WALL, DECK, a), (out, c, b), "liner")
    ship.span(S, "WallStbdHigh", (WALL, d, a), (out, CEIL, b), "liner")
    ship.span(S, "WallStbdAft", (WALL, DECK, b), (out, CEIL, 3.4), "liner")
    ship.span(S, "WindowGuard", (out, c, a), (out + 0.05, d, b), None)
    # Port wall, thicker round the hatch
    ship.span(S, "WallPortFwd", (-out, DECK, -5.25), (-WALL, CEIL, -1.7), "liner")
    ship.span(S, "WallPortLockFwd", (-1.42, DECK, -1.7), (-WALL, CEIL, z0), "liner")
    ship.span(S, "WallPortLockAft", (-1.42, DECK, z1), (-WALL, CEIL, 0.25), "liner")
    ship.span(S, "WallPortLockHeader", (-1.42, DECK + 1.9, z0), (-WALL, CEIL, z1), "liner")
    ship.span(S, "WallPortAft", (-out, DECK, 0.25), (-WALL, CEIL, 3.4), "liner")
    ship.span(S, "FloorSill", (-1.60, DECK - 0.06, z0), (-out, DECK, z1), "graphite")
    # The lock: forward wall and a partition the inner door slides forward into
    ship.span(S, "LockWallFwd", (-WALL, DECK, -1.7), (0.05, CEIL, -1.6), "liner")
    ship.span(S, "LockPartition", (-0.05, DECK, -1.6), (0.05, CEIL, -0.72), "liner")
    ship.span(S, "LockPartitionAft", (-0.05, DECK, 0.10), (0.05, CEIL, 0.15), "liner")
    ship.span(S, "LockPartitionHeader", (-0.05, DECK + 1.9, -0.72), (0.05, CEIL, 0.10), "liner")
    # Hold
    ship.span(S, "BulkheadHold", (-WALL, DECK, 0.15), (0.21, CEIL, 0.25), "graphite")
    ship.span(S, "BulkheadHoldStbd", (1.05, DECK, 0.15), (WALL, CEIL, 0.25), "graphite")
    ship.span(S, "BulkheadHoldHeader", (0.21, DECK + 1.9, 0.15), (1.05, CEIL, 0.25), "graphite")
    ship.span(S, "BulkheadAft", (-WALL, DECK, 3.3), (WALL, CEIL, 3.4), "liner")
    ship.span(I, "SafePort", (-WALL, DECK, 0.42), (-0.58, 0.78, 3.12), "graphite")
    ship.span(I, "SafeStbd", (0.58, DECK, 1.32), (WALL, 0.78, 3.12), "graphite")
    # Furniture
    ship.span(I, "NavConsole", (-WALL, -0.36, -5.10), (-0.84, -0.22, -3.78), "graphite")
    ship.span(I, "NavCabinet", (-WALL, DECK, -5.10), (-0.84, -0.36, -4.76), "graphite")
    ship.span(I, "NavCabinet", (-WALL, DECK, -4.02), (-0.84, -0.36, -3.78), "graphite")
    ship.span(I, "NavSeatBase", (-0.74, -0.66, -4.71), (-0.10, -0.54, -4.05), None)
    ship.span(I, "NavSeatBack", (-0.16, -0.62, -4.73), (0.00, 0.44, -4.03), None)
    ship.span(I, "NavSeatPlinth", (-0.57, DECK, -4.56), (-0.17, -0.66, -4.20), "graphite")
    ship.span(I, "BunkBox", (-WALL, DECK, -3.62), (-0.46, -0.52, -1.72), "graphite")
    ship.span(I, "BunkHead", (-WALL, DECK, -3.70), (-0.46, -0.18, -3.62), "graphite")
    ship.span(I, "Galley", (0.70, DECK, -3.62), (WALL, -0.05, -2.75), "graphite")
    ship.span(I, "GalleyUpper", (0.86, 0.42, -3.62), (WALL, 0.98, -2.75), "graphite")
    ship.span(I, "SuitCabinet", (0.70, DECK, -2.70), (WALL, 0.92, -1.86), "graphite")
    red = ship.sub("CylinderMesh", {"material": f'SubResource("{ship.material("red", False)}")', "top_radius": "0.06", "bottom_radius": "0.06", "height": "0.42"})
    ship.nodes.append(f'[node name="Extinguisher" type="MeshInstance3D" parent="Hull/Interior"]\nposition = Vector3(1.11, -0.42, -1.45)\nmesh = SubResource("{red}")\n')
    for x, a, b in ((0.70, -5.15, -1.80), (-0.70, -5.15, -1.80), (0.62, -1.65, 0.05), (-0.62, -1.5, 0.05), (0.40, 0.35, 3.2), (-0.40, 0.35, 3.2), (0.54, -6.0, -5.4), (-0.54, -6.0, -5.4)):
        ship.span(I, "LightStrip", (x - 0.04, CEIL - 0.02, a), (x + 0.04, CEIL, b), "strip")


def rib(z, wall):
    squall.rib(z, WALL=wall)


def services(x, a, b):
    """Pipes and cables in a tray under the ceiling."""
    for dx, r, m in ((-0.20, 0.03, "rubber"), (-0.13, 0.02, "metal"), (-0.07, 0.022, "citron"), (0.0, 0.034, "foil"), (0.08, 0.024, "rubber"), (0.15, 0.02, "copper"), (0.21, 0.026, "rubber")):
        inn(m, tube([(x + dx, 1.005, a), (x + dx, 1.005, b)], r, 10))
    n = max(1, round((b - a) / 0.5))
    for i in range(n):
        z = a + (i + 0.5) * (b - a) / n
        inn("trim", box(x, 0.965, z, 0.52, 0.014, 0.045, 0.004) + box(x + 0.255, 1.0, z, 0.014, 0.08, 0.045, 0.004) + box(x - 0.255, 1.0, z, 0.014, 0.08, 0.045, 0.004))


def runner(x0, x1, a, b):
    inn("rubber", box((x0 + x1) / 2, DECK + 0.004, (a + b) / 2, x1 - x0, 0.010, b - a, 0.003))
    for x in (x0 - 0.018, x1 + 0.018):
        inn("citron", box(x, DECK + 0.003, (a + b) / 2, 0.025, 0.009, b - a, 0.002))


def doorway(x, z, across_z=False):
    """Trim round a 0.84 m door, both faces; across_z for a door in a wall that runs along the ship."""
    faces = {"trim": [], "citron": []}
    for w in (-0.066, 0.066):
        for s in (-1, 1):
            faces["trim"] += box(s * 0.455, DECK + 0.95, w, 0.06, 1.9, 0.03, 0.008)
            faces["citron"] += box(s * 0.432, DECK + 0.95, w * 1.28, 0.012, 1.8, 0.006, 0.002)
        faces["trim"] += box(0, DECK + 1.93, w, 0.97, 0.06, 0.03, 0.008)
    for m, f in faces.items():
        inn(m, [tuple((x + (c if across_z else a), b, z + (-a if across_z else c)) for a, b, c in q) for q in f])


def cabin():
    rows = ((-0.86, -0.30), (-0.28, 0.26), (0.28, 0.72))
    for s in (-1, 1):
        pads(ship, s, 0.95, -6.08, -5.42, rows, 1)
    pads(ship, 1, WALL, -5.15, -4.80, rows, 1)
    pads(ship, 1, WALL, -4.75, -3.90, ((-0.86, -0.36), (-0.34, 0.14)), 2)
    pads(ship, 1, WALL, -1.24, -0.92, ((-0.86, -0.30), (-0.28, 0.26)), 1)
    pads(ship, 1, WALL, -0.32, 0.10, ((-0.86, -0.30), (-0.28, 0.26)), 1)
    for z in (-1.52, 0.0):      # lock: suit hooks and a boot rail either side of the hatch
        inn("trim", box(-1.18, 0.62, z, 0.04, 0.05, 0.10, 0.01))
        inn("citron", tube([(-1.17, 0.62, z), (-1.10, 0.60, z), (-1.08, 0.64, z)], 0.009, 8))
    pads(ship, -1, WALL, -3.58, -1.76, ((-0.36, 0.06), (0.08, 0.50)), 4)
    for z, w in ((-6.10, 0.95), (-5.40, 0.95), (-5.20, WALL), (-1.75, WALL), (0.30, WALL), (3.25, WALL)):
        rib(z, w)
    services(0, -6.06, -5.36), services(0, -5.24, -1.72), services(0, 0.26, 3.29)
    runner(-0.33, 0.33, -6.8, -5.37), runner(0.17, 0.66, -5.23, -3.70), runner(-0.42, 0.66, -3.68, -1.72), runner(0.30, 0.95, -1.68, 0.13), runner(-0.95, -0.25, -1.57, 0.13), runner(-0.52, 0.52, 0.28, 3.27)
    doorway(0, -5.30), doorway(0.63, 0.20), doorway(0, -0.31, True)
    # Window reveal, from the pressure wall out to the glass, and its frame inside
    a, b, c, d = WINDOW
    e = [(z, y) for z, y in ((a, c), (b, c), (b, d), (a, d))]
    for (za, ya), (zb, yb) in zip(e, e[1:] + e[:1]):
        n = 6
        for i in range(n):
            p, q = ((za + (zb - za) * t, ya + (yb - ya) * t) for t in (i / n, (i + 1) / n))
            inn("graphite", both_sides([((WALL, p[1], p[0]), (hull.x(p[1], p[0]) - 0.015, p[1], p[0]), (hull.x(q[1], q[0]) - 0.015, q[1], q[0]), (WALL, q[1], q[0]))]))
    for y in (c - 0.03, d + 0.03):
        inn("trim", box(WALL - 0.01, y, (a + b) / 2, 0.04, 0.06, b - a + 0.12, 0.012))
    for z in (a - 0.03, b + 0.03):
        inn("trim", box(WALL - 0.01, (c + d) / 2, z, 0.04, d - c + 0.12, 0.06, 0.012))


def navigator():
    """The second seat, facing port, at a console with its screens on the wall."""
    seat(ship, -0.42, -0.52, -4.38, math.pi / 2)
    for z in (-4.56, -4.20):
        inn("trim", box(-0.39, -0.70, z, 0.70, 0.06, 0.05, 0.01))
    inn("trim", box(-1.02, -0.212, -4.44, 0.34, 0.016, 1.28, 0.006))
    inn("dark", box(-1.185, 0.17, -4.44, 0.03, 0.66, 1.26, 0.01))
    inn("leather", solid([[(x, y, z) for x, y in ((-1.19, 0.53), (-1.02, 0.53), (-0.98, 0.555), (-1.02, 0.58), (-1.19, 0.58))] for z in (-5.08, -3.80)]))
    inn("lamp_citron", box(-1.03, 0.522, -4.44, 0.02, 0.008, 1.1, 0.002))
    inn("screen", box(-0.98, -0.203, -4.44, 0.16, 0.010, 0.42, 0.003))
    for i in range(10):
        for j in range(4):
            inn("dark", box(-1.036 + j * 0.038, -0.199, -4.629 + i * 0.042, 0.032, 0.014, 0.036, 0.004))
    for z in (-4.92, -3.96):
        switches(ship, -1.0, -0.204, z, 4, 4, 0.055, 0.055)
    for z, w in ((-4.93, 0.28), (-3.90, 0.18)):
        for i in range(5):
            inn("trim", box(-0.832, -0.80 + i * 0.05, z, 0.012, 0.016, w, 0.003))
    inn("citron", tube([(-0.835, -0.235, -5.08), (-0.835, -0.235, -3.80)], 0.006, 6))


def bunk():
    inn("pad", box(-0.83, -0.46, -2.67, 0.70, 0.12, 1.84, 0.04))
    inn("leather", box(-0.83, -0.37, -3.36, 0.50, 0.10, 0.34, 0.04))
    inn("graphite", box(-0.83, -0.385, -2.18, 0.72, 0.05, 0.82, 0.02))          # folded blanket and straps over it
    for z in (-3.0, -2.35):
        inn("citron", box(-0.83, -0.394 if z < -2.5 else -0.357, z, 0.71, 0.007, 0.05, 0.002))
    inn("trim", tube([(-0.47, -0.42, -2.9), (-0.47, -0.22, -2.85), (-0.47, -0.22, -2.05), (-0.47, -0.42, -2.0)], 0.014, 10))
    for z in (-3.14, -2.20):    # drawers under it
        inn("dark", box(-0.456, -0.735, z, 0.010, 0.36, 0.90, 0.003))
        inn("teal", box(-0.450, -0.735, z, 0.014, 0.33, 0.87, 0.006))
        inn("citron", tube([(-0.445, -0.66, z - 0.10), (-0.415, -0.66, z - 0.09), (-0.415, -0.66, z + 0.09), (-0.445, -0.66, z + 0.10)], 0.008, 8))
    # Shelf with a net rail, a reading lamp and a curtain gathered at the foot
    inn("graphite", box(-1.05, 0.62, -2.67, 0.30, 0.03, 1.82, 0.008))
    inn("metal", tube([(-0.91, 0.72, -3.56), (-0.91, 0.72, -1.78)], 0.008, 8))
    for i in range(8):
        inn("metal", tube([(-0.91, 0.63, -3.54 + i * 0.25), (-0.91, 0.72, -3.54 + i * 0.25)], 0.005, 6))
    for z, h, m in ((-3.35, 0.16, "teal"), (-3.17, 0.20, "white"), (-3.05, 0.12, "citron"), (-2.4, 0.18, "foil")):
        inn(m, box(-1.06, 0.635 + h / 2, z, 0.20, h, 0.11, 0.012))
    inn("lamp_white", box(-1.14, 0.42, -3.52, 0.05, 0.05, 0.14, 0.01))
    inn("trim", tube([(-0.46, 0.90, -3.60), (-0.46, 0.90, -1.74)], 0.012, 8))
    inn("trim", tube([(-0.46, 0.90, -3.60), (-0.46, 1.05, -3.60)], 0.012, 8) + tube([(-0.46, 0.90, -2.67), (-0.46, 1.05, -2.67)], 0.012, 8))
    curtain = [(-0.46 + 0.035 * math.sin(i * 1.9), -1.98 + i * 0.012) for i in range(21)]
    inn("pad", both_sides([((x0, -0.45, z0), (x0, 0.89, z0), (x1, 0.89, z1), (x1, -0.45, z1)) for (x0, z0), (x1, z1) in zip(curtain, curtain[1:])]))


def galley():
    inn("trim", box(0.94, -0.035, -3.185, 0.52, 0.03, 0.88, 0.010))
    inn("metal", box(0.94, -0.022, -3.40, 0.32, 0.012, 0.30, 0.005))                # sink with its tap
    inn("dark", box(0.94, -0.017, -3.40, 0.26, 0.010, 0.24, 0.005))
    inn("metal", tube([(1.13, -0.03, -3.40), (1.13, 0.17, -3.40), (1.08, 0.21, -3.40), (1.00, 0.20, -3.40), (0.98, 0.15, -3.40)], 0.013, 10))
    inn("graphite", box(1.05, 0.12, -2.97, 0.26, 0.28, 0.34, 0.02))                 # heater
    inn("dark", box(0.915, 0.13, -3.01, 0.012, 0.19, 0.22, 0.004))
    inn("lamp_citron", box(0.912, 0.20, -2.85, 0.008, 0.02, 0.05, 0.002))
    for z in (-3.40, -2.97):
        inn("dark", box(0.696, -0.50, z, 0.010, 0.80, 0.42, 0.003) + box(0.856, 0.70, z, 0.010, 0.50, 0.42, 0.003))
        inn("teal", box(0.690, -0.50, z, 0.014, 0.77, 0.39, 0.006) + box(0.850, 0.70, z, 0.014, 0.47, 0.39, 0.006))
        inn("citron", box(0.680, -0.17, z, 0.014, 0.02, 0.16, 0.004) + box(0.840, 0.52, z, 0.014, 0.02, 0.16, 0.004))
    for i, z in enumerate((-3.24, -3.16)):
        inn("white" if i else "citron", cyl(1.08, 0.025, z, 0.036, 0.09, "y", 20))
    # Suit cabinet
    for z in (-2.49, -2.07):
        inn("dark", box(0.696, 0.0, z, 0.010, 1.76, 0.405, 0.003))
        inn("teal", box(0.690, 0.0, z, 0.014, 1.73, 0.38, 0.006))
        for i in range(6):
            inn("dark", box(0.682, 0.66 - i * 0.03, z, 0.006, 0.012, 0.25, 0.002) + box(0.682, -0.60 - i * 0.03, z, 0.006, 0.012, 0.25, 0.002))
    for z in (-2.32, -2.24):
        inn("citron", tube([(0.685, -0.12, z), (0.655, -0.10, z), (0.655, 0.10, z), (0.685, 0.12, z)], 0.008, 8))
    # Extinguisher bracket, grab rails in the passage and the lock
    inn("trim", box(1.18, -0.28, -1.45, 0.05, 0.05, 0.15, 0.008) + box(1.18, -0.55, -1.45, 0.05, 0.05, 0.15, 0.008))
    for x, y, z0, z1 in ((1.0, 0.30, -1.30, -0.10), (-0.09, 0.15, -1.52, -0.80)):
        w = 1.2 if x > 0 else -0.05
        o = w - 0.065
        inn("citron", tube([(w, y, z0), (o, y, z0 + 0.05), (o, y, z1 - 0.05), (w, y, z1)], 0.013, 10))


def hold():
    """Numbered safes down both sides: each with its own bolts, dial and seal lamp."""
    def safe(s, z0, z1, y0, y1, n):
        def put(m, faces):
            inn(m, faces if s > 0 else mirrored(faces))
        z, y, w, h = (z0 + z1) / 2, (y0 + y1) / 2, z1 - z0, y1 - y0
        put("dark", box(0.576, y, z, 0.012, h - 0.02, w - 0.02, 0.003))
        put("white" if n % 3 == 1 else "teal", box(0.565, y, z, 0.026, h - 0.05, w - 0.05, 0.010))
        put("trim", box(0.550, y, z, 0.012, h - 0.20, w - 0.22, 0.005))
        put("metal", [tuple((0.532 - c, y + b, z + a) for a, b, c in f) for f in ring(0, 0, 0, 0.055, 0.02, 0.014, 20)])
        put("citron", cyl(0.534, y, z, 0.022, 0.03, "x", 16))
        for a in (-1, 1):
            for b in (-1, 1):
                put("metal", cyl(0.551, y + b * (h / 2 - 0.06), z + a * (w / 2 - 0.06), 0.016, 0.014, "x", 6))
        put("lamp_green", box(0.541, y + h / 2 - 0.14, z + w / 2 - 0.18, 0.008, 0.018, 0.05, 0.002))
        ship.label(f"{n:02d}", (s * 0.542, y + h / 2 - 0.155, z - (w / 2 - 0.2)), -90 * s, 0.07)
    n = 1
    for s, z0, cols in ((-1, 0.42, 3), (1, 1.32, 2)):
        for i in range(cols):
            for y0, y1 in ((-0.93, -0.36), (-0.36, 0.21), (0.21, 0.78)):
                safe(s, z0 + i * 0.9, z0 + (i + 1) * 0.9, y0, y1, n)
                n += 1
    for s, a, b in ((-1, 0.42, 3.12), (1, 1.32, 3.12)):
        inn("citron", box(s * 0.585, 0.795, (a + b) / 2, 0.03, 0.03, b - a, 0.006))
        inn("graphite", box(s * 0.92, 0.92, (a + b) / 2, 0.50, 0.20, b - a, 0.02))          # duct over the safes
        for i in range(int((b - a) / 0.3)):
            inn("dark", box(s * 0.668, 0.92, a + 0.15 + i * 0.3, 0.008, 0.10, 0.20, 0.003))
    inn("trim", box(0, DECK + 0.012, 1.9, 0.72, 0.014, 0.86, 0.005))                        # under-deck well
    inn("graphite", box(0, DECK + 0.018, 1.9, 0.66, 0.012, 0.80, 0.004))
    for z in (1.60, 2.20):
        inn("citron", tube([(-0.09, DECK + 0.024, z), (-0.08, DECK + 0.047, z), (0.08, DECK + 0.047, z), (0.09, DECK + 0.024, z)], 0.008, 8))


def scripted():
    half = math.pi / 2
    ship.script("NavigatorSeat", "seat", (-0.42, -0.5, -4.38), {"EyeOffset": "Vector3(0, 0.85, 0.1)", "ExitOffset": "Vector3(0.95, -0.45, 0.75)", "Role": 1, "Prompt": '"Sit at the navigator\'s station"'}, (0, half, 0))
    for name, z, y, page, size in (("MfdNavChart", -4.44, 0.24, 3, (0.50, 0.40)), ("MfdNavRadar", -4.885, 0.24, 1, (0.34, 0.27)), ("MfdNavSystems", -3.995, 0.24, 0, (0.34, 0.27))):
        ship.script(name, "mfd", (-1.13, y, z), {"Page": page, "SizeM": "Vector2({}, {})".format(*size)}, (0, half, 0))

    def panel(name, pos, yaw, title, *slots):
        ship.script(name, "repair", pos, {"Title": f'"{title}"', "Slots": "PackedStringArray({})".format(", ".join(f'"{s}"' for s in slots))}, (0, yaw, 0))
    panel("AvionicsPanel", (0.92, -0.05, -5.75), -half, "Avionics access", "sensors", "capacitor", "hardpoint_nose", "weapon_nose")
    panel("SystemsPanel", (1.17, -0.10, -0.62), -half, "Life support and shield access", "life_support", "shield", "rcs", "cargo", "radiator_port_upper", "radiator_port_lower",
          "radiator_starboard_upper", "radiator_starboard_lower")
    panel("EngineeringPanel", (0, 0.0, 3.27), math.pi, "Engineering access", "reactor", "main_engine_port", "main_engine_starboard", "decoy_port", "decoy_starboard", "long_range_drive")
    ship.script("CabinBreaches", "breaches", (0, 0, 0))
    ship.script("ExtinguisherStation", "extinguisher", (1.11, -0.42, -1.45), paths={"Ship": "..", "Mesh": "../Hull/Interior/Extinguisher"})
    ship.script("CabinFires", "fires", (0, 0, 0), paths={"Ship": "..", "Extinguisher": "../ExtinguisherStation"})
    ship.script("Airlock", "airlock", (-1.17, 0.15, -0.14), {"OuterOffset": f"Vector3(-2.7, -0.1, {HATCH})", "InnerStandPoint": f"Vector3(-0.62, -0.95, {HATCH})", "AirlockId": '"port_airlock"',
                "Prompt": '"Open the outer hatch"', "OpeningCenter": f"Vector3(-1.52, 0, {HATCH})", "OpeningNormal": "Vector3(-1, 0, 0)", "OpeningSize": "Vector2(0.9, 1.9)"})
    doors = {"Grid": "../Hull", "Ship": ".."}
    ship.script("CockpitDoor", "door", (0, 0, -5.30), {"Size": "Vector3(0.84, 1.9, 0.05)", "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": '"cockpit_door"'}, paths=doors)
    ship.script("AirlockInnerDoor", "door", (0, 0, -0.31), {"Size": "Vector3(0.82, 1.9, 0.05)", "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": '"airlock_inner"'}, (0, half, 0), doors)
    ship.script("HoldDoor", "door", (0.63, 0, 0.20), {"Size": "Vector3(0.84, 1.9, 0.07)", "SlideAxis": "Vector3(-1, 0, 0)", "PressureDoorId": '"hold_door"', "panel": "graphite"}, paths=doors)
    ship.script("AirlockPanel", "lockpanel", (-0.62, 0.25, -1.575), {"AirlockId": '"port_airlock"'})
    ship.script("AirlockPanelPassage", "lockpanel", (0.075, 0.25, -0.95), {"AirlockId": '"port_airlock"'}, (0, half, 0))
    ship.script("SuitLocker", "locker", (0.70, 0.1, -2.28), paths={})
    ship.script("CargoAccess", "cargo", (0, -0.88, 1.9), {"Prompt": '"Secure hold"'})
    for name, pos, reach, energy in (("NeckLight", (0, 0.8, -5.7), 2.0, 0.5), ("CabinLight", (0.1, 0.8, -4.3), 3.2, 0.9), ("CabinLightAft", (0.1, 0.8, -2.5), 3.0, 0.8),
                                     ("PassageLight", (0.62, 0.8, -0.8), 2.4, 0.7), ("AirlockLight", (-0.6, 0.8, -0.75), 2.2, 0.7), ("HoldLight", (0, 0.75, 1.8), 3.4, 1.0)):
        ship.light(name, pos, reach, energy, strips=name == "CabinLight")
    ship.probe("CockpitProbe", (-1.0, -1.0, -8.4), (1.0, 1.1, -5.3))
    ship.probe("CabinProbe", (-1.25, -1.0, -5.3), (1.25, 1.1, -1.65))
    ship.probe("PassageProbe", (0.0, -1.0, -1.65), (1.25, 1.1, 0.2))
    ship.probe("AirlockProbe", (-1.45, -1.0, -1.65), (0.0, 1.1, 0.2))
    ship.probe("HoldProbe", (-1.25, -1.0, 0.2), (1.25, 1.1, 3.35))


def paint():
    up = (0, 1, 0)
    for s in (-1, 1):
        out = (s, 0, 0)
        z = -2.20 if s > 0 else -3.10
        ship.decal("wordmark", (s * 1.70, 0.62, z), out, up, 2.70, 0.544)
        ship.decal("courant", (s * 1.72, 0.17, z), out, up, 1.75, 0.2145, far=60)
        ship.decal("number_24", (s * (ENGINE[0] + 1.2), 0.07, 5.98), out, up, 1.30, 0.743, 0.6)
        ship.decal("logo", (s * 0.08, 1.42, 4.35 + TAIL), out, up, 0.62, 0.62, 0.16)
        ship.label("RESCUE", (s * (hull.x(0.15, -5.0) + 0.012), 0.15, -5.0), 90 * s, 0.07, far=30)
    ship.decal("logo", (1.70, 0.36, 1.75), (1, 0, 0), up, 0.95, 0.95)
    ship.decal("number_24", (0, hull.top(-9.6) + 0.02, -9.4), (0, 0.93, -0.36), (0, 0.36, 0.93), 0.72, 0.41, 0.5)
    ship.label("COCKPIT", (0, 0.99, -5.235), 0, 0.045)
    ship.label("SECURE HOLD\nCOURIER'S SEAL REQUIRED", (-0.40, 0.62, 0.262), 0, 0.045)
    ship.label("SECURE HOLD", (0.63, 0.995, 0.137), 180, 0.040)
    ship.label("AIRLOCK", (0.056, 0.995, -0.31), 90, 0.040)
    ship.label("SUITS", (0.681, 0.28, -2.49), -90, 0.055)


def main():
    fuselage(), outriggers(), fittings()
    squall.mount(ship, hull, TAIL)
    squall.tail()
    squall.mount(ship, hull, COCKPIT)
    squall.nose(), squall.cockpit_structure(), squall.canopy_lining(), squall.cockpit(), squall.cockpit_scripts()
    squall.mount(ship, hull, 0.0)
    structure(), cabin(), navigator(), bunk(), galley(), hold(), scripted(), paint()
    with open(DATA) as f:
        zones = json.load(f)["cabin"]["zones"]
    ship.check(zones, lambda p: p[2] < squall.GLASS_AFT + COCKPIT + 0.01 and p[1] > squall.sill(p[2] - COCKPIT) - 0.02)
    low = min(p[1] for (g, _), faces in ship.parts.items() if g == "ext" for f in faces for p, _ in f)
    assert low > -1.64, f"below the pad: {low}"
    ship.write(DATA, (0.2, DECK, -2.6), [
        ("Fuselage", (-1.74, -1.48, -5.2), (1.74, 1.54, 4.6)), ("Cockpit", (-1.42, -1.40, -8.0), (1.42, 1.46, -5.2)), ("Nose", (-0.85, -1.15, -10.9), (0.85, 0.1, -8.0)),
        ("Tail", (-1.1, -1.1, 4.6), (1.1, 1.3, 9.2)), ("NacellePort", (-5.4, -1.2, 2.3), (-3.0, 1.2, 9.4)), ("NacelleStarboard", (3.0, -1.2, 2.3), (5.4, 1.2, 9.4)),
        ("ArmsPort", (-3.0, -0.85, 3.4), (-1.1, 0.95, 7.2)), ("ArmsStarboard", (1.1, -0.85, 3.4), (3.0, 0.95, 7.2)), ("Fin", (-0.08, 1.2, 5.8), (0.08, 2.28, 7.7))])


if __name__ == "__main__":
    main()
