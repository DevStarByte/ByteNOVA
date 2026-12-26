#!/usr/bin/env python3
"""Generates the Comfrey RA-2, Celandine's rapid-response ambulance: Scenes/Ships/Comfrey.tscn and Assets/Models/comfrey/*.obj.

Run from the repo root: python3 Tools/celandine_comfrey.py, then godot-mono --headless --path . --import
Fore to aft: cockpit, treatment bay, receiving (stretcher airlock to port), engineering. Data: Data/Ships/comfrey_ra2.json.
"""
import json
import math

from celandine import *

DATA = json.load(open("Data/Ships/comfrey_ra2.json"))
CEIL, LOW, ENG = 1.85, 1.6, 1.7       # ceilings: rooms, cockpit and airlock, engineering
HATCH = dict(z0=-0.3, z1=1.3, y0=DECK, y1=1.5, x=-4.2)
TAIL = 0.5                            # height of the thrust axis
hull = Shell([
    (-11.75, 0.10, -0.24, -0.44, 2.0), (-11.6, 0.42, 0.02, -0.66, 2.0), (-11.2, 0.88, 0.24, -0.90, 2.0), (-10.4, 1.42, 0.62, -1.12, 2.1),
    (-9.5, 1.90, 1.14, -1.28, 2.3), (-8.5, 2.32, 1.72, -1.40, 2.5), (-7.2, 2.92, 2.20, -1.50, 2.7), (-5.4, 3.62, 2.50, -1.55, 2.9),
    (-2.5, 4.02, 2.62, -1.57, 3.2), (0.5, 4.15, 2.65, -1.57, 3.3), (3.0, 4.04, 2.62, -1.54, 3.1), (5.5, 3.32, 2.48, -1.42, 2.8),
    (7.5, 2.42, 2.22, -1.14, 2.4), (8.8, 1.72, 1.98, -0.96, 2.1), (9.8, 1.42, 1.88, -0.88, 2.0), (10.6, 1.30, 1.80, -0.80, 2.0)],
    rake=lambda v: 0.55 * math.exp(-((v + 7.6) / 1.5) ** 2))
GLASS_V = (-10.15, -9.0, -7.75, -6.7)       # glazing rows; bars between them
GLASS_D = (27.0, 58.0, 122.0, 153.0)
JAMB = 0.15


def outside():
    pd = [hull.deg_at(0.5, y, port=True) for y in (HATCH["y0"] - JAMB, HATCH["y1"] + JAMB)]
    portal = lambda x, y, z: x < -2 and HATCH["z0"] - JAMB < z < HATCH["z1"] + JAMB and HATCH["y0"] - JAMB < y < HATCH["y1"] + JAMB

    def paint(v, d):
        if HATCH["z0"] - JAMB < v < HATCH["z1"] + JAMB and pd[1] < d < pd[0]:
            return None
        if GLASS_V[0] < v < GLASS_V[-1] and GLASS_D[0] < d < GLASS_D[-1]:
            return "glass"
        if v < -11.45:
            return "dark"
        return "belly" if d < -52 or d > 232 else "shell"
    hull.skin("ext", paint, row_list(hull.z0, hull.z1, (-11.6, -11.45, *GLASS_V, HATCH["z0"] - JAMB, HATCH["z1"] + JAMB), 0.2),
              deg_list((-52.0, 232.0, *GLASS_D, 90.0, *pd), 3.6), lip=0.09)
    # Glazing bars: a dark wrap round the brow, one arch and two spines
    for v in (GLASS_V[0], GLASS_V[-1]):
        hull.ribbon("ext", "trim", [(v, d) for d in range(27, 154, 7)], 0.11, 0.022)
    for v in GLASS_V[1:-1]:
        hull.ribbon("ext", "trim", [(v, d) for d in range(27, 154, 7)], 0.06, 0.014, 0.05)
    for d in GLASS_D:
        w = 0.11 if d in (GLASS_D[0], GLASS_D[-1]) else 0.06
        hull.ribbon("ext", "trim", [(GLASS_V[0] + (GLASS_V[-1] - GLASS_V[0]) * k / 14, d) for k in range(15)], w, 0.022 if w > 0.1 else 0.014, 0.05)
    # Inside of the skin round the cockpit, below and behind the glass
    rows = [-10.6 + 0.35 * k for k in range(15)]
    for lo, hi in ((-20, GLASS_D[0]), (GLASS_D[-1], 200)):
        hull.patch("int", "smooth", rows, lambda v: lo, lambda v: hi, 8, -0.09, inward=True)
    hull.patch("int", "smooth", [-6.7 + 0.24 * k for k in range(6)], lambda v: GLASS_D[0], lambda v: GLASS_D[-1], 22, -0.09, inward=True)

    # Livery: a green sepal along each flank running out to a point forward, a yellow vein above it
    def sepal(v):
        t = min(max((v + 6.2) / 12.5, 0.0), 1.0)
        return t ** 0.8
    rows = row_list(-6.2, 9.0, (HATCH["z0"] - JAMB, HATCH["z1"] + JAMB), 0.2)
    top = lambda v: -8 + 27 * sepal(v)
    low = lambda v: -8 - 26 * sepal(v)
    hull.patch("ext", "green", rows, low, top)
    hull.patch("ext", "yellow", rows, lambda v: top(v) + 1.6, lambda v: top(v) + 1.6 + 2.6 * sepal(v), 1)
    hull.patch("ext", "green", rows, lambda v: 180 - top(v), lambda v: 180 - low(v), skip=portal)
    hull.patch("ext", "yellow", rows, lambda v: 180 - top(v) - 1.6 - 2.6 * sepal(v), lambda v: 180 - top(v) - 1.6, 1, skip=portal)

    # Panel joints that follow the seed's curve
    for v in (-5.6, -2.6, 2.2, 5.0, 7.4):
        for a, b in ((-50, 178) if v in (-5.6,) else (-50, 230),):
            hull.ribbon("ext", "dark", [(v, a + (b - a) * k / 110) for k in range(111)], 0.018, 0.005, 0.01)
    for d in (62, 118):
        hull.ribbon("ext", "dark", [(-6.4 + 15.4 * k / 70, d) for k in range(71)], 0.018, 0.005, 0.01)
    # Dorsal spine: a low fairing with antennas, a beacon and the retractable dish
    hull.ribbon("ext", "white", [(-4.6 + 10.6 * k / 24, 90) for k in range(25)], 0.62, 0.085, 0.05)
    hull.ribbon("ext", "trim", [(-4.2 + 9.8 * k / 24, 90) for k in range(25)], 0.24, 0.10, 0.05)
    for v in (-3.4, 0.4, 4.4):
        hull.place("ext", "metal", box(0, 0.11, 0, 0.5, 0.03, 0.34, 0.01), v, 90)
    for v in (-4.3, 5.7):
        hull.place("ext", "beacon", cyl(0, 0.15, 0, 0.075, 0.12, "y", 16, 0.095), v, 90)
        hull.place("ext", "trim", cyl(0, 0.085, 0, 0.12, 0.05, "y", 20), v, 90)
    for v, x, l in ((1.6, 0.42, 1.0), (2.1, -0.42, 0.75), (2.5, 0.42, 0.55)):
        hull.place("ext", "metal", tube([(x, 0, 0), (x, l * 0.5, 0.04), (x, l, 0.12)], 0.011, 6), v, 90)
        hull.place("ext", "trim", cyl(x, 0.03, 0, 0.045, 0.09, "y", 10), v, 90)
    hull.place("ext", "white", [f for f in revolve_y([(0.0, 0.34), (0.10, 0.36), (0.22, 0.31), (0.32, 0.18), (0.36, 0.0)])], -1.6, 90, 0.08)
    # Nose: lidar windows round the tip, landing lamps in the chin
    for d in (-30, 210):
        hull.place("ext", "dark", box(0, 0.0, 0, 0.30, 0.03, 0.20, 0.03), -10.5, d)
        hull.place("ext", "lamp", cyl(-0.07, 0.015, 0, 0.05, 0.02, "y", 16) + cyl(0.07, 0.015, 0, 0.05, 0.02, "y", 16), -10.5, d)
        hull.place("ext", "metal", box(0, 0.0, 0, 0.34, 0.022, 0.24, 0.02), -10.5, d)
    for d in range(0, 360, 45):
        hull.place("ext", "metal", cyl(0, 0.0, 0, 0.035, 0.02, "y", 12), -11.38, d)
    # Service hatches, vents, thrusters, handholds
    for v, d, w, l in ((-5.0, 58, 0.6, 0.9), (4.9, 44, 0.7, 1.0), (-4.0, -40, 0.5, 1.0), (4.0, -42, 0.5, 1.2)):
        service_hatch(hull, v, d, w, l)
    for v in (-9.0, 6.6):
        for d in (-44, 12 if v < 0 else 32):
            thruster_quad(hull, v, d)
    for i in range(7):
        hull.place("ext", "dark", box(0, 0.004, -0.42 + i * 0.14, 0.5, 0.02, 0.07, 0.006), 7.7, 62, both=True)
    handrail(hull, [(-5.0 + 0.8 * k, 52) for k in range(5)], both=True)
    handrail(hull, [(2.6 + 0.7 * k, 52) for k in range(4)], both=True)
    # Running lights, belly fittings
    hull.place("ext", "navgreen", box(0, 0.02, 0, 0.07, 0.05, 0.22, 0.02), 0.5, 3)
    hull.place("ext", "navred", box(0, 0.02, 0, 0.07, 0.05, 0.22, 0.02), -4.6, 177)
    for v, d in ((-7.0, -90), (3.4, -70), (3.4, -110)):       # skids' doors; the feet stand flush with the pad
        hull.place("ext", "dark", box(0, 0.0, 0, 0.62, 0.012, 1.3, 0.004), v, d)
        hull.place("ext", "white", box(-0.15, 0.004, 0, 0.27, 0.014, 1.24, 0.005) + box(0.15, 0.004, 0, 0.27, 0.014, 1.24, 0.005), v, d)
    for v in (-4.5, -1.0, 1.4):
        hull.place("ext", "trim", box(0, 0.004, 0, 1.4, 0.016, 0.9, 0.006), v, -90)


