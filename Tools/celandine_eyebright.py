#!/usr/bin/env python3
"""Generates the Eyebright SV-4, Celandine's survey ship: Scenes/Ships/Eyebright.tscn and Assets/Models/eyebright/*.obj.

Run from the repo root: python3 Tools/celandine_eyebright.py, then godot-mono --headless --path . --import
Fore to aft: flight deck, quarters, laboratory, sample preparation (field airlock to port), engineering. The survey ring
stands over the laboratory with the dish in its middle. Data: Data/Ships/eyebright_sv4.json.
"""
import json
import math

from celandine import *

DATA = json.load(open("Data/Ships/eyebright_sv4.json"))
FWD, AFT = -4.35, 3.2                 # how far the family's flight deck and its aft rooms are moved from the Comfrey's
TAIL = 0.55                           # height of the thrust axis
RING = dict(y=2.5, r=4.55, z0=-5.25, z1=-3.75)
WINDOW = dict(v0=-2.9, v1=0.7, y0=0.12, y1=1.52)
hull = Shell([(z + FWD, *rest) for z, *rest in NOSE] + [
    (-9.75, 3.62, 2.50, -1.55, 2.9), (-6.6, 4.02, 2.64, -1.57, 3.2), (-2.0, 4.15, 2.72, -1.57, 3.3), (3.7, 4.15, 2.72, -1.57, 3.3),
    (6.2, 4.04, 2.68, -1.55, 3.1), (9.0, 3.28, 2.52, -1.42, 2.8), (11.2, 2.40, 2.28, -1.16, 2.4), (12.8, 1.80, 2.10, -0.98, 2.1),
    (13.8, 1.56, 2.05, -0.95, 2.0), (14.3, 1.46, 2.00, -0.90, 2.0)],
    rake=lambda v: 0.55 * math.exp(-((v - FWD + 7.6) / 1.5) ** 2))


def outside():
    z0, z1 = HATCH["z0"] + AFT - JAMB, HATCH["z1"] + AFT + JAMB
    pd = [hull.deg_at(3.7, y, port=True) for y in (HATCH["y0"] - JAMB, HATCH["y1"] + JAMB)]
    wd = [hull.deg_at(-1.0, y) for y in (WINDOW["y0"], WINDOW["y1"])]
    glass_v = [v + FWD for v in GLASS_V]
    hole = lambda x, y, z: x < -2 and z0 < z < z1 and HATCH["y0"] - JAMB < y < HATCH["y1"] + JAMB

    def paint(v, d):
        if z0 < v < z1 and pd[1] < d < pd[0]:
            return None
        if glass_v[0] < v < glass_v[-1] and GLASS_D[0] < d < GLASS_D[-1]:
            return "glass"
        if WINDOW["v0"] < v < WINDOW["v1"] and wd[0] < d < wd[1]:
            return "glass"
        if v < -11.45 + FWD:
            return "dark"
        return "belly" if d < -52 or d > 232 else "shell"
    hull.skin("ext", paint, row_list(hull.z0, hull.z1, (-11.6 + FWD, -11.45 + FWD, *glass_v, z0, z1, WINDOW["v0"], WINDOW["v1"]), 0.24),
              deg_list((-52.0, 232.0, *GLASS_D, 90.0, *pd, *wd), 3.8), lip=0.09)
    brow(hull, FWD)
    # The laboratory's window: frame and two posts
    v0, v1 = WINDOW["v0"], WINDOW["v1"]
    for d in wd:
        hull.ribbon("ext", "trim", [(v0 - 0.05 + (v1 - v0 + 0.1) * k / 16, d) for k in range(17)], 0.11, 0.025, 0.05)
    for v in (v0, v0 + (v1 - v0) / 3, v0 + (v1 - v0) * 2 / 3, v1):
        hull.ribbon("ext", "trim", [(v, wd[0] + (wd[1] - wd[0]) * k / 8) for k in range(9)], 0.11 if v in (v0, v1) else 0.06, 0.02, 0.05)

    # Livery: the leaf grows from amidships to the tail; a second, thin one under the brow
    def leaf(v):
        return min(max((v - 1.3) / 11.0, 0.0), 1.0) ** 0.75
    rows = row_list(1.3, 13.6, (z0, z1), 0.2)
    top, low = (lambda v: -10 + 30 * leaf(v)), (lambda v: -10 - 26 * leaf(v))
    hull.patch("ext", "green", rows, low, top)
    hull.patch("ext", "yellow", rows, lambda v: top(v) + 1.6, lambda v: top(v) + 1.6 + 2.6 * leaf(v), 1)
    hull.patch("ext", "green", rows, lambda v: 180 - top(v), lambda v: 180 - low(v), skip=hole)
    hull.patch("ext", "yellow", rows, lambda v: 180 - top(v) - 1.6 - 2.6 * leaf(v), lambda v: 180 - top(v) - 1.6, 1, skip=hole)
    rows = row_list(-12.4, -6.0, (), 0.2)
    swell = lambda v: 7.0 * math.sin(math.pi * (v + 12.4) / 6.4) ** 1.2 if -12.4 < v < -6.0 else 0.0
    for a in (0, 180):
        sgn = 1 if a == 0 else -1
        hull.patch("ext", "green", rows, lambda v: a + sgn * (-14 - swell(v)), lambda v: a + sgn * (-14 + swell(v) * 0.6))

    # Joints along the seed's curve, spine, antennas
    for v in (-9.9, -6.2, -3.2, 2.0, 6.6, 9.4, 11.6):
        hull.ribbon("ext", "dark", [(v, -50 + 280 * k / 110) for k in range(111) if not (-3 < v < 0.8 and wd[0] < -50 + 280 * k / 110 < wd[1])], 0.018, 0.005, 0.01)
    for d in (62, 118):
        hull.ribbon("ext", "dark", [(-10.6 + 23.6 * k / 100, d) for k in range(101)], 0.018, 0.005, 0.01)
    hull.ribbon("ext", "white", [(-2.9 + 13.6 * k / 30, 90) for k in range(31)], 0.62, 0.085, 0.05)
    hull.ribbon("ext", "trim", [(-2.6 + 13.0 * k / 30, 90) for k in range(31)], 0.24, 0.10, 0.05)
    for v in (-1.4, 2.6, 6.6, 9.8):
        hull.place("ext", "metal", box(0, 0.11, 0, 0.5, 0.03, 0.34, 0.01), v, 90)
    for v in (-7.6, 10.6):
        hull.place("ext", "beacon", cyl(0, 0.15, 0, 0.075, 0.12, "y", 16, 0.095), v, 90)
        hull.place("ext", "trim", cyl(0, 0.085, 0, 0.12, 0.05, "y", 20), v, 90)
    # Spectrometer turrets and optics along the spine
    for v, r in ((1.0, 0.36), (4.6, 0.28)):
        hull.place("ext", "white", revolve_y([(0.0, r * 0.95), (0.3 * r, r), (0.62 * r, r * 0.86), (0.9 * r, r * 0.5), (r, 0.0)]), v, 90, 0.08)
        hull.place("ext", "dark", box(0, 0.08 + r * 0.55, -r * 0.55, r * 0.55, r * 0.75, r * 0.95, 0.05), v, 90)
        hull.place("ext", "metal", cyl(0, 0.08, 0, r * 1.15, 0.05, "y", 28), v, 90)
    for v, x, l in ((7.4, 0.42, 1.5), (7.9, -0.42, 1.1), (8.4, 0.42, 0.8)):
        hull.place("ext", "metal", tube([(x, 0, 0), (x, l * 0.5, 0.05), (x, l, 0.16)], 0.012, 6), v, 90)
        hull.place("ext", "trim", cyl(x, 0.03, 0, 0.045, 0.09, "y", 10), v, 90)
    # Chin: landing lamps, lidar, and the ground-scanning windows along the belly's edge
    for d in (-30, 210):
        hull.place("ext", "dark", box(0, 0.0, 0, 0.30, 0.03, 0.20, 0.03), -10.5 + FWD, d)
        hull.place("ext", "lamp", cyl(-0.07, 0.015, 0, 0.05, 0.02, "y", 16) + cyl(0.07, 0.015, 0, 0.05, 0.02, "y", 16), -10.5 + FWD, d)
        hull.place("ext", "metal", box(0, 0.0, 0, 0.34, 0.022, 0.24, 0.02), -10.5 + FWD, d)
    for v in (-7.6, -6.8, -6.0):
        hull.place("ext", "metal", box(0, 0.0, 0, 0.42, 0.03, 0.56, 0.02), v, -44, both=True)
        hull.place("ext", "dark", box(0, 0.012, 0, 0.32, 0.03, 0.46, 0.02), v, -44, both=True)
    # Nose boom: magnetometers as far as they get from the drives
    y, z = -0.34, hull.z0
    add("ext", "metal", tube([(0, y, z + 0.3), (0, y, z - 1.0)], 0.055, 14) + tube([(0, y, z - 1.0), (0, y, z - 2.45)], 0.034, 12))
    add("ext", "trim", cyl(0, y, z - 0.02, 0.13, 0.16, n=20) + cyl(0, y, z - 1.0, 0.075, 0.10, n=16))
    for dz, r in ((-1.45, 0.20), (-1.95, 0.15)):
        add("ext", "yellow" if r < 0.2 else "white", ring(0, y, z + dz, r, 0.05, 0.03, 28))
        add("ext", "metal", box(0, y, z + dz, r * 1.9, 0.012, 0.02, 0.003) + box(0, y, z + dz, 0.012, r * 1.9, 0.02, 0.003))
    add("ext", "white", solid([[(r * math.cos(math.tau * k / 14), y + r * math.sin(math.tau * k / 14), z + dz) for k in range(14)] for dz, r in ((-2.35, 0.03), (-2.4, 0.065), (-2.52, 0.075), (-2.62, 0.05), (-2.66, 0.01))]))
    # Hatches, vents, thrusters, handholds
    for v, d, w, l in ((-8.6, 58, 0.6, 0.9), (7.6, 44, 0.7, 1.0), (-8.4, -34, 0.5, 1.0), (5.4, -42, 0.5, 1.2), (9.6, 48, 0.6, 0.9)):
        service_hatch(hull, v, d, w, l)
    for v, up in ((-9.0 + FWD, 12), (10.4, 32)):
        for d in (-44, up):
            thruster_quad(hull, v, d)
    for i in range(9):
        hull.place("ext", "dark", box(0, 0.004, -0.56 + i * 0.14, 0.5, 0.02, 0.07, 0.006), 11.2, 62, both=True)
    handrail(hull, [(-9.3 + 0.8 * k, 52) for k in range(5)], both=True)
    handrail(hull, [(1.4 + 0.8 * k, 52) for k in range(6)], both=True)
    hull.place("ext", "navgreen", box(0, 0.02, 0, 0.07, 0.05, 0.22, 0.02), -7.0, 3)
    hull.place("ext", "navred", box(0, 0.02, 0, 0.07, 0.05, 0.22, 0.02), -7.0, 177)
    for v, d in ((-11.2, -90), (6.6, -70), (6.6, -110)):
        hull.place("ext", "dark", box(0, 0.0, 0, 0.62, 0.012, 1.3, 0.004), v, d)
        hull.place("ext", "white", box(-0.15, 0.004, 0, 0.27, 0.014, 1.24, 0.005) + box(0.15, 0.004, 0, 0.27, 0.014, 1.24, 0.005), v, d)
    for v in (-8.0, -4.0, 0.0, 3.6):
        hull.place("ext", "trim", box(0, 0.004, 0, 1.4, 0.016, 0.9, 0.006), v, -90)
    # Sampling arm folded along the starboard flank
    arm = [hull.point(v, d, o) for v, d, o in ((2.0, -16, 0.10), (2.0, -16, 0.24), (4.6, -14, 0.24), (4.6, -14, 0.36), (2.5, -10, 0.36))]
    add("ext", "white", tube(arm[1:3], 0.075, 14) + tube(arm[3:], 0.06, 14))
    for p, r in ((arm[1], 0.14), (arm[2], 0.12), (arm[4], 0.10)):
        add("ext", "trim", cyl(p[0], p[1], p[2], r, 0.26, "x", 20))
        add("ext", "yellow", cyl(p[0] + 0.135, p[1], p[2], r * 0.6, 0.012, "x", 16))
    for k in (-1, 0, 1):
        add("ext", "metal", tube([arm[4], (arm[4][0] + 0.02, arm[4][1] + k * 0.09, arm[4][2] - 0.22), (arm[4][0], arm[4][1] + k * 0.03, arm[4][2] - 0.40)], 0.018, 8))
    for v in (2.7, 3.9):
        hull.place("ext", "metal", box(0, 0.09, 0, 0.26, 0.22, 0.07, 0.02), v, -15)