def revolve_y(profile, n=24):
    """A smooth dome standing on Y from (height, radius) pairs, as plain faces (place() turns points only)."""
    rows = [[(r * math.cos(math.tau * k / n), h, -r * math.sin(math.tau * k / n)) for k in range(n)] for h, r in profile]
    return solid([[p for p in row] for row in rows if True][:-1] + [[(p[0] * 0.05, profile[-1][0], p[2] * 0.05) for p in rows[0]]])


def rescue_door():
    """The stretcher hatch: a proud portal in the port flank, floodlit, with rails the panel slides aft on."""
    z0, z1, y0, y1, x = (HATCH[k] for k in ("z0", "z1", "y0", "y1", "x"))
    inner = -3.82
    for lo, hi in (((x - 0.05, y1, z0 - JAMB), (inner, y1 + JAMB, z1 + JAMB)), ((x - 0.05, y0 - JAMB, z0 - JAMB), (inner, y0 - 0.002, z1 + JAMB)),
                   ((x - 0.05, y0, z0 - JAMB), (inner, y1, z0)), ((x + 0.045, y0, z1), (inner, y1, z1 + JAMB))):
        block("green", lo, hi, 0.03, "ext")
    solid_box("PortalTop", (x + 0.05, y1, z0 - JAMB), (-3.7, y1 + 0.12, z1 + JAMB))
    solid_box("PortalFwd", (x + 0.05, y0, z0 - JAMB), (-3.7, y1, z0))
    solid_box("PortalAft", (x + 0.05, y0, z1), (-3.7, y1, z1 + JAMB))
    solid_box("PortalSill", (x + 0.03, y0 - 0.1, z0 - JAMB), (-3.7, y0, z1 + JAMB))
    block("floor", (x + 0.05, y0 - 0.06, z0), (-3.88, y0 + 0.001, z1), 0.002, "int")
    block("yellow", (x - 0.06, y1 + 0.02, z0 - 0.02), (x - 0.045, y1 + 0.05, z1 + 0.02), 0.003, "ext")
    block("yellow", (x - 0.06, y0, z0 - 0.05), (x - 0.045, y1 + 0.05, z0 - 0.02), 0.003, "ext")
    # Rails and carriages
    for y in (y1 + 0.09, y0 - 0.09):
        block("metal", (x + 0.02, y - 0.03, z1 + JAMB), (x + 0.06, y + 0.03, 3.25), 0.01, "ext")
        for z in (1.75, 2.45, 3.15):
            w = -hull.point(z, hull.deg_at(z, y, True))[0]
            block("trim", (x + 0.05, y - 0.04, z - 0.05), (-w + 0.05, y + 0.04, z + 0.05), 0.01, "ext")
    # Flood lights over the hatch and grab bars beside it
    for z in (z0 + 0.25, 0.5, z1 - 0.25):
        block("trim", (x - 0.12, y1 + 0.16, z - 0.17), (-3.95, y1 + 0.27, z + 0.17), 0.02, "ext")
        block("lamp", (x - 0.10, y1 + 0.145, z - 0.14), (x + 0.08, y1 + 0.165, z + 0.14), 0.005, "ext")
    add("ext", "yellow", tube([(-4.0, 0.0, z0 - 0.28), (-4.22, 0.05, z0 - 0.28), (-4.22, 1.25, z0 - 0.28), (-4.0, 1.3, z0 - 0.28)], 0.018, 10))
    nodes.append(f'[node name="HatchFlood" type="SpotLight3D" parent="Fittings"]\ntransform = {transform((0, 0, -1), unit((-0.75, 0.66, 0)), unit((0.66, 0.75, 0)), (-4.15, 1.6, 0.5))}\n'
                 'light_color = Color(0.92, 0.96, 1, 1)\nlight_energy = 2.5\nspot_range = 7.0\nspot_angle = 48.0\n')


def tail():
    cy = TAIL
    halo(0, cy, 2.0, 9.25, 10.95, 0.17)
    for d in (90, 270, 40, 140, -8, 188):       # struts from hull to ring
        t = math.radians(d)
        rows = []
        for r, c in ((1.2, 1.1), (1.45, 0.95), (1.98, 0.8)):
            rows.append([(r * math.cos(t) - s * w * math.sin(t), cy + r * math.sin(t) + s * w * math.cos(t), 10.0 + u * c / 2) for u, s, w in
                         ((-1, 0, 0), (-0.5, 1, 0.055), (0.4, 1, 0.045), (1, 0, 0), (0.4, -1, 0.045), (-0.5, -1, 0.055))])
        add("ext", "white", solid(rows))
    for d, tip in ((40, 0.25), (140, -0.25), (-8, 0.18), (188, -0.18)):
        petal(0, cy, d, 2.04, 3.15, 10.0, 1.55, 0.55, tip)
    for d in (40, 140, -8, 188):                # hinge knuckles at the petals' roots
        t = math.radians(d)
        for z in (9.75, 10.3):
            add("ext", "metal", tube([(r * math.cos(t), cy + r * math.sin(t), z) for r in (2.02, 2.24)], 0.075, 12))
    # Thrust plate and the two drives
    add("ext", "dark", cyl(0, cy, 10.6, 1.28, 0.04, n=40))
    for r in (1.24, 1.0):
        add("ext", "trim", ring(0, cy, 10.62, r, 0.05, 0.05, 40))
    for s in (-1, 1):
        nozzle(s * 0.64, cy, 10.45, 0.52, 1.0)
        add("ext", "trim", cyl(s * 0.64, cy, 10.66, 0.42, 0.12, n=28))
        for k in range(3):
            a = math.radians(90 + 120 * k)
            add("ext", "metal", tube([(s * 0.64 + 0.5 * math.cos(a), cy + 0.5 * math.sin(a), 10.6), (s * 0.64 + 0.46 * math.cos(a), cy + 0.46 * math.sin(a), 11.0)], 0.028, 8))
    for y in (-0.32, 0.36):
        add("ext", "foil", tube([(-0.95, cy + y * 2.2, 10.6), (-0.5, cy + y * 2.45, 10.76), (0.5, cy + y * 2.45, 10.76), (0.95, cy + y * 2.2, 10.6)], 0.045, 10))
    for s in (-1, 1):       # decoy tubes in the hull's shoulder
        for k in range(4):
            hull.place("ext", "dark", cyl(-0.18 + 0.12 * k, 0.01, 0, 0.045, 0.05, "y", 12), 8.0, -32 if s > 0 else 212)


def rooms():
    # Decks and ceilings
    wall("FloorCockpit", (-1.75, DECK - 0.1, -8.45), (1.75, DECK, -5.4), "floor")
    wall("FloorTreatment", (-3.0, DECK - 0.1, -5.4), (3.0, DECK, -1.25), "floor")
    wall("FloorReceiving", (-1.05, DECK - 0.1, -1.25), (3.0, DECK, 2.75), "floor")
    wall("FloorAirlock", (-3.9, DECK - 0.1, -1.0), (-1.05, DECK, 2.0), "floor")
    wall("FloorEngineering", (-2.3, DECK - 0.1, 2.75), (2.3, DECK, 5.5), "floor")
    solid_box("CeilingCockpit", (-1.75, LOW, -8.45), (1.75, LOW + 0.1, -5.4))
    wall("CeilingTreatment", (-3.0, CEIL, -5.4), (3.0, CEIL + 0.1, -1.25))
    wall("CeilingReceiving", (-1.05, CEIL, -1.25), (3.0, CEIL + 0.1, 2.75))
    wall("CeilingAirlock", (-3.9, LOW, -1.0), (-1.05, LOW + 0.1, 2.0))
    wall("CeilingEngineering", (-2.3, ENG, 2.75), (2.3, ENG + 0.1, 5.5))
    # Cockpit: unseen walls; the skin's lining is what you look at
    for s in (-1, 1):
        solid_box("CockpitSide", (s * 1.6, DECK, -8.45), (s * 1.75, LOW, -5.4))
    solid_box("CockpitFront", (-1.75, DECK, -8.45), (1.75, LOW, -8.3))
    # Bulkheads: cockpit | treatment (door 0.9), treatment | receiving (1.4), receiving | airlock (1.4), receiving | engineering (0.9)
    for z, facing in ((-5.5, -1), (-5.3, 1)):
        for x0, x1, y0, y1 in ((-4, -0.45, -2, 3), (0.45, 4, -2, 3), (-0.45, 0.45, 1.5, 3)):
            hull.bulkhead("structure", "panel", z, 0.09, x0, x1, y0, y1, facing)
    for x0, x1, y0 in ((-3.0, -0.45, DECK), (0.45, 3.0, DECK), (-0.45, 0.45, 1.5)):
        solid_box("BulkheadCockpit", (x0, y0, -5.5), (x1, CEIL, -5.3))
    wall("BulkheadTreatmentL", (-3.0, DECK, -1.3), (-0.4, CEIL, -1.2))
    wall("BulkheadTreatmentR", (1.0, DECK, -1.3), (3.0, CEIL, -1.2))
    wall("BulkheadTreatmentTop", (-0.4, 1.5, -1.3), (1.0, CEIL, -1.2))
    wall("BulkheadAirlockFwd", (-1.1, DECK, -1.25), (-1.0, CEIL, -0.2))
    wall("BulkheadAirlockAft", (-1.1, DECK, 1.2), (-1.0, CEIL, 2.75))
    wall("BulkheadAirlockTop", (-1.1, 1.5, -0.2), (-1.0, CEIL, 1.2))
    wall("BulkheadEngL", (-2.3, DECK, 2.7), (0.45, CEIL, 2.8))
    wall("BulkheadEngR", (1.35, DECK, 2.7), (3.0, CEIL, 2.8))
    wall("BulkheadEngTop", (0.45, 1.5, 2.7), (1.35, CEIL, 2.8))
    # Outer walls
    wall("TreatmentWallPort", (-3.0, DECK, -5.3), (-2.9, CEIL, -1.3))
    wall("TreatmentWallStbd", (2.9, DECK, -5.3), (3.0, CEIL, -1.3))
    wall("ReceivingWallStbd", (2.9, DECK, -1.2), (3.0, CEIL, 2.7))
    wall("AirlockFwd", (-3.9, DECK, -1.0), (-1.1, LOW, -0.9))
    wall("AirlockAft", (-3.9, DECK, 1.9), (-1.1, LOW, 2.0))
    wall("AirlockOuterFwd", (-3.9, DECK, -0.9), (-3.8, LOW, -0.3))
    wall("AirlockOuterAft", (-3.9, DECK, 1.3), (-3.8, LOW, 1.9))
    wall("AirlockOuterTop", (-3.9, 1.5, -0.3), (-3.8, LOW, 1.3))
    wall("EngWallPort", (-2.3, DECK, 2.8), (-2.2, ENG, 5.5))
    wall("EngWallStbd", (2.2, DECK, 2.8), (2.3, ENG, 5.5))
    wall("EngAft", (-2.3, DECK, 5.4), (2.3, ENG, 5.5))
    # Room edges, skirtings, a green line at hand height, door surrounds
    for x, z0, z1, c in ((-2.9, -5.3, -1.3, CEIL), (2.9, -5.3, -1.3, CEIL), (2.9, -1.2, 2.7, CEIL), (-1.0, -1.2, 2.7, CEIL), (-2.2, 2.8, 5.4, ENG), (2.2, 2.8, 5.4, ENG)):
        cove(x, z0, z1, c)
        s = 1 if x > 0 else -1
        gaps = ((z0, -0.32), (1.32, z1)) if x == -1.0 else ((z0, z1),)
        for a, b in gaps:
            block("sage", (x - s * 0.03, DECK, a), (x + s * 0.02, DECK + 0.12, b), 0.012)
            block("green", (x - s * 0.006, 0.42, a), (x + s * 0.01, 0.50, b), 0.002)
            block("yellow", (x - s * 0.006, 0.515, a), (x + s * 0.01, 0.525, b), 0.001)
    door_frame("z", -5.4, 0, 0.9, 1.5, 0.24)
    door_frame("z", -1.25, 0.3, 1.4, 1.5)
    door_frame("x", -1.05, 0.5, 1.4, 1.5)
    door_frame("z", 2.75, 0.9, 0.9, 1.5)