def survey_ring():
    """The open ring over the laboratory: receivers all round its inside, a blade mast behind it, the dish in the middle."""
    cy, r, z0, z1 = RING["y"], RING["r"], RING["z0"], RING["z1"]
    a0, a1 = -38.0, 218.0
    halo(0, cy, r, z0, z1, 0.30, a0=a0, a1=a1)
    zc = (z0 + z1) / 2
    for k in range(37):
        deg = -4.5 + 189 * k / 36
        t = math.radians(deg)
        radial, along = (math.cos(t), math.sin(t)), (-math.sin(t), math.cos(t))

        def put(material, faces):       # x along the ring, y towards its middle
            add("ext", material, [tuple((radial[0] * (r - 0.10 - p[1]) + along[0] * p[0], cy + radial[1] * (r - 0.10 - p[1]) + along[1] * p[0], zc + p[2]) for p in f) for f in
                                  [tuple(reversed(f)) for f in faces]])
        put("metal", box(0, 0.05, -0.05, 0.36, 0.10, 0.92, 0.02))
        put("dark", box(0, 0.10, -0.29, 0.29, 0.04, 0.36, 0.01) + box(0, 0.10, 0.17, 0.29, 0.04, 0.36, 0.01))
        for x in (-0.07, 0.07):
            for z in (-0.38, -0.20, 0.08, 0.26):
                put("foil", box(x, 0.128, z, 0.075, 0.03, 0.10, 0.012))
    for rr, m, z in ((r - 0.13, "rubber", z1 - 0.18), (r - 0.13, "metal", z1 - 0.27)):       # cable run
        add("ext", m, tube([(rr * math.cos(math.radians(d)), cy + rr * math.sin(math.radians(d)), z) for d in range(-9, 190, 3)], 0.028, 8))
    # Position lights at the ring's widest and highest points
    for d, m in ((0, "navgreen"), (180, "navred"), (90, "beacon")):
        t = math.radians(d)
        add("ext", m, box((r + 0.15) * math.cos(t), cy + (r + 0.15) * math.sin(t), zc - 0.2, 0.10, 0.10, 0.24, 0.03))
    # Mast: a blade from the spine to the ring's crown, behind the dish
    blade = ((-1, 0), (-0.55, 1), (0.35, 0.9), (1, 0), (0.35, -0.9), (-0.55, -1))
    add("ext", "white", solid([[(w * u[1], y, z + c * u[0]) for u in blade] for y, z, c, w in
                               ((2.55, -4.05, 0.95, 0.20), (3.1, -4.15, 0.70, 0.13), (4.8, -4.3, 0.52, 0.11), (6.4, -4.4, 0.50, 0.11), (6.98, -4.45, 0.60, 0.15))]))
    for y in (3.3, 3.75, 5.85, 6.3):
        add("ext", "trim", box(0, y, -4.22, 0.28, 0.03, 0.55, 0.01))
    add("ext", "rubber", tube([(0.13, 2.6, -3.9), (0.13, 3.4, -4.0), (0.125, 4.4, -4.15)], 0.022, 8) + tube([(-0.13, 2.6, -3.9), (-0.13, 3.4, -4.0), (-0.125, 4.4, -4.15)], 0.022, 8))
    # Dish: yoke, back ribs, reflector and feed on three legs
    y, z, R = 4.8, -5.1, 1.42
    prof = [(R * k / 14, z - 0.42 * (k / 14) ** 2) for k in range(15)]
    add("ext", "smooth", revolve([(zz, max(rr, 0.004)) for rr, zz in reversed(prof)], 0, y, 56))
    add("ext", "white", revolve([(zz + 0.03, max(rr, 0.004)) for rr, zz in prof], 0, y, 56))
    add("ext", "yellow", ring(0, y, prof[-1][1] + 0.015, R + 0.02, 0.05, 0.035, 56))
    for q in (0.33, 0.66):
        i = int(q * 14)
        add("ext", "trim", ring(0, y, prof[i][1] + 0.105, prof[i][0] + 0.02, 0.05, 0.04, 40))
    for k in range(12):
        t = math.tau * k / 12
        add("ext", "trim", tube([(rr * math.cos(t), y + rr * math.sin(t), zz + 0.085) for rr, zz in prof[1::3]], 0.02, 6))
    for k in range(3):
        t = math.radians(90 + 120 * k)
        add("ext", "metal", tube([(R * 0.8 * math.cos(t), y + R * 0.8 * math.sin(t), z - 0.27), (0.07 * math.cos(t), y + 0.07 * math.sin(t), z - 1.0)], 0.018, 8))
    add("ext", "trim", cyl(0, y, z - 1.02, 0.12, 0.16, n=20) + cyl(0, y, z - 0.86, 0.06, 0.2, n=16))
    add("ext", "foil", cyl(0, y, z - 0.74, 0.085, 0.05, n=16))
    add("ext", "trim", cyl(0, y, z + 0.24, 0.24, 0.42, n=24) + cyl(0, y, -4.66, 0.17, 0.44, "x", 20))


def tail():
    cy = TAIL
    for d, tip in ((42, 0.3), (138, -0.3), (-7, 0.22), (187, -0.22)):
        petal(0, cy, d, 1.52, 3.85, 13.35, 1.95, 0.55, tip)
        t = math.radians(d)
        for z in (13.0, 13.65):
            add("ext", "metal", tube([(r * math.cos(t), cy + r * math.sin(t), z) for r in (1.45, 1.80)], 0.085, 12))
    add("ext", "yellow", revolve([(z, hull.at(z)[0] + 0.012) for z in (14.02, 14.1, 14.18)], 0, cy, 60))
    add("ext", "dark", cyl(0, cy, 14.3, 1.44, 0.04, n=44))
    for r in (1.40, 1.12):
        add("ext", "trim", ring(0, cy, 14.32, r, 0.05, 0.05, 44))
    for s in (-1, 1):
        nozzle(s * 0.70, cy, 14.2, 0.58, 1.2)
        add("ext", "trim", cyl(s * 0.70, cy, 14.4, 0.47, 0.14, n=28))
        for k in range(3):
            a = math.radians(90 + 120 * k)
            add("ext", "metal", tube([(s * 0.70 + 0.56 * math.cos(a), cy + 0.56 * math.sin(a), 14.3), (s * 0.70 + 0.51 * math.cos(a), cy + 0.51 * math.sin(a), 14.8)], 0.03, 8))
    for y in (-0.8, 0.8):
        add("ext", "foil", tube([(-1.0, cy + y * 0.9, 14.3), (-0.5, cy + y * 1.05, 14.48), (0.5, cy + y * 1.05, 14.48), (1.0, cy + y * 0.9, 14.3)], 0.05, 10))
    for s in (-1, 1):
        for k in range(4):
            hull.place("ext", "dark", cyl(-0.18 + 0.12 * k, 0.01, 0, 0.045, 0.05, "y", 12), 12.0, -32 if s > 0 else 212)