def cockpit():
    # Glare shield and instrument coaming, lofted across the brow
    def coaming(x):
        k = abs(x) / 1.9
        return 0.50 - 0.10 * k * k, -7.84 + 0.28 * k * k
    xs = [-1.9 + 3.8 * i / 16 for i in range(17)]
    add("int", "trim", solid([[(x, DECK, coaming(x)[1] - 0.18), (x, 0.18, coaming(x)[1] - 0.10), (x, coaming(x)[0] - 0.05, coaming(x)[1] - 0.02), (x, coaming(x)[0], coaming(x)[1] - 0.04),
                               (x, coaming(x)[0] + 0.02, coaming(x)[1] - 0.25), (x * 0.78, coaming(x)[0] - 0.10, -9.3), (x * 0.9, DECK, -8.6)] for x in xs]))
    add("int", "pad", tube([(x, coaming(x)[0] - 0.015, coaming(x)[1] - 0.02) for x in xs], 0.032, 8))
    add("int", "yellow", tube([(x, coaming(x)[0] - 0.075, coaming(x)[1] - 0.005) for x in xs], 0.007, 6))
    solid_box("Dash", (-1.6, DECK, -8.3), (1.6, 0.45, -7.9))
    for x in (-1.22, -0.78, -0.34, 0.34, 0.78, 1.22):       # arms behind the displays
        add("int", "trim", tube([(x, 0.45, -8.12), (x, 0.66, -8.12)], 0.03, 10))
    # Fascia below the coaming: breaker strips, rotary knobs, vents, a lit edge; pedal wells either side
    for s in (-1, 1):
        for i in range(12):
            x = s * (0.30 + i * 0.105)
            z = coaming(x)[1] - 0.085
            add("int", "steel" if i % 3 else "yellow", cyl(x, 0.245, z + 0.012, 0.016, 0.03, "z", 12))
            add("int", "dark", box(x, 0.16, z - 0.012, 0.06, 0.05, 0.03, 0.006))
            add("int", "trace" if i % 4 else "trace2", box(x, 0.295, z + 0.012, 0.03, 0.007, 0.004, 0.001))
        for i in range(6):
            add("int", "smooth", box(s * 0.8, 0.06 - i * 0.045, -7.985, 0.9, 0.018, 0.05, 0.005))
        add("int", "smooth", box(s * 0.8, -0.30, -8.0, 1.0, 0.12, 0.08, 0.02))
        add("int", "strip", box(s * 0.8, -0.245, -7.965, 0.8, 0.008, 0.02, 0.002))
    # Centre pedestal: throttle quadrant, keys, an amber-guarded rescue panel
    add("int", "smooth", solid([[(-0.17, DECK, z), (0.17, DECK, z), (0.17, y - 0.03, z), (0.14, y, z), (-0.14, y, z), (-0.17, y - 0.03, z)] for z, y in ((-6.75, 0.02), (-7.3, 0.12), (-7.9, 0.30))]))
    solid_box("Pedestal", (-0.17, DECK, -7.9), (0.17, 0.10, -6.75))
    for i in range(5):
        for j in range(4):
            add("int", "dark", box(-0.09 + 0.045 * i, 0.055 + 0.0182 * j, -6.92 - 0.1 * j, 0.036, 0.025, 0.07, 0.006))
    for x in (-0.05, 0.05):
        add("int", "steel", tube([(x, 0.13, -7.45), (x, 0.27, -7.40)], 0.010, 8))
        add("int", "yellow", box(x, 0.285, -7.395, 0.06, 0.035, 0.05, 0.012))
    for s in (-1, 1):
        # Side ledges under the glass, meeting the lining; stowage below, switches on top
        rows = []
        for k in range(9):
            z = -8.6 + 3.05 * k / 8
            w = hull.at(z)[0] * 0.985 - 0.09
            rows.append([(1.42, DECK, z), (w * 0.93, DECK, z), (w, 0.10, z), (w, 0.16, z), (1.46, 0.16, z), (1.42, 0.12, z)])
        add("int", "smooth", solid(rows) if s > 0 else flip_x(solid(rows)))
        solid_box("SideLedge", (s * 1.42, DECK, -7.9), (s * 1.6, 0.16, -5.5))
        block("trim", (s * 1.50, 0.155, -7.45), (s * 1.95, 0.175, -6.45), 0.006)
        for i in range(4):
            for j in range(9):
                block("dark" if (i + j) % 7 else "yellow", (s * (1.56 + i * 0.09) - 0.03, 0.17, -7.38 + j * 0.1), (s * (1.56 + i * 0.09) + 0.03, 0.19, -7.32 + j * 0.1), 0.004)
        add("int", "steel", tube([(s * 1.60, 0.17, -6.3), (s * 1.60, 0.24, -6.27), (s * 1.60, 0.24, -5.83), (s * 1.60, 0.17, -5.8)], 0.012, 8))
        # Controls where the seated hands rest
        for x, grip in ((s * 0.8 - 0.36, "yellow"), (s * 0.8 + 0.36, "rubber")):
            add("int", "trim", box(x, 0.17, -7.14, 0.10, 0.05, 0.16, 0.015))
            add("int", "steel", tube([(x, 0.18, -7.16), (x, 0.28, -7.18)], 0.012, 8))
            add("int", grip, box(x, 0.33, -7.185, 0.045, 0.12, 0.055, 0.02))
        seat(s * 0.8, 0.17, -6.85)
    # Overhead: between the glass's last arch and the bulkhead
    block("trim", (-0.75, 1.72, -6.55), (0.75, 1.80, -5.85), 0.03)
    for i in range(12):
        for j in range(3):
            block("dark" if (i * 2 + j) % 9 else "yellow", (-0.66 + i * 0.115, 1.705, -6.44 + j * 0.17), (-0.60 + i * 0.115, 1.725, -6.36 + j * 0.17), 0.006)
    block("strip", (-0.7, 1.75, -5.80), (0.7, 1.77, -5.74), 0.004)
    # Lockers on the aft bulkhead beside the door
    for s in (-1, 1):
        block("smooth", (s * 0.75, DECK, -5.86), (s * 1.42, 1.25, -5.5), 0.03)
        solid_box("CockpitLocker", (s * 0.75, DECK, -5.86), (s * 1.42, 1.25, -5.5))
        for y in (-0.42, 0.14, 0.70):
            block("panel", (s * 0.78, y, -5.88), (s * 1.39, y + 0.52, -5.85), 0.008)
            block("steel", (s * 0.85, y + 0.44, -5.90), (s * 1.02, y + 0.455, -5.875), 0.004)