def rooms():
    with at(FWD):       # flight deck
        wall("FloorCockpit", (-1.75, DECK - 0.1, -8.45), (1.75, DECK, -5.4), "floor")
        solid_box("CeilingCockpit", (-1.75, LOW, -8.45), (1.75, LOW + 0.1, -5.4))
        for s in (-1, 1):
            solid_box("CockpitSide", (s * 1.6, DECK, -8.45), (s * 1.75, LOW, -5.4))
        solid_box("CockpitFront", (-1.75, DECK, -8.45), (1.75, LOW, -8.3))
        for x0, x1, y0 in ((-3.0, -0.45, DECK), (0.45, 3.0, DECK), (-0.45, 0.45, 1.5)):
            solid_box("BulkheadCockpit", (x0, y0, -5.5), (x1, CEIL, -5.3))
        door_frame("z", -5.4, 0, 0.9, 1.5, 0.24)
    for z, facing in ((-9.85, -1), (-9.65, 1)):
        for x0, x1, y0, y1 in ((-4, -0.45, -2, 3), (0.45, 4, -2, 3), (-0.45, 0.45, 1.5, 3)):
            hull.bulkhead("structure", "panel", z, 0.09, x0, x1, y0, y1, facing)
    with at(AFT):       # field airlock and engineering, as on the Comfrey
        wall("FloorAirlock", (-3.9, DECK - 0.1, -1.0), (-1.05, DECK, 2.0), "floor")
        wall("FloorEngineering", (-2.3, DECK - 0.1, 2.75), (2.3, DECK, 5.5), "floor")
        wall("CeilingAirlock", (-3.9, LOW, -1.0), (-1.05, LOW + 0.1, 2.0))
        wall("CeilingEngineering", (-2.3, ENG, 2.75), (2.3, ENG + 0.1, 5.5))
        wall("BulkheadAirlockFwd", (-1.1, DECK, -1.25), (-1.0, CEIL, -0.2))
        wall("BulkheadAirlockAft", (-1.1, DECK, 1.2), (-1.0, CEIL, 2.75))
        wall("BulkheadAirlockTop", (-1.1, 1.5, -0.2), (-1.0, CEIL, 1.2))
        wall("BulkheadEngL", (-2.3, DECK, 2.7), (0.45, CEIL, 2.8))
        wall("BulkheadEngR", (1.35, DECK, 2.7), (3.0, CEIL, 2.8))
        wall("BulkheadEngTop", (0.45, 1.5, 2.7), (1.35, CEIL, 2.8))
        wall("AirlockFwd", (-3.9, DECK, -1.0), (-1.1, LOW, -0.9))
        wall("AirlockAft", (-3.9, DECK, 1.9), (-1.1, LOW, 2.0))
        wall("AirlockOuterFwd", (-3.9, DECK, -0.9), (-3.8, LOW, -0.3))
        wall("AirlockOuterAft", (-3.9, DECK, 1.3), (-3.8, LOW, 1.9))
        wall("AirlockOuterTop", (-3.9, 1.5, -0.3), (-3.8, LOW, 1.3))
        wall("EngWallPort", (-2.3, DECK, 2.8), (-2.2, ENG, 5.5))
        wall("EngWallStbd", (2.2, DECK, 2.8), (2.3, ENG, 5.5))
        wall("EngAft", (-2.3, DECK, 5.4), (2.3, ENG, 5.5))
        door_frame("x", -1.05, 0.5, 1.4, 1.5)
        door_frame("z", 2.75, 0.9, 0.9, 1.5)
    # Decks and ceilings of the ship's own rooms
    wall("FloorQuarters", (-3.0, DECK - 0.1, -9.75), (3.0, DECK, -5.35), "floor")
    wall("FloorLaboratory", (-3.3, DECK - 0.1, -5.35), (3.3, DECK, 1.95), "floor")
    wall("FloorPrep", (-1.05, DECK - 0.1, 1.95), (3.0, DECK, 5.95), "floor")
    wall("CeilingQuarters", (-3.0, CEIL, -9.75), (3.0, CEIL + 0.1, -5.35))
    wall("CeilingLaboratory", (-3.3, CEIL, -5.35), (3.3, CEIL + 0.1, 1.95))
    wall("CeilingPrep", (-1.05, CEIL, 1.95), (3.0, CEIL + 0.1, 5.95))
    # Bulkheads: quarters | laboratory (0.9), laboratory | preparation (1.4)
    for x0, x1, y0 in ((-3.3, -0.45, DECK), (0.45, 3.3, DECK), (-0.45, 0.45, 1.5)):
        wall("BulkheadLab", (x0, y0, -5.4), (x1, CEIL, -5.3))
    for x0, x1, y0 in ((-3.3, -0.4, DECK), (1.0, 3.3, DECK), (-0.4, 1.0, 1.5)):
        wall("BulkheadPrep", (x0, y0, 1.9), (x1, CEIL, 2.0))
    # Outer walls; the starboard laboratory wall opens to the window, whose deep reveal is lined to the glass
    for s, n in ((-1, "Port"), (1, "Stbd")):
        wall(f"QuartersWall{n}", (s * 3.0, DECK, -9.65), (s * 2.9, CEIL, -5.4))
    wall("LabWallPort", (-3.3, DECK, -5.3), (-3.2, CEIL, 1.9))
    a, b, y0, y1 = WINDOW["v0"], WINDOW["v1"], 0.44, 1.42
    wall("LabWallStbdFwd", (3.2, DECK, -5.3), (3.3, CEIL, a))
    wall("LabWallStbdAft", (3.2, DECK, b), (3.3, CEIL, 1.9))
    wall("LabWallStbdLow", (3.2, DECK, a), (3.3, y0, b))
    wall("LabWallStbdTop", (3.2, y1, a), (3.3, CEIL, b))
    solid_box("LabWindow", (3.3, y0, a), (3.4, y1, b))
    for lo, hi in (((3.2, y0 - 0.02, a), (4.08, y0, b)), ((3.2, y1, a), (4.02, y1 + 0.02, b)), ((3.2, y0, a - 0.02), (4.05, y1, a)), ((3.2, y0, b), (4.05, y1, b + 0.02))):
        block("smooth", lo, hi, 0.004)
    for lo, hi in (((3.17, y0 - 0.07, a - 0.07), (3.22, y0, b + 0.07)), ((3.17, y1, a - 0.07), (3.22, y1 + 0.07, b + 0.07)), ((3.17, y0, a - 0.07), (3.22, y1, a)), ((3.17, y0, b), (3.22, y1, b + 0.07))):
        block("sage", lo, hi, 0.015)
    wall("PrepWallStbd", (2.9, DECK, 2.0), (3.0, CEIL, 5.9))
    for x, z0, z1, c, gap in ((-2.9, -9.65, -5.4, CEIL, 0), (2.9, -9.65, -5.4, CEIL, 0), (-3.2, -5.3, 1.9, CEIL, 0), (3.2, -5.3, 1.9, CEIL, 2), (2.9, 2.0, 5.9, CEIL, 0), (-1.0, 2.0, 5.9, CEIL, 1), (-2.2, 6.0, 8.6, ENG, 0), (2.2, 6.0, 8.6, ENG, 0)):
        cove(x, z0, z1, c)
        s = 1 if x > 0 else -1
        for p, q in ((z0, 2.88), (4.52, z1)) if gap == 1 else ((z0, z1),):
            block("sage", (x - s * 0.03, DECK, p), (x + s * 0.02, DECK + 0.12, q), 0.012)
        for p, q in ((z0, 2.88), (4.52, z1)) if gap == 1 else ((z0, a - 0.07), (b + 0.07, z1)) if gap == 2 else ((z0, z1),):
            block("green", (x - s * 0.006, 0.42, p), (x + s * 0.01, 0.50, q), 0.002)
            block("yellow", (x - s * 0.006, 0.515, p), (x + s * 0.01, 0.525, q), 0.001)
    for z, face, spans in ((-9.65, 1, ((-2.9, -0.58), (0.58, 2.9))), (-5.4, -1, ((-2.9, -0.55), (0.55, 2.9))), (-5.3, 1, ((-3.2, -0.55), (0.55, 3.2))), (1.9, -1, ((-3.2, -0.52), (1.12, 3.2)))):
        for p, q in spans:
            block("green", (p, 0.42, z - 0.006), (q, 0.50, z + 0.006), 0.002)
            block("yellow", (p, 0.515, z - 0.006), (q, 0.525, z + 0.006), 0.001)
    door_frame("z", -5.35, 0, 0.9, 1.5)
    door_frame("z", 1.95, 0.3, 1.4, 1.5)