def treatment():
    # Port: two stacked berths on a gantry, each with its own monitor, lamp and gas outlets
    x0, x1, z0, z1 = -2.88, -2.08, -5.0, -2.85
    for y in (0.0, 1.0):
        berth(x0 + 0.06, x1, y, z0, z1, -1)
        solid_box("Berth", (x0, y - 0.10, z0), (x1, y + 0.12, z1))
    for z in (z0 - 0.04, z1 + 0.04):
        block("smooth", (x0, DECK, z - 0.03), (x1 + 0.02, 1.56, z + 0.03), 0.02)
        solid_box("BerthEnd", (x0, DECK, z - 0.03), (x1 + 0.02, 1.56, z + 0.03))
    for i in range(3):      # drawers under the lower berth
        a = z0 + i * (z1 - z0) / 3
        block("smooth", (-2.8, DECK + 0.03, a + 0.01), (x1 - 0.02, -0.13, a + 0.70), 0.012)
        block("steel", (x1 - 0.025, -0.23, a + 0.27), (x1 + 0.005, -0.215, a + 0.44), 0.005)
    solid_box("BerthDrawers", (-2.9, DECK, z0), (x1 - 0.02, -0.1, z1))
    for y in (0.0, 1.0):
        block("sage", (-2.9, y + 0.30, z0 + 0.08), (-2.86, y + 0.56, z1 - 0.1), 0.008)      # headwall rail
        monitor(-2.80, y + 0.44, z0 + 0.62, 0.34, 0.22, math.pi / 2, 3)
        for k in range(4):
            add("int", "yellow" if k == 0 else "steel" if k < 3 else "green", cyl(-2.845, y + 0.43, z0 + 1.05 + k * 0.13, 0.026, 0.04, "x", 12))
            add("int", "rubber", tube([(-2.83, y + 0.42, z0 + 1.05 + k * 0.13), (-2.80, y + 0.30, z0 + 1.03 + k * 0.12), (-2.80, y + 0.17, z0 + 0.9 + k * 0.05)], 0.007, 6))
        block("strip", (-2.86, y + 0.585, z0 + 0.2), (-2.82, y + 0.61, z1 - 0.2), 0.004)
    # Starboard: the trauma table, free on both sides, under a double surgical lamp
    tx0, tx1, tz0, tz1 = 1.05, 1.75, -4.75, -2.65
    berth(tx0, tx1, 0.34, tz0, tz1, 1)
    add("int", "steel", solid([[(1.4 + px * k, y, -3.7 + pz * k) for px, pz in ((0.24, 0.5), (0.16, 0.6), (-0.16, 0.6), (-0.24, 0.5), (-0.24, -0.5), (-0.16, -0.6), (0.16, -0.6), (0.24, -0.5))] for y, k in ((DECK, 1.0), (DECK + 0.06, 1.0), (DECK + 0.12, 0.62), (0.16, 0.55), (0.25, 0.85))]))
    solid_box("TraumaTable", (tx0, 0.0, tz0), (tx1, 0.46, tz1))
    solid_box("TraumaTableFoot", (1.18, DECK, -4.3), (1.62, 0.0, -3.1))
    block("steel", (1.22, CEIL - 0.05, -4.9), (1.30, CEIL, -2.3), 0.01)
    block("steel", (1.50, CEIL - 0.05, -4.9), (1.58, CEIL, -2.3), 0.01)
    for zc, r, tilt in ((-4.15, 0.27, 0.10), (-3.25, 0.22, -0.10)):
        add("int", "smooth", tube([(1.4, CEIL - 0.03, zc), (1.4, CEIL - 0.13, zc)], 0.055, 14) + tube([(1.4, CEIL - 0.12, zc), (1.4 + tilt * 2, CEIL - 0.16, zc)], 0.03, 10))
        c = 1.4 + tilt * 2
        add("int", "smooth", cyl(c, CEIL - 0.215, zc, r, 0.07, "y", 32, r * 0.7))
        add("int", "sage", cyl(c, CEIL - 0.252, zc, r * 0.98, 0.012, "y", 32))
        for k in range(7):
            a = math.tau * k / 6
            q = 0 if k == 6 else r * 0.62
            add("int", "lamp", cyl(c + q * math.cos(a), CEIL - 0.262, zc + q * math.sin(a), r * 0.2, 0.012, "y", 14))
    # Starboard wall: supply cabinets with glass fronts over a worktop
    solid_box("Worktop", (2.38, DECK, -5.2), (2.9, 0.42, -1.4))
    lockers(2.42, -5.2, -1.4, DECK + 0.08, 0.36, 2.9, 7, 2, s=-1)
    block("dark", (2.48, DECK, -5.2), (2.9, DECK + 0.08, -1.4), 0.004)
    block("sage", (2.36, 0.36, -5.24), (2.9, 0.42, -1.36), 0.018)
    solid_box("WallCabinet", (2.58, 0.98, -5.2), (2.9, 1.5, -1.4))
    block("smooth", (2.60, 0.96, -5.2), (2.9, 0.99, -1.4), 0.008)
    block("smooth", (2.60, 1.24, -5.2), (2.88, 1.255, -1.4), 0.004)
    block("smooth", (2.60, 1.50, -5.2), (2.9, 1.53, -1.4), 0.008)
    for k in range(6):
        z = -5.2 + k * 0.76
        block("smooth", (2.60, 0.98, z - 0.012), (2.9, 1.51, z + 0.012), 0.004)
    for k in range(5):
        z = -5.2 + k * 0.76
        block("clear", (2.592, 1.0, z + 0.02), (2.598, 1.49, z + 0.74), 0.001)
        block("steel", (2.575, 1.2, z + 0.66), (2.592, 1.32, z + 0.675), 0.004)
        for row in (0.99, 1.255):
            for i in range(5):      # supplies: bottles, boxes, rolled dressings
                a = z + 0.11 + i * 0.13
                kind = (k * 3 + i + (row > 1.1) * 2) % 4
                if kind == 0:
                    add("int", "sheet", cyl(2.74, row + 0.075, a, 0.045, 0.15, "y", 12))
                    add("int", "yellow", cyl(2.74, row + 0.165, a, 0.022, 0.03, "y", 10))
                elif kind == 1:
                    block("sage", (2.65, row + 0.002, a - 0.05), (2.85, row + 0.17, a + 0.05), 0.006)
                elif kind == 2:
                    add("int", "sheet", cyl(2.74, row + 0.045, a, 0.045, 0.2, "x", 14) + cyl(2.74, row + 0.13, a, 0.04, 0.2, "x", 14))
                else:
                    block("green", (2.66, row + 0.002, a - 0.045), (2.84, row + 0.12, a + 0.045), 0.006)
    block("strip", (2.62, 0.945, -5.1), (2.66, 0.962, -1.5), 0.004)       # worktop light
    monitor(2.74, 0.68, -4.3, 0.5, 0.32, -math.pi / 2, 5)
    monitor(2.74, 0.68, -3.62, 0.5, 0.32, -math.pi / 2, 4)
    # On the worktop: analyser, infusion pumps, sink
    add("int", "smooth", box(2.68, 0.53, -2.75, 0.34, 0.22, 0.42, 0.04))
    block("display", (2.505, 0.52, -2.90), (2.515, 0.60, -2.66), 0.002)
    for k in range(3):
        block("smooth", (2.62, 0.43 + k * 0.12, -2.35), (2.82, 0.54 + k * 0.12, -2.10), 0.015)
        block("trace" if k else "trace2", (2.612, 0.47 + k * 0.12, -2.31), (2.622, 0.51 + k * 0.12, -2.21), 0.001)
    block("steel", (2.46, 0.415, -1.92), (2.82, 0.428, -1.48), 0.006)
    block("dark", (2.50, 0.42, -1.88), (2.78, 0.431, -1.52), 0.004)
    add("int", "steel", tube([(2.80, 0.42, -1.7), (2.80, 0.66, -1.7), (2.74, 0.70, -1.7), (2.64, 0.68, -1.7), (2.63, 0.62, -1.7)], 0.013, 8))
    # Drip stand at the table's head, waste bins, port-aft instrument bench with a stool
    for z in (-4.95,):
        add("int", "steel", tube([(1.95, DECK + 0.05, z), (1.95, 1.45, z)], 0.012, 8) + tube([(1.83, 1.42, z), (1.95, 1.45, z), (2.07, 1.42, z)], 0.007, 6))
        for k in range(5):
            a = math.tau * k / 5
            add("int", "steel", tube([(1.95, DECK + 0.07, z), (1.95 + 0.2 * math.cos(a), DECK + 0.04, z + 0.2 * math.sin(a))], 0.011, 6))
        for x in (1.84, 2.06):
            add("int", "clear", box(x, 1.28, z, 0.11, 0.2, 0.04, 0.018))
        add("int", "smooth", box(1.95, 0.75, z, 0.13, 0.2, 0.1, 0.02))
        add("int", "clear", tube([(1.84, 1.18, z), (1.85, 0.9, z), (1.92, 0.85, z)], 0.005, 6))
    solid_box("Bench", (-2.9, DECK, -2.70), (-2.3, 0.42, -1.4))
    lockers(-2.34, -2.70, -1.4, DECK + 0.08, 0.36, -2.9, 2, 3, s=1)
    block("sage", (-2.9, 0.36, -2.72), (-2.28, 0.42, -1.38), 0.018)
    monitor(-2.80, 0.98, -2.05, 0.72, 0.42, math.pi / 2, 5)
    add("int", "smooth", box(-2.62, 0.52, -2.45, 0.30, 0.2, 0.26, 0.04) + cyl(-2.6, 0.50, -1.65, 0.11, 0.16, "y", 24, 0.09))
    add("int", "steel", cyl(-2.6, 0.585, -1.65, 0.09, 0.012, "y", 24))
    # On the bulkheads: a trauma case and glove boxes forward; a spine board, splints and a folded stool aft
    block("green", (0.72, 0.62, -5.3), (1.30, 1.22, -5.13), 0.03)
    block("yellow", (0.72, 0.89, -5.135), (1.30, 0.93, -5.125), 0.003)
    for x in (0.85, 1.17):
        block("steel", (x - 0.04, 0.84, -5.135), (x + 0.04, 0.98, -5.115), 0.008)
    for k in range(3):
        block("sheet" if k % 2 else "sage", (1.45, 0.66 + 0.19 * k, -5.3), (1.72, 0.82 + 0.19 * k, -5.19), 0.012)
        block("dark", (1.52, 0.72 + 0.19 * k, -5.195), (1.65, 0.76 + 0.19 * k, -5.186), 0.003)
    add("int", "yellow", solid([[(-1.35 + px, DECK + 0.22 + py, z) for px, py in ((0.20, 0.08), (0.23, 0.35), (0.23, 1.25), (0.13, 1.72), (-0.13, 1.72), (-0.23, 1.25), (-0.23, 0.35), (-0.20, 0.08))] for z in (-1.31, -1.355)]))
    for y in (0.15, 0.55, 0.95):
        for x in (-1.52, -1.18):
            block("dark", (x - 0.02, y - 0.07, -1.36), (x + 0.02, y + 0.07, -1.35), 0.002)
    for y in (0.05, 1.05):
        block("steel", (-1.63, y, -1.375), (-1.07, y + 0.035, -1.30), 0.006)
    for k in range(3):
        block("sheet" if k == 1 else "sage", (-0.93 + 0.1 * k, 0.25, -1.345), (-0.86 + 0.1 * k, 1.05 - 0.1 * k, -1.30), 0.01)
    for a, b in ((-2.9, -0.58), (0.58, 2.35)):      # the hand-height line carries on round the bulkheads
        block("green", (a, 0.42, -5.305), (b, 0.50, -5.294), 0.002)
        block("yellow", (a, 0.515, -5.305), (b, 0.525, -5.294), 0.001)
    for a, b in ((-2.3, -0.52), (1.12, 2.36)):
        block("green", (a, 0.42, -1.306), (b, 0.50, -1.29), 0.002)
        block("yellow", (a, 0.515, -1.306), (b, 0.525, -1.29), 0.001)
    # Ceiling: grab rail and light panels; floor marks round the table
    add("int", "yellow", tube([(-0.55, CEIL - 0.02, -4.9), (-0.55, CEIL - 0.09, -4.85), (-0.55, CEIL - 0.09, -1.85), (-0.55, CEIL - 0.02, -1.8)], 0.014, 8))
    for z in (-4.35, -2.4):
        ceiling_light(-1.35, z, 0.55, 1.3, CEIL)
        ceiling_light(0.35, z, 0.55, 1.3, CEIL)
    for lo, hi in (((0.75, DECK, -4.95), (0.79, DECK + 0.002, -2.45)), ((2.01, DECK, -4.95), (2.05, DECK + 0.002, -2.45)), ((0.75, DECK, -2.49), (2.05, DECK + 0.002, -2.45))):
        block("green", lo, hi, 0.0005)


def receiving():
    # A folding gurney parked along the starboard wall, legs on castors
    gx0, gx1, z0, z1 = 2.10, 2.72, -0.95, 1.05
    berth(gx0, gx1, 0.16, z0, z1, 1)
    for z in (z0 + 0.3, z1 - 0.3):
        for x in (gx0 + 0.08, gx1 - 0.08):
            add("int", "steel", tube([(x, 0.07, z), (x, DECK + 0.13, z + (0.12 if z < 0 else -0.12))], 0.017, 8))
            add("int", "rubber", cyl(x, DECK + 0.065, z + (0.12 if z < 0 else -0.12), 0.065, 0.035, "x", 16))
    add("int", "yellow", tube([(gx0 + 0.05, 0.12, z1), (gx0 + 0.05, 0.3, z1 + 0.12), (gx1 - 0.05, 0.3, z1 + 0.12), (gx1 - 0.05, 0.12, z1)], 0.016, 8))
    solid_box("Gurney", (gx0, DECK, z0), (gx1, 0.30, z1))
    # Over it: monitor, oxygen bottles; aft of it: suit and trauma-kit lockers
    monitor(2.86, 1.02, -0.45, 0.56, 0.34, -math.pi / 2, 4)
    block("sage", (2.86, 0.66, -0.95), (2.9, 0.76, 1.0), 0.008)
    for k in range(4):
        z = 0.12 + 0.2 * k
        add("int", "green", cyl(2.80, 1.02, z, 0.072, 0.40, "y", 18))
        add("int", "smooth", cyl(2.80, 1.255, z, 0.06, 0.07, "y", 18, 0.035))
        add("int", "steel", cyl(2.80, 1.31, z, 0.022, 0.05, "y", 10))
    for y in (0.90, 1.14):
        block("steel", (2.715, y, 0.02), (2.9, y + 0.03, 0.84), 0.006)
    solid_box("Lockers", (2.3, DECK, 1.35), (2.9, CEIL - 0.3, 2.7))
    lockers(2.32, 1.35, 2.68, DECK + 0.06, CEIL - 0.34, 2.9, 2, 1, s=-1)
    lockers(-0.62, 1.55, 2.68, DECK + 0.06, 1.35, -1.0, 2, 2, s=1)
    solid_box("KitLockers", (-1.0, DECK, 1.55), (-0.60, 1.4, 2.7))
    add("int", "trim", box(-0.93, 0.44, -1.05, 0.1, 0.05, 0.2, 0.01))      # extinguisher bracket
    # Stretcher path on the deck, from hatch to table; ceiling lights
    for x0, x1, z in ((-0.95, 0.9, -0.02), (-0.95, 0.9, 1.0)):
        block("yellow", (x0, DECK, z), (x1, DECK + 0.002, z + 0.03), 0.0005)
    ceiling_light(0.95, -0.35, 1.1, 0.5, CEIL)
    ceiling_light(0.95, 1.5, 1.1, 0.5, CEIL)


def airlock():
    # Fold-down bench, hose reels, warning lamps, tread and guide rails for a stretcher
    block("pad", (-3.0, -0.08, -0.88), (-1.45, 0.0, -0.52), 0.03)
    block("smooth", (-3.02, -0.14, -0.9), (-1.43, -0.08, -0.5), 0.02)
    solid_box("AirlockBench", (-3.02, DECK, -0.9), (-1.43, 0.0, -0.52))
    for x in (-2.9, -1.55):
        add("int", "steel", tube([(x, -0.12, -0.55), (x, DECK + 0.02, -0.85)], 0.016, 8))
    for y in (0.35, 1.05):
        add("int", "yellow", tube([(-3.35, y, 1.89), (-3.35, y, 1.82), (-1.4, y, 1.82), (-1.4, y, 1.89)], 0.016, 8))
    for x in (-2.9, -2.35):
        add("int", "smooth", cyl(x, 0.70, 1.84, 0.17, 0.1, "z", 28))
        add("int", "green", cyl(x, 0.70, 1.79, 0.09, 0.02, "z", 20))
        add("int", "rubber", ring(x, 0.70, 1.80, 0.155, 0.06, 0.03, 24))
    for z in (-0.12, 1.10):
        block("steel", (-3.75, DECK, z), (-1.15, DECK + 0.012, z + 0.03), 0.003)
    block("yellow", (-3.8, DECK, -0.3), (-3.66, DECK + 0.004, 1.3), 0.001)
    ceiling_light(-2.45, 0.5, 1.6, 0.5, LOW)
    for x in (-3.4, -1.5):
        block("beacon", (x - 0.12, LOW - 0.03, -0.62), (x + 0.12, LOW, -0.55), 0.008)
    for s0, s1 in ((-3.8, -1.1),):
        for z, k in ((-0.9, 1), (1.9, -1)):
            block("sage", (s0, DECK, z), (s1, DECK + 0.12, z + k * 0.025), 0.01)
            block("green", (s0, 0.60, z), (s1, 0.68, z + k * 0.006), 0.002)