def quarters():
    # Port: four bunks in two pairs behind end panels, each with a lamp and a net shelf
    x0, x1 = -2.88, -2.05
    for z0, z1 in ((-9.55, -7.58), (-7.46, -5.49)):
        for y in (0.0, 1.0):
            add("int", "smooth", solid([side(z1, x0, x1, y - 0.10, y, 0.03), side(z0, x0, x1, y - 0.10, y, 0.03)]))
            add("int", "pad", box((x0 + x1) / 2, y + 0.06, (z0 + z1) / 2, x1 - x0 - 0.08, 0.12, z1 - z0 - 0.08, 0.04))
            add("int", "sheet", box((x0 + x1) / 2, y + 0.16, z0 + 0.28, 0.56, 0.10, 0.36, 0.045) + box((x0 + x1) / 2, y + 0.125, z1 - 0.62, x1 - x0 - 0.06, 0.035, 1.05, 0.014))
            block("strip", (x0 + 0.03, y + 0.62, z0 + 0.15), (x0 + 0.07, y + 0.645, z0 + 0.75), 0.004)
            block("sage", (x0, y + 0.42, z1 - 0.75), (x0 + 0.16, y + 0.44, z1 - 0.12), 0.006)
            add("int", "yellow", tube([(x0 + 0.16, y + 0.44, z1 - 0.75), (x0 + 0.16, y + 0.55, z1 - 0.72), (x0 + 0.16, y + 0.55, z1 - 0.15), (x0 + 0.16, y + 0.44, z1 - 0.12)], 0.007, 6))
            solid_box("Bunk", (x0, y - 0.10, z0), (x1, y + 0.12, z1))
            add("int", "steel", tube([(x1 - 0.01, y, z0 + 0.8), (x1 - 0.01, y + 0.24, z0 + 0.83), (x1 - 0.01, y + 0.24, z1 - 0.55), (x1 - 0.01, y, z1 - 0.52)], 0.012, 8))
        for i in range(2):
            c = z0 + i * (z1 - z0) / 2
            block("smooth", (x0 + 0.05, DECK + 0.03, c + 0.01), (x1 - 0.02, -0.13, c + (z1 - z0) / 2 - 0.01), 0.012)
            block("steel", (x1 - 0.025, -0.23, c + 0.40), (x1 + 0.005, -0.215, c + 0.58), 0.005)
        for z in (z0 - 0.03, z1 + 0.03):
            block("smooth", (x0, DECK, z - 0.028), (x1 + 0.03, 1.56, z + 0.028), 0.02)
            solid_box("BunkEnd", (x0, DECK, z - 0.03), (x1 + 0.03, 1.56, z + 0.03))
    for k in range(4):      # rungs to the upper bunks
        block("yellow", (x1 + 0.03, 0.02 + k * 0.24, -7.62), (x1 + 0.07, 0.05 + k * 0.24, -7.42), 0.008)
    # Starboard forward: galley with a hob, tap and oven; wall cupboards
    solid_box("Galley", (2.3, DECK, -9.55), (2.9, 0.42, -7.7))
    lockers(2.34, -9.55, -7.7, DECK + 0.08, 0.36, 2.9, 4, 1, s=-1)
    block("sage", (2.28, 0.36, -9.58), (2.9, 0.42, -7.68), 0.018)
    block("dark", (2.42, 0.418, -9.40), (2.80, 0.428, -8.90), 0.004)
    for z in (-9.27, -9.03):
        add("int", "steel", ring(0, 0, 0, 0.09, 0.006, 0.006, 24) and [tuple((2.61 + p[0], 0.43 + p[2], z + p[1]) for p in reversed(f)) for f in ring(0, 0, 0, 0.09, 0.006, 0.006, 24)])
    block("steel", (2.42, 0.415, -8.40), (2.80, 0.428, -7.95), 0.006)
    block("dark", (2.46, 0.42, -8.36), (2.76, 0.431, -7.99), 0.004)
    add("int", "steel", tube([(2.80, 0.42, -8.17), (2.80, 0.70, -8.17), (2.74, 0.74, -8.17), (2.64, 0.72, -8.17), (2.63, 0.65, -8.17)], 0.013, 8))
    solid_box("Cupboards", (2.55, 1.0, -9.55), (2.9, 1.5, -7.7))
    lockers(2.57, -9.55, -7.7, 1.0, 1.5, 2.9, 4, 1, s=-1)
    block("strip", (2.62, 0.982, -9.45), (2.66, 0.998, -7.8), 0.004)
    for k, m in enumerate(("yellow", "sheet", "green")):    # mugs in a rack
        add("int", m, cyl(2.80, 0.47, -8.72 + 0.1 * k, 0.035, 0.09, "y", 16))
    # Starboard aft: table with two benches, and the ship's plant cabinet
    block("smooth", (1.75, 0.20, -6.95), (2.88, 0.25, -6.15), 0.02)
    add("int", "steel", cyl(2.3, -0.15, -6.55, 0.05, 0.70, "y", 16) + cyl(2.3, DECK + 0.015, -6.55, 0.24, 0.03, "y", 28))
    solid_box("Table", (1.75, 0.18, -6.95), (2.88, 0.25, -6.15))
    for z0, z1 in ((-7.52, -7.12), (-5.98, -5.58)):
        block("pad", (1.80, -0.14, z0), (2.86, -0.05, z1), 0.035)
        block("smooth", (1.82, DECK, z0 + 0.05), (2.86, -0.14, z1 - 0.05), 0.02)
        solid_box("Bench", (1.80, DECK, z0), (2.86, -0.05, z1))
    solid_box("Garden", (2.55, 0.72, -7.05), (2.9, 1.5, -6.05))
    block("smooth", (2.58, 0.70, -7.05), (2.9, 0.76, -6.05), 0.01)
    block("smooth", (2.58, 1.44, -7.05), (2.9, 1.50, -6.05), 0.01)
    for z in (-7.05, -6.09):
        block("smooth", (2.58, 0.70, z), (2.9, 1.50, z + 0.04), 0.01)
    block("lamp", (2.66, 1.425, -6.95), (2.84, 1.442, -6.15), 0.004)
    block("clear", (2.575, 0.76, -7.01), (2.581, 1.44, -6.09), 0.001)
    block("dark", (2.62, 0.76, -6.98), (2.88, 0.84, -6.12), 0.01)
    plants(2.75, 0.84, -6.92, -6.18)
    for z in (-8.6, -6.4):
        ceiling_light(-0.55, z, 0.9, 0.9, CEIL)
        ceiling_light(1.1, z, 0.9, 0.9, CEIL)


def plants(x, y, z0, z1):
    """Lesser celandines in a tray: arching stems, heart leaves, eight-petalled flowers."""
    for i in range(9):
        z = z0 + (z1 - z0) * i / 8
        for k in range(5):
            a = i * 1.7 + k * 1.256
            r, h = 0.05 + 0.03 * ((i * 3 + k) % 3), 0.10 + 0.05 * ((i + k * 2) % 4)
            tip = (x + r * math.cos(a), y + h, z + r * math.sin(a))
            add("int", "sage", tube([(x, y - 0.01, z), (x + r * 0.35 * math.cos(a), y + h * 0.7, z + r * 0.35 * math.sin(a)), tip], 0.0035, 5))
            u, v = (math.cos(a), 0.15, math.sin(a)), (-math.sin(a), 0.0, math.cos(a))
            outline = ((-0.02, 0), (-0.012, 0.028), (0.022, 0.026), (0.052, 0), (0.022, -0.026), (-0.012, -0.028))
            leaf = tuple(tuple(tip[c] + u[c] * p + v[c] * q for c in range(3)) for p, q in outline)
            add("int", "green", [leaf, tuple(reversed(leaf))])
        if i % 2 == 0:
            top = (x - 0.03, y + 0.30 + 0.03 * (i % 3), z)
            add("int", "sage", tube([(x, y, z), (x - 0.01, y + 0.18, z), top], 0.0035, 5))
            for k in range(8):
                a, b = math.tau * k / 8, 0.012
                c, s = math.cos(a), math.sin(a)
                p = ((0.004 * c, 0.004 * s), (0.022 * c - b * s, 0.022 * s + b * c), (0.045 * c, 0.045 * s), (0.022 * c + b * s, 0.022 * s - b * c))
                q = tuple((top[0] - 0.006 - 0.01 * (j == 2), top[1] + m, top[2] + n) for j, (m, n) in enumerate(p))
                add("int", "yellow", [q, tuple(reversed(q))])