def engineering():
    # Aft: the reactor's inspection door between its coolant risers
    add("int", "trim", cyl(0, 0.55, 5.37, 0.62, 0.07, "z", 40))
    add("int", "smooth", cyl(0, 0.55, 5.33, 0.55, 0.05, "z", 40))
    add("int", "steel", ring(0, 0.55, 5.27, 0.22, 0.03, 0.028, 28) + cyl(0, 0.55, 5.29, 0.05, 0.08) + box(0, 0.55, 5.27, 0.42, 0.025, 0.02, 0.006) + box(0, 0.55, 5.27, 0.025, 0.42, 0.02, 0.006))
    for k in range(12):
        a = math.tau * k / 12
        add("int", "steel", cyl(0.585 * math.cos(a), 0.55 + 0.585 * math.sin(a), 5.325, 0.022, 0.03, n=6))
    solid_box("ReactorDoor", (-0.62, DECK, 5.25), (0.62, 1.2, 5.4))
    for s in (-1, 1):
        for x, r, m in ((0.78, 0.055, "foil"), (0.95, 0.04, "steel"), (1.08, 0.04, "steel"), (1.22, 0.055, "foil")):
            add("int", m, tube([(s * x, DECK, 5.30), (s * x, 1.15, 5.30), (s * (x + 0.06), 1.45, 5.22), (s * (x + 0.06), 1.55, 5.0), (s * (x + 0.06), 1.55, 2.85)], r, 10))
            add("int", "sage", cyl(s * x, 0.35, 5.30, r + 0.016, 0.06, "y", 14) + cyl(s * x, 0.95, 5.30, r + 0.016, 0.06, "y", 14))
        for z in (3.3, 4.2, 5.0):
            block("trim", (s * 0.76, 1.60, z), (s * 1.36, ENG, z + 0.05), 0.008)
    # Port: life support, two scrubber drums and a fan housing; starboard: breaker cabinets
    solid_box("LifeSupport", (-2.2, DECK, 3.35), (-1.55, 1.05, 5.0))
    block("smooth", (-2.2, DECK, 3.35), (-1.60, -0.05, 5.0), 0.03)
    for z in (3.72, 4.62):
        add("int", "green", cyl(-1.90, 0.38, z, 0.26, 0.80, "y", 28))
        for y in (0.08, 0.68):
            add("int", "steel", cyl(-1.90, y, z, 0.27, 0.035, "y", 28))
        add("int", "smooth", cyl(-1.90, 0.83, z, 0.26, 0.1, "y", 28, 0.17))
        add("int", "steel", tube([(-1.90, 0.88, z), (-1.90, 1.08, z), (-1.98, 1.22, z), (-2.15, 1.24, z)], 0.045, 10))
        add("int", "yellow", cyl(-1.63, 0.42, z, 0.045, 0.02, "x", 16))
    for i in range(8):
        block("dark", (-1.605, -0.42 + i * 0.04, 3.9), (-1.595, -0.40 + i * 0.04, 4.45), 0.002)
    solid_box("Breakers", (1.72, DECK, 3.1), (2.2, 1.35, 5.0))
    lockers(1.74, 3.1, 5.0, DECK + 0.05, 1.3, 2.2, 3, 2, s=-1)
    for k in range(3):
        for i in range(6):
            block("trace" if (i * 5 + k) % 7 else "trace2", (1.714, 0.70, 3.2 + k * 0.634 + i * 0.06), (1.722, 0.715, 3.225 + k * 0.634 + i * 0.06), 0.001)
    ceiling_light(0, 3.7, 0.9, 0.5, ENG)
    ceiling_light(0, 4.8, 0.9, 0.4, ENG)