def laboratory():
    # Port bench, full length: microscope, centrifuge, analysers; reagent shelves and long displays over it
    solid_box("BenchPort", (-3.2, DECK, -3.35), (-2.5, 0.42, 1.8))
    lockers(-2.56, -3.35, 1.8, DECK + 0.08, 0.36, -3.2, 8, 2, s=1)
    block("dark", (-3.2, DECK, -3.35), (-2.62, DECK + 0.08, 1.8), 0.004)
    block("sage", (-3.2, 0.36, -3.38), (-2.48, 0.42, 1.83), 0.018)
    solid_box("ShelvesPort", (-3.2, 1.05, -3.35), (-2.88, 1.5, -0.6))
    for y in (1.05, 1.29):
        block("smooth", (-3.2, y - 0.015, -3.35), (-2.90, y, -0.6), 0.004)
        block("steel", (-2.905, y + 0.05, -3.33), (-2.895, y + 0.06, -0.62), 0.002)
        for i in range(21):
            z = -3.25 + i * 0.128
            h, r, m = 0.10 + 0.03 * (i * 7 % 3), 0.032 + 0.006 * (i % 3), ("sheet", "clear", "green", "yellow", "clear")[(i * 3 + (y > 1.2)) % 5]
            add("int", m, cyl(-3.05 + 0.03 * (i % 2), y + h / 2, z, r, h, "y", 14))
            add("int", "smooth", cyl(-3.05 + 0.03 * (i % 2), y + h + 0.012, z, r * 0.6, 0.024, "y", 10))
    for z in (-3.35, -2.43, -1.51, -0.6):
        block("smooth", (-3.2, 1.03, z - 0.012), (-2.90, 1.5, z + 0.012), 0.004)
    block("strip", (-2.98, 1.018, -3.25), (-2.94, 1.034, -0.7), 0.004)
    monitor(-3.12, 1.12, 0.62, 1.7, 0.72, math.pi / 2, 7)
    # Stereo microscope
    mz = -2.7
    add("int", "smooth", box(-2.80, 0.44, mz, 0.30, 0.04, 0.24, 0.015) + tube([(-2.92, 0.45, mz), (-2.92, 0.80, mz), (-2.84, 0.86, mz), (-2.76, 0.84, mz)], 0.030, 12))
    add("int", "dark", cyl(-2.76, 0.73, mz, 0.035, 0.14, "y", 18, 0.05) + tube([(-2.74, 0.84, mz - 0.035), (-2.63, 0.93, mz - 0.04)], 0.018, 12) + tube([(-2.74, 0.84, mz + 0.035), (-2.63, 0.93, mz + 0.04)], 0.018, 12))
    add("int", "steel", cyl(-2.76, 0.475, mz, 0.075, 0.02, "y", 24) + cyl(-2.92, 0.62, mz + 0.05, 0.028, 0.05, "z", 16))
    add("int", "lamp", cyl(-2.76, 0.488, mz, 0.045, 0.006, "y", 20))
    # Centrifuge, tube racks, two bench analysers
    add("int", "smooth", cyl(-2.82, 0.52, -2.05, 0.19, 0.20, "y", 36, 0.17))
    add("int", "green", cyl(-2.82, 0.635, -2.05, 0.16, 0.03, "y", 36, 0.13))
    add("int", "steel", cyl(-2.82, 0.66, -2.05, 0.03, 0.03, "y", 16))
    for r in range(2):
        z = -1.62 + r * 0.24
        block("sage", (-2.92, 0.42, z - 0.09), (-2.72, 0.50, z + 0.09), 0.008)
        for i in range(4):
            for j in range(3):
                add("int", ("yellow", "sheet", "green")[(i + j + r) % 3], cyl(-2.88 + i * 0.04, 0.55, z - 0.055 + j * 0.055, 0.012, 0.12, "y", 8))
    for z, w in ((-0.78, 0.52), (1.25, 0.6)):
        add("int", "smooth", box(-2.84, 0.60, z, 0.44, 0.36, w, 0.04))
        block("display", (-2.622, 0.60, z - w * 0.36), (-2.612, 0.73, z + w * 0.05), 0.002)
        block("trace", (-2.613, 0.64, z - w * 0.32), (-2.609, 0.648, z - w * 0.02), 0.0005)
        block("trace2", (-2.613, 0.68, z - w * 0.32), (-2.609, 0.688, z - w * 0.12), 0.0005)
        block("dark", (-2.624, 0.48, z + w * 0.12), (-2.612, 0.72, z + w * 0.42), 0.006)
        block("steel", (-2.622, 0.735, z + w * 0.18), (-2.596, 0.75, z + w * 0.36), 0.004)
    # The island: a sample table with a lit glass top showing the current survey's terrain
    ix0, ix1, z0, z1 = -0.95, 0.35, -2.75, -0.25
    solid_box("Island", (ix0, DECK, z0), (ix1, 0.42, z1))
    add("int", "smooth", solid([[((ix0 + ix1) / 2 + px * k, y, (z0 + z1) / 2 + pz * k2) for px, pz in ((0.65, 1.05), (0.45, 1.25), (-0.45, 1.25), (-0.65, 1.05), (-0.65, -1.05), (-0.45, -1.25), (0.45, -1.25), (0.65, -1.05))]
                                for y, k, k2 in ((DECK, 0.72, 0.84), (DECK + 0.10, 0.72, 0.84), (0.20, 0.80, 0.90), (0.34, 1.0, 1.0), (0.40, 1.0, 1.0))]))
    add("int", "yellow", tube([((ix0 + ix1) / 2 + px, 0.30, (z0 + z1) / 2 + pz) for px, pz in ((0.66, 1.05), (0.45, 1.27), (-0.45, 1.27), (-0.66, 1.05), (-0.66, -1.05), (-0.45, -1.27), (0.45, -1.27), (0.66, -1.05), (0.66, 1.05))], 0.012, 8))
    block("display", (ix0 + 0.16, 0.398, z0 + 0.22), (ix1 - 0.16, 0.408, z1 - 0.22), 0.002)
    height = lambda u, w: 0.10 * math.exp(-((u - 0.35) ** 2 + (w - 0.3) ** 2) / 0.03) + 0.07 * math.exp(-((u - 0.65) ** 2 + (w - 0.68) ** 2) / 0.05) + 0.012 * math.sin(u * 17) * math.cos(w * 23)
    at_ = lambda u, w: (ix0 + 0.22 + (ix1 - ix0 - 0.44) * u, 0.44 + height(u, w), z0 + 0.30 + (z1 - z0 - 0.60) * w)
    for i in range(15):     # contour wires floating over the glass
        add("int", "trace", tube([at_(k / 14, i / 14) for k in range(15)], 0.0016, 4))
    for i in range(9):
        add("int", "trace2" if i == 4 else "trace", tube([at_(i / 8, k / 24) for k in range(25)], 0.0016, 4))
    # Starboard under the window: a low bench with a padded seat to look out from
    solid_box("WindowSeat", (2.62, DECK, -2.95), (3.2, 0.02, 0.75))
    block("smooth", (2.66, DECK, -2.95), (3.2, -0.08, 0.75), 0.02)
    for k in range(3):
        block("pad", (2.62, -0.08, -2.94 + k * 1.23), (3.19, 0.02, -1.73 + k * 1.23), 0.035)
    # Starboard forward: glove box, the sealed one, with its ports and a sample under the lamp
    solid_box("GloveBox", (2.35, DECK, -5.2), (3.2, 1.3, -3.2))
    lockers(2.42, -5.2, -3.2, DECK + 0.08, 0.28, 3.2, 3, 1, s=-1)
    block("smooth", (2.36, 0.28, -5.22), (3.2, 0.38, -3.18), 0.02)
    block("smooth", (2.62, 1.16, -5.2), (3.2, 1.30, -3.2), 0.03)
    block("lamp", (2.75, 1.145, -4.9), (2.95, 1.162, -3.5), 0.004)
    for z in (-5.2, -3.24):
        block("smooth", (2.40, 0.36, z), (3.2, 1.20, z + 0.04), 0.01)
    add("int", "clear", solid([[(2.42, 0.38, z), (2.43, 0.38, z), (2.66, 1.16, z), (2.65, 1.16, z)] for z in (-3.24, -5.16)]))
    for z in (-4.75, -4.40, -4.0, -3.65):
        cx, cyy = 2.475, 0.58
        add("int", "sage", tube([(cx - 0.035, cyy + 0.01, z), (cx + 0.03, cyy - 0.01, z)], 0.115, 24))
        add("int", "dark", tube([(cx - 0.040, cyy + 0.012, z), (cx - 0.036, cyy + 0.011, z)], 0.092, 24))
        add("int", "yellow", tube([(cx + 0.03, cyy - 0.01, z), (cx + 0.24, cyy - 0.07, z + 0.03)], 0.062, 16) + tube([(cx + 0.24, cyy - 0.07, z + 0.03), (cx + 0.36, cyy - 0.13, z + 0.06)], 0.045, 14))
    add("int", "steel", cyl(2.92, 0.39, -4.2, 0.17, 0.02, "y", 28))
    add("int", "belly", solid([[(2.92 + r * math.cos(math.tau * k / 7 + h * 5) * (1 + 0.15 * (k % 2)), 0.40 + h, -4.2 + r * math.sin(math.tau * k / 7 + h * 5)) for k in range(7)] for h, r in ((0.0, 0.10), (0.07, 0.12), (0.14, 0.07), (0.17, 0.02))]))
    # Starboard aft: cryogenic dewars and the core rack
    solid_box("Dewars", (2.45, DECK, 0.95), (3.2, 0.62, 1.8))
    for z, r in ((1.18, 0.20), (1.60, 0.20)):
        for x in (2.72,):
            add("int", "steel", cyl(x, 0.0, z, r, 0.90, "y", 32) + cyl(x, 0.50, z, r, 0.12, "y", 32, r * 0.55))
            add("int", "green", cyl(x, 0.10, z, r + 0.004, 0.10, "y", 32))
            add("int", "yellow", cyl(x, 0.585, z, 0.075, 0.05, "y", 20))
            add("int", "rubber", tube([(x, 0.60, z), (x + 0.05, 0.85, z), (x + 0.30, 1.0, z), (3.18, 1.02, z)], 0.018, 8))
    # Aft bulkhead: racks of rock cores
    solid_box("CoreRack", (-2.35, 0.62, 1.55), (-0.75, 1.5, 1.9))
    block("smooth", (-2.35, 0.62, 1.86), (-0.75, 1.52, 1.9), 0.008)
    for i in range(4):
        y = 0.72 + i * 0.21
        for z in (1.62, 1.77):
            m = ("belly", "sage", "foil", "metal")[(i * 2 + (z > 1.7)) % 4]
            add("int", m, cyl(-1.55, y, z, 0.052, 1.42, "x", 18))
            for x in (-2.27, -0.83):
                add("int", "yellow" if x < -2 else "steel", cyl(x, y, z, 0.058, 0.05, "x", 18))
        for x in (-1.95, -1.15):
            block("steel", (x - 0.02, y - 0.075, 1.55), (x + 0.02, y - 0.055, 1.88), 0.004)
    # Forward bulkhead, port: the survey desk (its displays are live)
    add("int", "smooth", solid([[(x, DECK, -5.28), (x, DECK, -4.92), (x, 0.16, -4.78), (x, 0.20, -4.80), (x, 0.32, -5.05), (x, 0.32, -5.28)] for x in (-1.0, -3.18)]))
    solid_box("SurveyDesk", (-3.18, DECK, -5.3), (-1.0, 0.20, -4.85))
    add("int", "yellow", tube([(-3.18, 0.175, -4.785), (-1.0, 0.175, -4.785)], 0.009, 8))
    for x in (-2.66, -2.10, -1.54):
        add("int", "trim", tube([(x, 0.30, -5.18), (x, 0.70, -5.16)], 0.032, 12))
    for i in range(12):
        for j in range(3):
            block("dark" if (i + j * 5) % 11 else "yellow", (-2.40 + i * 0.05, 0.235 + j * 0.045, -4.872 - j * 0.09), (-2.36 + i * 0.05, 0.250 + j * 0.045, -4.80 - j * 0.09), 0.004)
    seat(-2.10, 0.17, -4.05, harness=False)
    # Lights, grab rail, and stools that tuck under the island
    for z in (-4.2, -1.5, 0.95):
        ceiling_light(-1.35, z, 0.6, 1.5, CEIL)
        ceiling_light(1.35, z, 0.6, 1.5, CEIL)
    add("int", "yellow", tube([(0.75, CEIL - 0.02, -4.6), (0.75, CEIL - 0.09, -4.55), (0.75, CEIL - 0.09, 1.2), (0.75, CEIL - 0.02, 1.25)], 0.014, 8))
    for x, z in ((0.62, -2.1), (0.62, -0.9)):
        add("int", "pad", cyl(x, 0.12, z, 0.17, 0.07, "y", 28, 0.16))
        add("int", "steel", cyl(x, -0.18, z, 0.025, 0.55, "y", 12) + cyl(x, DECK + 0.015, z, 0.17, 0.03, "y", 24))
        solid_box("Stool", (x - 0.15, DECK, z - 0.15), (x + 0.15, 0.15, z + 0.15))