def stations():
    y90 = math.pi / 2
    for n, s, role, prompt in (("PilotSeat", -1, 0, "Sit in pilot seat"), ("MedicSeat", 1, 1, "Sit in the medic's seat")):
        script_node(n, "Gameplay/Interaction/PilotSeat.cs", (s * 0.8, 0.25, -6.9), {"EyeOffset": "Vector3(0, 0.85, 0.12)", "ExitOffset": f"Vector3({-s * 0.75}, -0.75, 0.85)", "Role": role, "Prompt": f'"{prompt}"'})
    mfd = "Presentation/Cockpit/CockpitMfd.cs"
    for n, x, yaw, page in (("MfdPilotRadar", -1.22, 0.3, 1), ("MfdPilotSystems", -0.78, 0.0, 0), ("MfdPilotNav", -0.34, -0.25, 3),
                            ("MfdMedicPower", 0.34, 0.25, 4), ("MfdMedicDamage", 0.78, 0.0, 2), ("MfdMedicRadar", 1.22, -0.3, 1)):
        script_node(n, mfd, (x, 0.66, -8.06 + 0.10 * abs(yaw)), {"Page": page, "SizeM": "Vector2(0.38, 0.29)"}, rot=(-0.28, yaw, 0))
    script_node("MfdEngineering", mfd, (-0.9, 1.12, 2.835), {"Page": 0, "SizeM": "Vector2(0.42, 0.32)"})
    script_node("MasterCaution", "Presentation/Cockpit/MasterCaution.cs", (0, 0.56, -7.95), {}, rot=(-0.3, 0, 0))
    script_node("CanopyHud", "Presentation/Diegetic/CanopyHud.cs", (-0.8, 0.98, -7.75), {}, rot=(0.1, 0, 0))
    script_node("FleetConsole", "Gameplay/Interaction/FleetConsole.cs", (1.45, 0.34, -7.25), {"SizeM": "Vector2(0.3, 0.2)"}, rot=(-0.4, -0.9, 0), paths=())
    panel = "Gameplay/Interaction/RepairPanel.cs"
    for n, pos, yaw, title, slots in (
            ("AvionicsPanel", (-1.25, 0.85, -5.27), 0, "Avionics access", ["sensors", "rcs"]),
            ("PropulsionPanel", (-1.5, 0.85, 2.835), 0, "Propulsion access", ["reactor", "main_engine_port", "main_engine_starboard", "long_range_drive"]),
            ("ThermalPanel", (1.75, 0.85, 2.835), 0, "Petal and shield access", ["radiator_port_upper", "radiator_port_lower", "radiator_starboard_upper", "radiator_starboard_lower", "shield"]),
            ("ServicesPanel", (-0.05, 0.85, 2.665), math.pi, "Services access", ["life_support", "cargo", "decoy_port", "decoy_starboard"])):
        script_node(n, panel, pos, {"Title": f'"{title}"', "Slots": "PackedStringArray(" + ", ".join(f'"{s}"' for s in slots) + ")"}, rot=(0, yaw, 0))
    script_node("CabinBreaches", "Gameplay/Ships/CabinBreaches.cs", (0, 0, 0), {})
    script_node("ExtinguisherStation", "Gameplay/Interaction/ExtinguisherStation.cs", (-0.86, 0.45, -1.05), {"Mesh": 'NodePath("../Fittings/Extinguisher")'}, paths=("Ship", "Mesh"))
    script_node("CabinFires", "Gameplay/Ships/CabinFires.cs", (0, 0, 0), {"Extinguisher": 'NodePath("../ExtinguisherStation")'}, paths=("Ship", "Extinguisher"))
    script_node("SuitLocker", "Gameplay/Interaction/SuitLocker.cs", (2.3, 0.6, 1.7), {}, paths=())
    script_node("CargoAccess", "Gameplay/Interaction/CargoAccess.cs", (0.9, -0.42, 1.9), {"Prompt": '"Medical stores hold"'})
    block("steel", (0.55, DECK, 1.55), (1.25, DECK + 0.008, 2.25), 0.003)
    block("trim", (0.80, DECK, 2.12), (1.0, DECK + 0.014, 2.17), 0.004)
    x, zc, h = HATCH["x"], 0.5, 0.5
    script_node("Airlock", "Gameplay/Interaction/Airlock.cs", (-3.74, 0.6, 1.55), {
        "OuterOffset": f"Vector3({x - 1.1}, 0.4, {zc})", "InnerStandPoint": f"Vector3(-2.4, {DECK}, {zc})", "AirlockId": '"stretcher_airlock"', "Prompt": '"Open the outer hatch"',
        "OpeningCenter": f"Vector3({x}, {h}, {zc})", "OpeningNormal": "Vector3(-1, 0, 0)", "OpeningSize": "Vector2(1.6, 2)"})
    block("trim", (-3.8, 0.45, 1.45), (-3.75, 0.75, 1.65), 0.01)
    block("yellow", (-3.755, 0.50, 1.52), (-3.70, 0.70, 1.56), 0.01)
    script_node("AirlockPanel", "Gameplay/Interaction/AirlockPanel.cs", (-1.8, 0.95, -0.875), {"AirlockId": '"stretcher_airlock"'})
    script_node("AirlockPanelInside", "Gameplay/Interaction/AirlockPanel.cs", (-0.97, 0.95, -0.55), {"AirlockId": '"stretcher_airlock"'}, rot=(0, y90, 0))
    door = "Gameplay/Interaction/Door.cs"
    for n, pos, rot, w, axis, did in (("CockpitDoor", (0, 0.49, -5.4), None, 0.96, 1, "cockpit_door"), ("TreatmentDoor", (0.3, 0.49, -1.25), None, 1.46, 1, "treatment_door"),
                                      ("AirlockInnerDoor", (-1.05, 0.49, 0.5), (0, y90, 0), 1.46, -1, "airlock_inner"), ("EngineeringDoor", (0.9, 0.49, 2.75), None, 0.96, 1, "engineering_door")):
        script_node(n, door, pos, {"Grid": 'NodePath("../Hull")', "Size": f"Vector3({w}, 1.98, 0.05)", "SlideAxis": f"Vector3({axis}, 0, 0)", "PressureDoorId": f'"{did}"'}, rot, ("Grid", "Ship"))
    for i, (n, pos, rng, e) in enumerate((("TreatmentLight", (-0.6, 1.45, -4.1), 5.2, 1.7), ("TreatmentLightAft", (0.6, 1.45, -2.2), 4.8, 1.5), ("ReceivingLight", (0.9, 1.45, 0.6), 5.0, 1.7),
                                          ("AirlockLight", (-2.45, 1.25, 0.5), 3.4, 1.2), ("EngineeringLight", (0, 1.3, 4.1), 4.4, 1.4), ("CockpitLight", (0, 1.4, -6.5), 4.0, 0.7))):
        cabin_light(n, pos, rng, e, first=i == 0)
    for z in DATA["cabin"]["zones"]:
        if z["id"] != "airlock":
            probe(z["id"].capitalize() + "Probe", z["min"], z["max"], 0.10 if z["id"] == "cockpit" else 0.32)


def markings():
    shell_label(hull, "COMFREY", -2.2, 34, 0.50)
    shell_label(hull, "COMFREY", -2.9, 146, 0.50)
    for v, d in ((-3.4, 24.5), (-2.9, 155.5)):
        shell_label(hull, "RAPID RESPONSE  RA-2", v + (1.2 if d < 90 else 0), d, 0.17)
    shell_label(hull, "CI-0217", 6.0, 24, 0.26, "0.86, 0.87, 0.84")
    shell_label(hull, "CI-0217", 6.0, 156, 0.26, "0.86, 0.87, 0.84")
    logo(hull, 2.3, 38, 1.25)
    logo(hull, 3.9, 142, 1.25)
    logo(hull, -5.5, 90, 1.3, top=(0, 0, -1))
    shell_label(hull, "PATIENT ACCESS\nKEEP CLEAR OF DOOR TRACK", 2.3, 162, 0.07, "0.86, 0.87, 0.84", 30)
    ink = "0.02, 0.12, 0.08"
    label("TREATMENT", (0.3, 1.70, -1.195), (1, 0, 0), (0, 1, 0), 0.09, ink, 15)
    label("COCKPIT", (0, 1.70, -5.295), (1, 0, 0), (0, 1, 0), 0.09, ink, 15)
    label("RECEIVING", (0.3, 1.70, -1.305), (-1, 0, 0), (0, 1, 0), 0.09, ink, 15)
    label("ENGINEERING", (0.9, 1.70, 2.695), (-1, 0, 0), (0, 1, 0), 0.09, ink, 15)
    label("STRETCHER AIRLOCK", (-0.995, 1.70, 0.5), (0, 0, -1), (0, 1, 0), 0.08, ink, 15)
    for i, y in enumerate((0.0, 1.0)):
        label(f"BERTH {i + 1}", (-2.855, y + 0.50, -3.25), (0, 0, -1), (0, 1, 0), 0.05, "0.85, 0.87, 0.84", 12)
    label("SUITS", (2.30, 1.30, 1.7), (0, 0, 1), (0, 1, 0), 0.05, ink, 12)


COLLISION = [("Fuselage", (-3.6, -1.57, -5.4), (3.6, 2.6, 6.0)), ("Belt", (-4.1, -0.9, -2.5), (4.1, 2.0, 3.2)), ("Cockpit", (-2.5, -1.45, -8.8), (2.5, 2.1, -5.4)), ("Nose", (-1.5, -1.2, -11.6), (1.5, 0.8, -8.8)),
             ("Engine", (-2.2, -1.2, 6.0), (2.2, 2.3, 9.2)), ("Halo", (-2.1, -1.55, 9.2), (2.1, 2.55, 11.4)),
             ("PetalLowL", (-5.2, 0.0, 9.2), (-2.1, 1.0, 11.8)), ("PetalLowR", (2.1, 0.0, 9.2), (5.2, 1.0, 11.8)), ("PetalHighL", (-4.1, 1.8, 9.2), (-1.4, 3.9, 11.8)), ("PetalHighR", (1.4, 1.8, 9.2), (4.1, 3.9, 11.8))]

if __name__ == "__main__":
    outside(), rescue_door(), tail(), rooms(), cockpit(), treatment(), receiving(), airlock(), engineering(), stations(), markings()
    check(hull, DATA)
    check_walk([[(-0.05, -6.05), (0, -5.4), (0, -4.0), (0.1, -1.9), (0.3, -1.25), (0.3, 0.5), (-1.05, 0.5), (-4.0, 0.5)], [(0.3, 0.5), (0.9, 1.9), (0.9, 2.75), (0.6, 4.0)]])
    write_scene("Comfrey", DATA["id"], COLLISION, (0.6, DECK, 0.6), (-0.86, 0.45, -1.05))