def preparation():
    # Starboard: wash-down bench with sample drawers, drying cabinet; suits and field kit
    solid_box("PrepBench", (2.3, DECK, 2.1), (2.9, 0.42, 4.3))
    lockers(2.34, 2.1, 4.3, DECK + 0.08, 0.36, 2.9, 3, 4, s=-1)
    block("steel", (2.28, 0.36, 2.08), (2.9, 0.42, 4.33), 0.015)
    block("dark", (2.42, 0.415, 3.45), (2.80, 0.424, 4.15), 0.006)
    add("int", "steel", tube([(2.80, 0.42, 3.8), (2.80, 0.80, 3.8), (2.72, 0.86, 3.8), (2.58, 0.82, 3.8), (2.57, 0.72, 3.8)], 0.015, 10))
    for k in range(4):      # sieves stacked by mesh, sample boxes, rock hammer on the wall
        add("int", "steel" if k % 2 else "yellow", cyl(2.60, 0.45 + 0.05 * k, 2.95, 0.12, 0.046, "y", 28))
    for k in range(3):
        block("green" if k else "sage", (2.45, 0.422 + 0.13 * k, 2.2), (2.82, 0.545 + 0.13 * k, 2.68), 0.014)
        block("sheet", (2.444, 0.45 + 0.13 * k, 2.34), (2.452, 0.51 + 0.13 * k, 2.54), 0.001)
    monitor(2.86, 1.12, 2.7, 0.56, 0.34, -math.pi / 2, 4)
    block("sage", (2.86, 0.98, 3.35), (2.9, 1.36, 4.25), 0.008)
    for z, h in ((3.5, 0.28), (3.72, 0.30), (3.94, 0.26), (4.12, 0.22)):
        add("int", "yellow", cyl(2.84, 1.30 - h / 2, z, 0.014, h, "y", 10))
        add("int", "steel", box(2.84, 1.30 - h, z, 0.03, 0.05, 0.11, 0.008))
    solid_box("Lockers", (2.3, DECK, 4.55), (2.9, CEIL - 0.3, 5.9))
    lockers(2.32, 4.55, 5.88, DECK + 0.06, CEIL - 0.34, 2.9, 2, 1, s=-1)
    lockers(-0.62, 4.75, 5.88, DECK + 0.06, 1.35, -1.0, 2, 2, s=1)
    solid_box("KitLockers", (-1.0, DECK, 4.75), (-0.60, 1.4, 5.9))
    add("int", "trim", box(-0.93, 0.44, 2.15, 0.1, 0.05, 0.2, 0.01))
    ceiling_light(0.95, 2.85, 1.1, 0.5, CEIL)
    ceiling_light(0.95, 4.7, 1.1, 0.5, CEIL)


def stations():
    with at(FWD):
        cockpit_stations("NavigatorSeat", "Sit in the navigator's seat")
        script_node("CockpitDoor", "Gameplay/Interaction/Door.cs", (0, 0.49, -5.4), {"Grid": 'NodePath("../Hull")', "Size": "Vector3(0.96, 1.98, 0.05)", "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": '"cockpit_door"', "PanelMaterial": 'SubResource("panel")'}, None, ("Grid", "Ship"))
    with at(AFT):
        airlock_stations("field_airlock")
    mfd = "Presentation/Cockpit/CockpitMfd.cs"
    script_node("SurveySeat", "Gameplay/Interaction/PilotSeat.cs", (-2.10, 0.25, -4.10), {"EyeOffset": "Vector3(0, 0.85, 0.12)", "ExitOffset": "Vector3(0.75, -0.75, 0.2)", "Role": 3, "Prompt": '"Sit at the survey desk"'})
    for n, x, yaw, page in (("MfdSurveyRadar", -2.66, 0.35, 1), ("MfdSurveyPower", -2.10, 0.0, 4), ("MfdSurveyDamage", -1.54, -0.35, 2)):
        script_node(n, mfd, (x, 0.72, -5.10 + 0.12 * abs(yaw)), {"Page": page, "SizeM": "Vector2(0.48, 0.36)"}, rot=(-0.12, yaw, 0))
    script_node("MfdEngineering", mfd, (-0.9, 1.12, 6.035), {"Page": 0, "SizeM": "Vector2(0.42, 0.32)"})
    for n, pos, yaw, title, slots in (
            ("AvionicsPanel", (-1.0, 0.85, -9.62), 0, "Avionics access", ["rcs", "shield"]),
            ("ArrayPanel", (1.0, 0.90, -5.27), 0, "Survey ring access", ["sensors"]),
            ("PropulsionPanel", (-1.5, 0.85, 6.035), 0, "Propulsion access", ["reactor", "main_engine_port", "main_engine_starboard", "long_range_drive"]),
            ("ThermalPanel", (1.75, 0.85, 6.035), 0, "Petal access", ["radiator_port_upper", "radiator_port_lower", "radiator_starboard_upper", "radiator_starboard_lower"]),
            ("ServicesPanel", (-0.05, 0.85, 5.865), math.pi, "Services access", ["life_support", "cargo", "decoy_port", "decoy_starboard"])):
        script_node(n, "Gameplay/Interaction/RepairPanel.cs", pos, {"Title": f'"{title}"', "Slots": "PackedStringArray(" + ", ".join(f'"{s}"' for s in slots) + ")"}, rot=(0, yaw, 0))
    script_node("CabinBreaches", "Gameplay/Ships/CabinBreaches.cs", (0, 0, 0), {})
    script_node("ExtinguisherStation", "Gameplay/Interaction/ExtinguisherStation.cs", (-0.86, 0.45, 2.15), {"Mesh": 'NodePath("../Fittings/Extinguisher")'}, paths=("Ship", "Mesh"))
    script_node("CabinFires", "Gameplay/Ships/CabinFires.cs", (0, 0, 0), {"Extinguisher": 'NodePath("../ExtinguisherStation")'}, paths=("Ship", "Extinguisher"))
    script_node("SuitLocker", "Gameplay/Interaction/SuitLocker.cs", (2.3, 0.6, 4.9), {}, paths=())
    script_node("CargoAccess", "Gameplay/Interaction/CargoAccess.cs", (0.9, -0.42, 5.1), {"Prompt": '"Sample hold"'})
    block("steel", (0.55, DECK, 4.75), (1.25, DECK + 0.008, 5.45), 0.003)
    block("trim", (0.80, DECK, 5.32), (1.0, DECK + 0.014, 5.37), 0.004)
    for n, pos, rot, w, axis, did in (("LaboratoryDoor", (0, 0.49, -5.35), None, 0.96, 1, "laboratory_door"), ("PrepDoor", (0.3, 0.49, 1.95), None, 1.46, 1, "prep_door"),
                                      ("AirlockInnerDoor", (-1.05, 0.49, 3.7), (0, math.pi / 2, 0), 1.46, -1, "airlock_inner"), ("EngineeringDoor", (0.9, 0.49, 5.95), None, 0.96, 1, "engineering_door")):
        script_node(n, "Gameplay/Interaction/Door.cs", pos, {"Grid": 'NodePath("../Hull")', "Size": f"Vector3({w}, 1.98, 0.05)", "SlideAxis": f"Vector3({axis}, 0, 0)", "PressureDoorId": f'"{did}"', "PanelMaterial": 'SubResource("panel")'}, rot, ("Grid", "Ship"))
    for i, (n, pos, rng, e) in enumerate((("LaboratoryLightFwd", (0.3, 1.45, -3.9), 5.2, 1.5), ("LaboratoryLight", (0.9, 1.45, -1.2), 5.2, 1.4), ("LaboratoryLightAft", (-0.6, 1.45, 0.9), 4.8, 1.3),
                                          ("QuartersLight", (0.2, 1.45, -7.5), 5.2, 1.3), ("PrepLight", (0.9, 1.45, 3.8), 5.0, 1.5), ("AirlockLight", (-2.45, 1.25, 3.7), 3.4, 1.2),
                                          ("EngineeringLight", (0, 1.3, 7.3), 4.4, 1.4), ("CockpitLight", (0, 1.4, -10.85), 4.0, 0.7))):
        cabin_light(n, pos, rng, e, first=i == 0)
    for z in DATA["cabin"]["zones"]:
        if z["id"] != "airlock":
            probe(z["id"].capitalize() + "Probe", z["min"], z["max"], 0.10 if z["id"] == "cockpit" else 0.30)


def markings():
    shell_label(hull, "EYEBRIGHT", -8.2, 32, 0.50)
    shell_label(hull, "EYEBRIGHT", -8.2, 148, 0.50)
    for d in (22.5, 157.5):
        shell_label(hull, "SURVEY  SV-4", -8.2, d, 0.17)
    pale, ink = "0.86, 0.87, 0.84", "0.02, 0.12, 0.08"
    shell_label(hull, "CI-0409", 9.6, 22 - 10, 0.28, pale)
    shell_label(hull, "CI-0409", 9.6, 158 + 10, 0.28, pale)
    logo(hull, 4.4, 40, 1.4)
    logo(hull, 2.6, 140, 1.4)
    logo(hull, -9.9, 90, 1.3, top=(0, 0, -1))
    shell_label(hull, "FIELD ACCESS\nKEEP CLEAR OF DOOR TRACK", 5.5, 163, 0.07, ink, 30)
    up = (0, 1, 0)
    label("FLIGHT DECK", (0, 1.70, -9.645), (1, 0, 0), up, 0.09, ink, 15)
    label("LABORATORY", (0, 1.70, -5.405), (-1, 0, 0), up, 0.09, ink, 15)
    label("QUARTERS", (0, 1.70, -5.295), (1, 0, 0), up, 0.09, ink, 15)
    label("SAMPLE PREPARATION", (0.3, 1.70, 1.895), (-1, 0, 0), up, 0.09, ink, 15)
    label("LABORATORY", (0.3, 1.70, 2.005), (1, 0, 0), up, 0.09, ink, 15)
    label("ENGINEERING", (0.9, 1.70, 5.895), (-1, 0, 0), up, 0.09, ink, 15)
    label("FIELD AIRLOCK", (-0.995, 1.70, 3.7), (0, 0, -1), up, 0.08, ink, 15)
    label("SUITS", (2.30, 1.30, 4.9), (0, 0, 1), up, 0.05, ink, 12)


COLLISION = [("Fuselage", (-3.6, -1.57, -9.75), (3.6, 2.65, 9.5)), ("Belt", (-4.1, -0.9, -7.0), (4.1, 2.0, 6.3)), ("Cockpit", (-2.5, -1.45, -13.15), (2.5, 2.1, -9.75)), ("Nose", (-1.5, -1.2, -16.0), (1.5, 0.8, -13.15)),
             ("Boom", (-0.2, -0.55, -18.8), (0.2, -0.13, -16.0)), ("Engine", (-2.3, -1.2, 9.5), (2.3, 2.35, 13.0)), ("Drives", (-1.5, -0.95, 13.0), (1.5, 2.05, 15.4)),
             ("RingPort", (-4.75, 0.9, -5.25), (-3.6, 4.3, -3.75)), ("RingStbd", (3.6, 0.9, -5.25), (4.75, 4.3, -3.75)), ("RingCrown", (-2.6, 6.2, -5.25), (2.6, 7.25, -3.75)),
             ("RingShoulderPort", (-4.2, 4.3, -5.25), (-2.6, 6.4, -3.75)), ("RingShoulderStbd", (2.6, 4.3, -5.25), (4.2, 6.4, -3.75)), ("Dish", (-1.45, 3.35, -6.2), (1.45, 6.25, -4.6)), ("Mast", (-0.2, 2.6, -5.0), (0.2, 7.0, -3.2)),
             ("PetalLowL", (-5.45, 0.0, 12.3), (-1.5, 1.3, 15.4)), ("PetalLowR", (1.5, 0.0, 12.3), (5.45, 1.3, 15.4)), ("PetalHighL", (-4.4, 1.6, 12.3), (-1.1, 4.5, 15.4)), ("PetalHighR", (1.1, 1.6, 12.3), (4.4, 4.5, 15.4))]

if __name__ == "__main__":
    outside(), survey_ring(), tail(), rooms(), quarters(), laboratory(), preparation(), stations(), markings()
    with at(FWD):
        cockpit(hull, FWD)
    with at(AFT):
        portal(hull, AFT), airlock_room(), engineering_room()
    check(hull, DATA)
    check_walk([[(-0.05, -10.40), (0, -9.75), (0, -7.5), (0, -5.35), (0.0, -3.6), (1.45, -3.2), (1.45, 0.6), (0.3, 1.2), (0.3, 3.7), (-1.05, 3.7), (-4.0, 3.7)], [(0.0, -3.6), (-1.35, -3.65)], [(0.3, 3.7), (0.9, 5.1), (0.9, 5.95), (0.6, 7.2)]])
    write_scene("Eyebright", DATA["id"], COLLISION, (0.4, DECK, -7.5), (-0.86, 0.45, 2.15))
