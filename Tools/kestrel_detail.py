#!/usr/bin/env python3
"""Kestrel fittings: armour shells, exterior equipment and cabin detail (visual only, no colliders).

Writes Assets/Models/kestrel/*.obj (one merged mesh per material, to keep the draw calls of a ship that is spawned many
times low) and Scenes/Ships/KestrelDetail.tscn, which Kestrel.tscn instances as "Fittings".
Run from the repo root: python3 Tools/kestrel_detail.py, then import (godot --headless --import).
"""
import math
import os

import surfaces
from meshes import chamfered, loft, normal, write_obj

MODELS = "Assets/Models/kestrel"
SCENE = "Scenes/Ships/KestrelDetail.tscn"
HULL_TOP = 1.68      # the walked surface; docked crew walk it and the ramp aft of it
MATERIALS = {
    "paint": dict(rgb=(0.60, 0.61, 0.59), metallic=0.0, rough=0.45, plate=(1.3, 0.8), fasteners=True, wear=0.5, grime=0.5),
    "grey": dict(rgb=(0.33, 0.35, 0.37), metallic=0.1, rough=0.5, plate=(0.9, 0.6), fasteners=True, wear=0.5, grime=0.5),
    "trim": dict(rgb=(0.16, 0.17, 0.18), metallic=0.6, rough=0.42),
    "dark": dict(rgb=(0.05, 0.05, 0.055), metallic=0.3, rough=0.6),
    "metal": dict(rgb=(0.42, 0.40, 0.37), metallic=0.9, rough=0.35),
    "accent": dict(rgb=(0.85, 0.42, 0.10), rough=0.5, wear=0.6),
    "warn": dict(rgb=(0.90, 0.72, 0.10), rough=0.6, wear=0.6),
    "foil": dict(rgb=(0.80, 0.62, 0.32), metallic=0.8, rough=0.5, wear=0.0, grime=0.2, tile="foil"),
    "pad": dict(rgb=(0.95, 0.92, 0.84), rough=0.9, wear=0.0, grime=0.35, tile="fabric"),
    "vinyl": dict(rgb=(0.20, 0.18, 0.15), rough=0.6, wear=0.0, grime=0.25),
    "rubber": dict(rgb=(0.30, 0.30, 0.31), rough=0.8, wear=0.0, tile="rubber"),
    "red": dict(rgb=(0.62, 0.07, 0.05), rough=0.5),
}
parts = {}           # (group, material) -> faces
labels = []


# --- shapes ---------------------------------------------------------------------------------------------------------

def solid(sections, caps=(True, True)):
    """A loft whose every face points away from the middle of its own segment, whatever the winding or axis."""
    out = []
    for i, (a, b) in enumerate(zip(sections, sections[1:])):
        mid = [sum(p[k] for p in (*a, *b)) / (len(a) + len(b)) for k in range(3)]
        for f in loft([a, b], (caps[0] and i == 0, caps[1] and i == len(sections) - 2)):
            n = normal(f)
            if n:
                out.append(f if sum(n[k] * (f[0][k] - mid[k]) for k in range(3)) >= 0 else tuple(reversed(f)))
    return out


def turned(faces, axis):
    """Turns shapes built along Z to run along another axis (a rotation, so faces keep pointing out)."""
    if axis == "x":
        return [tuple((z, y, -x) for x, y, z in f) for f in faces]
    if axis == "y":
        return [tuple((x, z, -y) for x, y, z in f) for f in faces]
    return faces


def moved(faces, x, y, z):
    return [tuple((a + x, b + y, c + z) for a, b, c in f) for f in faces]


def box(cx, cy, cz, sx, sy, sz, c=0.01):
    """A box with every edge chamfered."""
    x, y, z = sx / 2, sy / 2, sz / 2
    c = min(c, 0.45 * min(x, y, z))
    return moved(solid([chamfered(x - c, y - c, c * 0.5, z), chamfered(x, y, c, z - c),
                        chamfered(x, y, c, c - z), chamfered(x - c, y - c, c * 0.5, -z)]), cx, cy, cz)


def circle(r, z, n, cx=0.0, cy=0.0):
    return [(cx + r * math.cos(math.tau * i / n), cy + r * math.sin(math.tau * i / n), z) for i in range(n)]


def cyl(x, y, z, r, length, axis="z", n=12, r2=None):
    """A cylinder or cone centred at a point; r2 is the radius at the + end."""
    return moved(turned(solid([circle(r if r2 is None else r2, length / 2, n), circle(r, -length / 2, n)]), axis), x, y, z)


def ring(x, y, z, r, width, depth, n=24):
    """A hoop around Z: outer radius r."""
    out = []
    for i in range(n):
        a, b = math.tau * i / n, math.tau * (i + 1) / n
        out += arc_block(x, y, a, b, [(z + width / 2, r), (z - width / 2, r)], depth)
    return out


def arc_block(cx, cy, a, b, profile, depth):
    """A curved plate from angle a to b around Z, through (z, outer radius) pairs."""
    def at(r, t, z):
        return (cx + r * math.cos(t), cy + r * math.sin(t), z)
    return solid([[at(r, a, z), at(r, b, z), at(r - depth, b, z), at(r - depth, a, z)] for z, r in profile])


def tube(points, r, n=8):
    """A round tube through points (its section faces the mean direction at each bend)."""
    sections = []
    for i, p in enumerate(points):
        q, s = points[max(i - 1, 0)], points[min(i + 1, len(points) - 1)]
        d = [s[k] - q[k] for k in range(3)]
        size = math.dist(q, s)
        d = [v / size for v in d]
        up = (0, 1, 0) if abs(d[1]) < 0.9 else (1, 0, 0)
        u = [d[1] * up[2] - d[2] * up[1], d[2] * up[0] - d[0] * up[2], d[0] * up[1] - d[1] * up[0]]
        size = math.hypot(*u)
        u = [v / size for v in u]
        v = [d[1] * u[2] - d[2] * u[1], d[2] * u[0] - d[0] * u[2], d[0] * u[1] - d[1] * u[0]]
        sections.append([tuple(p[k] + r * (math.cos(math.tau * j / n) * u[k] + math.sin(math.tau * j / n) * v[k]) for k in range(3)) for j in range(n)])
    return solid(sections)


def side(z, x0, x1, y0, y1, c=0.05):
    """A chamfered section between two x and two y values."""
    return chamfered((x1 - x0) / 2, (y1 - y0) / 2, min(c, 0.45 * (x1 - x0), 0.45 * (y1 - y0)), z, (x0 + x1) / 2, (y0 + y1) / 2)


def mirrored(faces):
    return [tuple((-x, y, z) for x, y, z in reversed(f)) for f in faces]


def add(group, material, faces, both=False):
    parts.setdefault((group, material), []).extend(faces + (mirrored(faces) if both else []))


def label(text, pos, yaw, size, color="0.1, 0.1, 0.11", far=70):
    labels.append((text, pos, yaw, size, color, far))


# --- exterior -------------------------------------------------------------------------------------------------------

def hatch(x, y, z, h, w, both=True):
    """A flush access door on a flank: dark gap, plate, hinges, handle."""
    add("ext", "dark", box(x, y, z, 0.02, h + 0.03, w + 0.03, 0.004), both)
    add("ext", "grey", box(x + 0.012, y, z, 0.02, h, w, 0.008), both)
    for dz in (-0.3, 0.3):
        add("ext", "metal", cyl(x + 0.026, y + h / 2, z + dz * w, 0.014, 0.1, "z", 8), both)
    add("ext", "metal", tube([(x + 0.01, y - h * 0.3, z - 0.07), (x + 0.055, y - h * 0.3, z - 0.055), (x + 0.055, y - h * 0.3, z + 0.055),
                              (x + 0.01, y - h * 0.3, z + 0.07)], 0.009, 6), both)


def rail(points, stand):
    """An EVA handrail with standoffs; stand is the offset back to the hull."""
    add("ext", "warn", tube(points, 0.016, 8), True)
    for p in points:
        add("ext", "trim", tube([p, tuple(p[k] + stand[k] for k in range(3))], 0.013, 6), True)


def quad(x, y, z):
    """An RCS quad on a flank: a chamfered block with nozzles up, down, forward and aft."""
    add("ext", "trim", solid([side(z + 0.2, x - 0.1, x + 0.02, y - 0.12, y + 0.12), side(z + 0.12, x - 0.1, x + 0.13, y - 0.16, y + 0.16),
                              side(z - 0.12, x - 0.1, x + 0.13, y - 0.16, y + 0.16), side(z - 0.2, x - 0.1, x + 0.02, y - 0.12, y + 0.12)]), True)
    for dy, dz, axis in ((0.19, 0, "y"), (-0.19, 0, "y"), (0, 0.2, "z"), (0, -0.2, "z")):
        out = dy + dz > 0
        # "turned" sends +Z to -Y, so a nozzle along Y opens the other way round
        flip = out if axis == "z" else not out
        add("ext", "metal", cyl(x + 0.06, y + dy, z + dz, 0.028 if flip else 0.05, 0.1, axis, 12, 0.05 if flip else 0.028), True)
        add("ext", "dark", cyl(x + 0.06, y + dy * 1.27, z + dz * 1.26, 0.042, 0.004, axis, 12), True)


def nose():
    add("ext", "paint", solid([side(-5.98, -2.3, 2.3, -1.02, -0.11, 0.2), side(-6.9, -2.3, 2.3, -1.16, -0.36, 0.24),
                               side(-7.55, -1.72, 1.72, -1.16, -0.6, 0.18), side(-8.12, -0.75, 0.75, -1.12, -0.84, 0.08)]))
    # Raised armour either side of a dark sensor spine, following the beak's slope
    add("ext", "grey", solid([[(0.34, top - 0.02, z), (b, top - 0.02, z), (b - 0.03, top + 0.03, z), (0.37, top + 0.03, z)]
                              for z, b, top in ((-6.15, 1.75, -0.152), (-6.88, 1.62, -0.352), (-7.5, 1.4, -0.585))]), True)
    add("ext", "dark", solid([[(-0.27, y - 0.02, z), (0.27, y - 0.02, z), (0.24, y + 0.015, z), (-0.24, y + 0.015, z)]
                              for z, y in ((-6.15, -0.152), (-6.9, -0.36), (-7.52, -0.6))]))
    # Sensor turret in the tip: housing, ball and windows
    add("ext", "trim", solid([side(-8.0, -0.5, 0.5, -1.17, -0.8, 0.06), side(-8.22, -0.42, 0.42, -1.13, -0.86, 0.05)]))
    add("ext", "dark", cyl(-0.18, -0.995, -8.24, 0.1, 0.08, n=20) + cyl(0.1, -0.96, -8.24, 0.055, 0.06, n=16) + cyl(0.27, -1.02, -8.24, 0.07, 0.06, n=16))
    add("ext", "metal", ring(-0.18, -0.995, -8.25, 0.118, 0.07, 0.02, 20) + ring(0.27, -1.02, -8.245, 0.085, 0.06, 0.016, 16))
    # Lower jaws flank the cannon and leave its line and the mining laser's clear
    add("ext", "grey", solid([side(-5.9, 0.95, 2.31, -1.595, -1.0, 0.05), side(-7.3, 0.95, 2.31, -1.595, -1.12, 0.08),
                              side(-7.48, 0.95, 2.2, -1.585, -1.14, 0.12), side(-7.95, 1.02, 1.45, -1.45, -1.18, 0.08)]), True)
    add("ext", "metal", cyl(0.6, -1.3, -7.3, 0.075, 0.55, n=16) + ring(0.6, -1.3, -7.5, 0.095, 0.08, 0.03, 16))
    add("ext", "trim", ring(0, -1.3, -7.45, 0.13, 0.22, 0.05, 16) + ring(0, -1.3, -7.75, 0.1, 0.06, 0.03, 16))
    # Cheeks, below the forward RCS packs
    add("ext", "paint", solid([side(-2.75, 2.2, 2.36, -1.38, -0.75, 0.04), side(-3.4, 2.2, 2.52, -1.46, -0.68, 0.1),
                               side(-5.5, 2.2, 2.48, -1.48, -0.68, 0.1), side(-6.35, 1.9, 2.2, -1.5, -0.85, 0.08)]), True)
    hatch(2.52, -1.08, -4.3, 0.42, 0.7)
    # Canopy: clamps along bow and sill
    for i in range(9):
        x = -2.0 + i * 0.5
        add("ext", "metal", box(x, 1.44, -4.31, 0.09, 0.05, 0.05, 0.008))


def flanks():
    outer = 2.74
    add("ext", "paint", solid([side(-2.55, 2.2, outer, 0.17, 1.29, 0.16), side(1.2, 2.2, outer, 0.17, 1.29, 0.16),
                               side(2.9, 2.2, 2.6, 0.22, 1.24, 0.12), side(3.95, 2.2, 2.37, 0.3, 1.12, 0.05)]), True)
    # Heat-exchanger mouth: raked lips around a recessed core
    add("ext", "dark", box(2.46, 0.73, -2.56, 0.42, 0.96, 0.05), True)
    for i in range(9):
        add("ext", "metal", box(2.47, 0.33 + i * 0.1, -2.62, 0.4, 0.012, 0.09, 0.003), True)
    add("ext", "grey", solid([side(-2.5, 2.2, 2.75, 1.16, 1.3, 0.03), side(-3.15, 2.2, 2.6, 1.17, 1.24, 0.02)]), True)
    add("ext", "grey", solid([side(-2.5, 2.2, 2.75, 0.16, 0.29, 0.03), side(-2.75, 2.2, 2.68, 0.19, 0.27, 0.02)]), True)
    add("ext", "grey", solid([[(2.66, 0.2, -2.5), (2.75, 0.24, -2.5), (2.75, 1.22, -2.5), (2.66, 1.26, -2.5)],
                              [(2.62, 0.22, -2.75), (2.67, 0.24, -2.75), (2.58, 1.2, -3.12), (2.53, 1.2, -3.12)]]), True)
    # Second layer of plates, a stripe and access doors on the sponson
    for z0, z1, y0, y1 in ((-2.35, -1.2, 0.36, 0.9), (-1.14, 0.1, 0.36, 0.9)):
        add("ext", "paint", box(outer + 0.008, (y0 + y1) / 2, (z0 + z1) / 2, 0.028, y1 - y0, z1 - z0, 0.01), True)
    add("ext", "accent", box(outer + 0.002, 1.03, -0.68, 0.012, 0.09, 3.5, 0.003), True)
    hatch(outer + 0.004, 0.62, 0.68, 0.5, 0.8)
    # EVA handrails above it, conduits in the gap below it
    rail([(2.36, 1.42, z) for z in (-3.7, -2.7, -1.7)], (-0.12, 0, 0))
    rail([(2.36, 1.42, z) for z in (0.6, 1.6, 2.6, 3.6)], (-0.12, 0, 0))
    add("ext", "metal", tube([(2.36, 0.08, -4.9), (2.36, 0.08, -0.2), (2.36, 0.2, 0.1)], 0.028), True)
    add("ext", "rubber", tube([(2.35, 0.0, -4.9), (2.35, 0.0, -0.3), (2.36, 0.17, 0.15)], 0.022), True)
    for i in range(7):
        add("ext", "trim", box(2.36, 0.04, -4.7 + i * 0.7, 0.09, 0.2, 0.05, 0.012), True)
    add("ext", "trim", box(2.36, 0.04, -4.98, 0.12, 0.24, 0.2, 0.03), True)
    # Lower flank: equipment under the wing and the aft quad
    hatch(2.335, -1.05, -1.2, 0.5, 0.9)
    hatch(2.335, -1.05, 1.4, 0.5, 1.1)
    for i in range(8):
        add("ext", "trim", box(2.35, -0.8 - i * 0.065, 3.2, 0.05, 0.03, 0.9, 0.006), True)
    add("ext", "dark", box(2.335, -1.03, 3.2, 0.02, 0.6, 1.0, 0.004), True)
    quad(2.4, -1.02, 4.9)
    # Fairing out to the engine cowls; the aft RCS pack above it stays clear
    add("ext", "grey", solid([side(5.2, 2.2, 2.35, -0.6, 0.62, 0.05), side(5.97, 2.0, 2.57, -0.72, 0.72, 0.14)]), True)


def wings():
    # Leading-edge root extension: the wing now grows out of the forward fuselage
    add("ext", "paint", solid([side(0.3, 2.2, 3.95, -0.585, -0.215, 0.05), side(-0.42, 2.2, 3.05, -0.54, -0.26, 0.05),
                               side(-1.6, 2.2, 2.68, -0.52, -0.28, 0.05), side(-3.6, 2.2, 2.31, -0.42, -0.38, 0.01)]), True)
    # Root blend over the old fillet
    def root(z, w, h):
        return [(2.2, -0.3, z), (2.3 + w, -0.27, z), (2.3 + w, -0.2, z), (2.3 + w * 0.45, -0.2 + h * 0.45, z), (2.33, -0.2 + h, z), (2.2, -0.2 + h, z)]
    add("ext", "paint", solid([root(5.3, 0.1, 0.06), root(4.8, 0.62, 0.41), root(4.0, 0.8, 0.41), root(1.0, 1.05, 0.42), root(-0.1, 0.6, 0.3), root(-1.7, 0.02, 0.03)]), True)
    # Trailing edge in two sections, with a gap between them
    for x0, x1 in ((2.75, 3.85), (3.92, 5.15)):
        add("ext", "grey", solid([side(4.74, x0, x1, -0.56, -0.24, 0.02), side(5.4, x0, x1 - 0.04, -0.425, -0.375, 0.01)]), True)
        add("ext", "metal", cyl((x0 + x1) / 2, -0.4, 4.77, 0.05, x1 - x0 - 0.2, "x", 10), True)
    # Tip fins: vertical radiators, canted outboard
    def fin(y, z0, z1, x, t):
        zc = 0.06
        return [(x - t, y, z0 + zc), (x, y, z0), (x + t, y, z0 + zc), (x + t, y, z1 - zc), (x, y, z1), (x - t, y, z1 - zc)]
    add("ext", "paint", solid([fin(-0.22, 1.5, 4.35, 5.5, 0.07), fin(0.95, 3.0, 4.6, 5.62, 0.035), fin(1.06, 3.25, 4.62, 5.63, 0.02)]), True)
    add("ext", "grey", solid([fin(-0.58, 2.3, 4.3, 5.5, 0.06), fin(-1.15, 3.3, 4.5, 5.56, 0.025)]), True)
    for i in range(7):      # heat-pipe ribs on both faces
        z = 2.75 + i * 0.22
        top = min(0.85, (z - 1.75) / 1.5 * 1.17 - 0.22)
        for s in (-1, 1):
            add("ext", "dark", tube([(5.51 + s * 0.072, -0.14, z), (5.6 + s * 0.045, top, z + 0.1)], 0.014, 6), True)
    add("ext", "accent", box(5.625, 0.98, 3.93, 0.075, 0.09, 1.1, 0.02), True)
    # Collars on the tip pods and a thruster in the tail
    for z in (0.5, 1.4, 4.0):
        add("ext", "metal", ring(5.5, -0.4, z, 0.255, 0.05, 0.03), True)
    add("ext", "trim", cyl(5.5, -0.4, 4.4, 0.23, 0.25, r2=0.13, n=20), True)
    add("ext", "metal", cyl(5.5, -0.4, 4.58, 0.05, 0.14, r2=0.09, n=16), True)
    add("ext", "dark", cyl(5.5, -0.4, 4.652, 0.078, 0.006, n=16), True)
    # Gun pods: pylon, tapered shroud, vents. The barrels stay clear.
    add("ext", "grey", solid([side(1.95, 3.1, 3.3, -0.84, -0.66, 0.05), side(1.4, 2.97, 3.43, -0.95, -0.55, 0.08),
                              side(0.0, 2.97, 3.43, -0.95, -0.55, 0.08), side(-0.42, 3.09, 3.31, -0.86, -0.64, 0.05)]), True)
    for i in range(6):
        add("ext", "dark", box(3.435, -0.75, 0.2 + i * 0.14, 0.01, 0.2, 0.06, 0.003), True)
    for z in (-0.6, -0.85, -1.1):
        add("ext", "metal", ring(3.2, -0.75, z, 0.078, 0.05, 0.02, 14), True)
    for z in (1.0, 2.8):     # walk-free zone marks on the wing
        add("ext", "accent", box(3.9, -0.183, z, 0.03, 0.006, 1.3, 0.001), True)


def engines():
    x = 1.6
    for a, b in ((-78, -30), (-25, 21), (26, 62)):
        steps = 4
        for i in range(steps):
            t = [math.radians(a + (b - a) * k / steps) for k in (i, i + 1)]
            add("ext", "paint", arc_block(x, 0, *t, [(5.98, 0.95), (6.12, 0.98), (7.0, 0.99), (7.45, 0.93), (7.62, 0.87)], 0.05), True)
    for a in (-50, -5, 42):   # latches across the petals' gaps
        t = math.radians(a)
        add("ext", "metal", box(x + 0.995 * math.cos(t), 0.995 * math.sin(t), 6.65, 0.05, 0.05, 0.2, 0.012), True)
    for a in (-27.5, 23.5):   # dark structure showing in the gaps
        t = [math.radians(a - 4), math.radians(a + 4)]
        add("ext", "dark", arc_block(x, 0, *t, [(6.0, 0.92), (7.5, 0.88)], 0.05), True)
    # Bell: hoops, coolant tubes, gimbal struts
    def bell(z):
        return 0.62 + 0.12 * (z - 7.95) / 0.7
    for i in range(28):     # the wall between them, seen from inside
        t = [math.tau * k / 28 for k in (i, i + 1)]
        add("ext", "dark", arc_block(x, 0, *t, [(7.95, 0.616), (8.62, 0.731)], 0.02), True)
    for z in (8.06, 8.2, 8.34, 8.48):
        add("ext", "metal", ring(x, 0, z, bell(z) + 0.025, 0.03, 0.04, 28), True)
    add("ext", "metal", ring(x, 0, 8.63, 0.775, 0.05, 0.05, 28), True)
    for i in range(20):
        t = math.tau * i / 20
        add("ext", "metal", tube([(x + (bell(z) + 0.006) * math.cos(t), (bell(z) + 0.006) * math.sin(t), z) for z in (7.93, 8.62)], 0.014, 5), True)
    # Tail shoulders carry the hull's edge down to the engines, outboard of the ramp
    add("ext", "grey", solid([side(5.97, 1.86, 2.27, 0.8, 1.48, 0.1), side(6.7, 1.92, 2.24, 0.72, 1.1, 0.08), side(7.25, 1.98, 2.16, 0.68, 0.84, 0.03)]), True)
    # Plumbing between hull and engines
    for y in (0.62, 0.5):
        add("ext", "foil", tube([(0.62, y, 6.02), (0.66, y + 0.12, 6.25), (0.8, y + 0.1, 6.5), (0.98, y - 0.02, 6.62)], 0.04, 10), True)
    for i in range(3):
        add("ext", "trim", box(0, -0.35 + i * 0.35, 7.51, 1.3, 0.05, 0.04, 0.01))


def pod():
    """The dorsal airlock as a raked sail: thin enough at the foot that nobody can step into it (the pod's own walls collide)."""
    def outline(y):
        t = (y - HULL_TOP) / (4.02 - HULL_TOP)
        w, front, c = 1.2 - 0.17 * t, 2.12 + 0.2 * t, 0.36 - 0.17 * t
        return [(w, 4.36), (w, front + c), (w - c, front), (c - w, front), (-w, front + c), (-w, 4.36)]
    inner = [(0.955, 4.36), (0.955, 2.62), (0.8, 2.44), (-0.8, 2.44), (-0.955, 2.62), (-0.955, 4.36)]
    for i in range(5):
        rows = []
        for y in (1.6, 4.02):
            o = outline(y)
            rows.append([(o[i][0], y, o[i][1]), (o[i + 1][0], y, o[i + 1][1]), (inner[i + 1][0], y, inner[i + 1][1]), (inner[i][0], y, inner[i][1])])
        add("ext", "paint", solid(rows))
    def cap(y, inset):
        o = outline(4.02)
        return [(x * (1 - inset), y, 3.4 + (z + (0.12 if z > 4 else 0) - 3.4) * (1 - inset)) for x, z in o]
    add("ext", "grey", solid([cap(4.03, -0.025), cap(4.1, -0.025), cap(4.22, 0.14)]))
    # Second armour layer: a front plate and side plates that follow the rake
    def lean(y0, y1, x0, x1):
        rows = []
        for y in (y0, y1):
            z = 2.12 + 0.2 * (y - HULL_TOP) / (4.02 - HULL_TOP)
            rows.append([(x0, y, z - 0.03), (x1, y, z - 0.03), (x1 + 0.02, y, z + 0.02), (x0 - 0.02, y, z + 0.02)])
        return solid(rows)
    add("ext", "grey", lean(1.82, 2.55, -0.66, 0.66) + lean(3.3, 3.86, -0.6, 0.6))
    add("ext", "dark", lean(2.62, 3.22, -0.5, 0.5))
    for i in range(5):
        add("ext", "metal", lean(2.68 + i * 0.11, 2.71 + i * 0.11, -0.47, 0.47))
    def flank(y0, y1, z0, z1, out=0.022):
        rows = []
        for y in (y0, y1):
            x = 1.2 - 0.17 * (y - HULL_TOP) / (4.02 - HULL_TOP)
            rows.append([(x - 0.02, y, z0 - 0.02), (x + out, y, z0), (x + out, y, z1), (x - 0.02, y, z1 + 0.02)])
        return solid(rows)
    add("ext", "grey", flank(1.85, 2.7, 2.72, 3.45) + flank(2.78, 3.85, 3.5, 4.25), True)
    add("ext", "accent", flank(2.72, 2.76, 2.72, 4.25, 0.012), True)
    # Hatch surround, clear of the opening and of the panel sliding behind it
    add("ext", "trim", box(0.84, 2.84, 4.385, 0.6, 2.25, 0.045, 0.012), True)
    add("ext", "warn", box(0.535, 2.75, 4.412, 0.035, 1.95, 0.012, 0.003), True)
    add("ext", "warn", box(0, 3.74, 4.412, 1.1, 0.035, 0.012, 0.003))
    rail([(0.8, 2.2, 4.5), (0.8, 2.8, 4.5), (0.8, 3.3, 4.5)], (0, 0, -0.1))
    # Mast on the roof (above anything walked): radome, blades, whips
    add("ext", "grey", solid([[(0.3, 4.2, 2.75), (0.18, 4.2, 2.5), (-0.18, 4.2, 2.5), (-0.3, 4.2, 2.75), (-0.3, 4.2, 3.6), (0.3, 4.2, 3.6)],
                             [(0.16, 4.5, 2.9), (0.1, 4.5, 2.78), (-0.1, 4.5, 2.78), (-0.16, 4.5, 2.9), (-0.16, 4.5, 3.4), (0.16, 4.5, 3.4)]]))
    add("ext", "dark", solid([[(p[0], 4.5 + h, 3.08 + p[1]) for p in ((r * math.cos(math.tau * i / 16), r * math.sin(math.tau * i / 16)) for i in range(16))]
                              for h, r in ((0, 0.13), (0.05, 0.16), (0.14, 0.15), (0.21, 0.1), (0.24, 0.03))]))
    add("ext", "metal", cyl(0.62, 4.62, 3.9, 0.012, 0.85, "y", 6) + cyl(-0.62, 4.5, 3.9, 0.012, 0.6, "y", 6))
    add("ext", "trim", cyl(0.62, 4.22, 3.9, 0.04, 0.1, "y", 10) + cyl(-0.62, 4.22, 3.9, 0.04, 0.1, "y", 10))


def topside():
    """Paint only on the walked surface: marks a millimetre proud of it."""
    for x in (-0.55, 0.55):
        add("ext", "warn", box(x, HULL_TOP, 5.2, 0.05, 0.003, 1.4, 0.0005))
    for i in range(5):
        add("ext", "warn", box(-0.36 + i * 0.18, HULL_TOP, 5.82, 0.09, 0.003, 0.1, 0.0005))
    for z in (-3.0, -0.6, 1.5):
        add("ext", "dark", cyl(1.4, HULL_TOP, z, 0.07, 0.003, "y", 16), True)
        add("ext", "accent", box(1.58, HULL_TOP, z, 0.03, 0.003, 1.5, 0.0005), True)


# --- interior -------------------------------------------------------------------------------------------------------

WALL = 1.6           # inner wall face; breach patches sit at 1.55, so padding stays behind that
CEILING = 1.2


def pillow(z0, z1, y0, y1, thick=0.042):
    """A quilted wall pad on the starboard wall."""
    e = 0.012
    def row(x, i):
        return [(x, y0 + i, z0 + i), (x, y0 + i, z1 - i), (x, y1 - i, z1 - i), (x, y1 - i, z0 + i)]
    return solid([row(WALL, e), row(WALL - thick * 0.6, e), row(WALL - thick, e + 0.03)], (False, True))


def pads(s, z0, z1, rows, columns):
    faces = []
    for y0, y1 in rows:
        for i in range(columns):
            w = (z1 - z0) / columns
            faces += pillow(z0 + i * w, z0 + (i + 1) * w, y0, y1)
    add("int", "pad", faces if s > 0 else mirrored(faces))


def switches(x, y, z, columns, rows, dx, dz, tilt=0.0):
    """Toggles on a horizontal panel; every third has a guard."""
    for i in range(columns):
        for j in range(rows):
            px, pz = x + (i - (columns - 1) / 2) * dx, z + (j - (rows - 1) / 2) * dz
            add("int", "metal", cyl(px, y + 0.005, pz, 0.009, 0.01, "y", 8) + tube([(px, y, pz), (px, y + 0.026, pz + (0.008 if (i + j) % 2 else -0.008))], 0.0035, 5))
            if (i * 2 + j) % 5 == 0:
                add("int", "red", box(px, y + 0.022, pz - 0.014, 0.02, 0.03, 0.006, 0.002))


def cabin():
    full = ((-0.86, -0.28), (-0.26, 0.32), (0.34, 0.92))
    for s in (-1, 1):
        pads(s, -1.2, 0.5, full, 3)
        pads(s, 2.72, 4.14, full, 3)
        for z0, z1 in ((0.72, 1.2), (1.8, 2.48)):      # either side of the wing access panel
            pads(s, z0, z1, full, 1)
        pads(s, 1.2, 1.8, ((0.42, 0.92),), 1)
        pads(s, 1.2, 1.8, ((-0.86, -0.42),), 1)
    pads(1, -3.44, -1.42, ((0.34, 0.92), (-0.16, 0.32)), 4)   # above the bunk
    for z in (-3.7, -1.3, 0.6, 2.6, 4.25):
        # Frame gussets with bolts, up in the corners
        gusset = [[(1.5, 1.08, z + d), (1.5, 0.84, z + d), (1.47, 0.84, z + d), (1.26, 1.05, z + d), (1.26, 1.08, z + d)] for d in (0.05, -0.05)]
        add("int", "trim", solid(gusset), True)
        for y, x in ((0.9, 1.485), (1.0, 1.43), (1.055, 1.32)):
            add("int", "metal", cyl(x, y, z + 0.055, 0.011, 0.012, "z", 6) + cyl(x, y, z - 0.055, 0.011, 0.012, "z", 6), True)
        for y in (-0.7, -0.2, 0.3):
            add("int", "metal", cyl(1.497, y, z, 0.012, 0.012, "x", 6), True)
    # Overhead: a cable tray between the light strips, clear of the hatch (2.1 m above the deck)
    add("int", "trim", box(0.24, 1.15, -0.55, 0.02, 0.1, 5.4, 0.004), True)
    for i in range(14):
        add("int", "trim", box(0, 1.115, -3.1 + i * 0.4, 0.48, 0.014, 0.05, 0.004))
    for x, r, m in ((-0.17, 0.028, "rubber"), (-0.1, 0.02, "metal"), (-0.05, 0.02, "red"), (0.02, 0.03, "rubber"), (0.1, 0.022, "rubber"), (0.165, 0.03, "metal")):
        add("int", m, tube([(x, 1.15, -3.3), (x, 1.15, 2.0), (x * 1.4, 1.17, 2.3)], r, 8))
    # Cable bundles under the ceiling corners, sagging between their clamps
    for k, (dx, dy, r) in enumerate(((0, 0, 0.018), (0.034, 0.012, 0.014), (0.012, 0.034, 0.014))):
        points = []
        for a, b in ((-3.6, -1.4), (-1.2, 0.5), (0.7, 2.5), (2.7, 4.15)):
            points += [(1.5 + dx, 1.0 + dy, a), (1.5 + dx, 0.985 + dy - 0.012 * k, (a + b) / 2), (1.5 + dx, 1.0 + dy, b)]
        add("int", "rubber", tube(points, r, 6), True)
    for z in (-2.9, -2.1, -0.8, -0.1, 1.2, 2.0, 3.1, 3.8):
        add("int", "trim", box(1.53, 1.01, z, 0.11, 0.09, 0.03, 0.01), True)
        add("int", "metal", box(1.335, 1.1, z, 0.24, 0.13, 0.025, 0.006), True)
    # Grab rails along the walls, drawn in tight
    for z0, z1 in ((-1.05, 0.35), (2.85, 4.0)):
        add("int", "warn", tube([(1.575, 0.33, z0), (1.51, 0.33, z0 + 0.05), (1.51, 0.33, z1 - 0.05), (1.575, 0.33, z1)], 0.013, 8), True)
    # Junction boxes and conduit drops
    for z in (0.35, 2.35):
        add("int", "trim", box(1.56, 0.66, z, 0.08, 0.26, 0.18, 0.012), True)
        add("int", "metal", tube([(1.56, 0.78, z), (1.56, 1.02, z), (1.42, 1.08, z)], 0.014, 8), True)
        add("int", "warn", box(1.518, 0.72, z, 0.006, 0.05, 0.12, 0.002), True)
    # Lockers: door gaps, louvres, hinges
    for z in (-2.97, -1.95):
        add("int", "dark", mirrored(box(1.219, 0, z, 0.006, 1.84, 0.86, 0.002)))
        add("int", "grey", mirrored(box(1.214, 0, z, 0.012, 1.8, 0.82, 0.004)))
        for i in range(6):
            add("int", "dark", mirrored(box(1.207, 0.62 + i * 0.035, z, 0.006, 0.014, 0.4, 0.002) + box(1.207, -0.8 + i * 0.035, z, 0.006, 0.014, 0.4, 0.002)))
    # Bunk: pillow, straps, under-bunk drawers
    add("int", "pad", box(1.24, -0.27, -3.28, 0.5, 0.1, 0.34, 0.04))
    for z in (-2.7, -1.9):
        add("int", "warn", box(1.22, -0.305, z, 0.72, 0.008, 0.05, 0.002))
    for z in (-2.87, -1.94):     # clear of the cockpit door sliding past the bunk's end
        add("int", "grey", box(1.24, -0.72, z, 0.7, 0.4, 0.9, 0.012))
        add("int", "metal", tube([(0.89, -0.66, z - 0.1), (0.865, -0.66, z - 0.09), (0.865, -0.66, z + 0.09), (0.89, -0.66, z + 0.1)], 0.008, 6))
    # Aft bulkhead: dogged reactor door, pipe valves
    for x0, y0, sx, sy in ((-0.4, 0.47, 1.02, 0.05), (-0.4, -0.97, 1.02, 0.05), (-0.875, -0.25, 0.05, 1.45), (0.075, -0.25, 0.05, 1.45)):
        add("int", "trim", box(x0, y0, 4.475, sx, sy, 0.05, 0.012))
    for y in (-0.7, -0.25, 0.2):
        for x in (-0.81, 0.01):
            add("int", "metal", box(x, y, 4.445, 0.1, 0.05, 0.03, 0.008))
    add("int", "metal", ring(-0.4, -0.25, 4.4, 0.16, 0.022, 0.022, 20) + cyl(-0.4, -0.25, 4.43, 0.03, 0.08)
        + box(-0.4, -0.25, 4.4, 0.29, 0.02, 0.016, 0.004) + box(-0.4, -0.25, 4.4, 0.02, 0.29, 0.016, 0.004))
    for x, y in ((-1.38, 0.45), (-1.2, -0.2)):
        add("int", "trim", cyl(x, y, 4.42, 0.075, 0.12, "y", 12))
        add("int", "red", ring(x, y, 4.32, 0.075, 0.016, 0.018, 16) + cyl(x, y, 4.345, 0.012, 0.06))
    # Stalk that carries the cabin's airlock panel
    add("int", "trim", box(0.55, 0.8, 2.89, 0.05, 0.8, 0.03, 0.008) + box(0.55, 1.18, 2.89, 0.16, 0.03, 0.1, 0.008))


def cockpit():
    # Doorway trim on the cockpit side (the door slides on the other)
    add("int", "trim", box(0.49, -0.05, -3.55, 0.07, 1.9, 0.045, 0.012), True)
    add("int", "trim", box(0, 0.94, -3.55, 1.05, 0.07, 0.045, 0.012))
    add("int", "warn", box(0.462, -0.05, -3.575, 0.012, 1.8, 0.008, 0.002), True)
    # Seat: shell, cushions, harness
    add("int", "trim", solid([side(-4.19, -0.32, 0.32, -0.56, 0.38, 0.08), side(-4.12, -0.26, 0.26, -0.5, 0.32, 0.08)]))
    for y0, y1 in ((-0.5, -0.27), (-0.25, -0.02), (0.0, 0.3)):
        add("int", "vinyl", solid([side(-4.3, -0.235, 0.235, y0, y1, 0.03), side(-4.325, -0.235, 0.235, y0, y1, 0.03), side(-4.345, -0.2, 0.2, y0 + 0.03, y1 - 0.03, 0.03)]))
    for z0, z1 in ((-4.88, -4.62), (-4.6, -4.34)):
        add("int", "vinyl", box(0, -0.525, (z0 + z1) / 2, 0.56, 0.05, z1 - z0, 0.02))
    for x in (-0.13, 0.13):
        add("int", "warn", solid([[(x - 0.024 + dx, y, z), (x + 0.024 + dx, y, z), (x + 0.024 + dx, y, z + 0.006), (x - 0.024 + dx, y, z + 0.006)]
                                  for dx, y, z in ((0, 0.36, -4.3), (0, 0.3, -4.352), (-x * 0.3, -0.1, -4.354), (-x * 0.75, -0.42, -4.352))]))
        add("int", "metal", box(x, 0.12, -4.358, 0.062, 0.045, 0.014, 0.004))
        add("int", "warn", box(x * 1.35, -0.496, -4.42, 0.21, 0.007, 0.045, 0.002))
    add("int", "metal", cyl(0, -0.455, -4.4, 0.036, 0.022, "y", 14))
    add("int", "red", cyl(0, -0.442, -4.4, 0.02, 0.01, "y", 12))
    for x in (-0.2, 0.2):
        add("int", "metal", box(x, -0.985, -4.6, 0.05, 0.03, 0.9, 0.008))
    # Side consoles: bezels round the lit panels, switch rows, knobs
    for s in (-1, 1):
        cx = s * 1.1
        for x, z, sx, sz in ((cx, -4.34, 0.5, 0.025), (cx, -4.86, 0.5, 0.025), (cx + 0.24, -4.6, 0.025, 0.54), (cx - 0.24, -4.6, 0.025, 0.54)):
            add("int", "trim", box(x, -0.388, z, sx, 0.02, sz, 0.005))
        add("int", "dark", box(s * 1.2, -0.386, -4.6, 0.2, 0.012, 0.48, 0.003))
        for i in range(5):       # keycaps over the lit panel: its glow shows only between them
            for j in range(10):
                add("int", "dark", box(s * (0.895 + i * 0.045), -0.385, -4.825 + j * 0.05, 0.039, 0.016, 0.044, 0.004))
        switches(s * 1.2, -0.38, -4.6, 4, 6, 0.045, 0.075)
        add("int", "vinyl", box(s * 1.05, -0.4, -4.17, 0.6, 0.04, 0.1, 0.015))
        # Cockpit side wall: conduits below the glass, a map pocket
        add("int", "rubber", tube([(s * 1.575, -0.2, -5.3), (s * 1.575, -0.2, -3.9)], 0.02) + tube([(s * 1.575, -0.26, -5.3), (s * 1.575, -0.26, -3.9)], 0.014))
        for z in (-5.1, -4.6, -4.1):
            add("int", "trim", box(s * 1.575, -0.23, z, 0.06, 0.13, 0.03, 0.008))
    # Console face: a switch plate left of the centre screen, a vent and labels plate low on the right
    add("int", "trim", box(-0.62, -0.42, -5.39, 0.6, 0.36, 0.03, 0.01))
    for i in range(8):
        for j in range(3):
            x, y = -0.85 + i * 0.065, -0.53 + j * 0.1
            add("int", "metal", cyl(x, y, -5.372, 0.01, 0.012, "z", 8) + tube([(x, y, -5.372), (x, y + (0.007 if (i * j) % 2 else -0.007), -5.345)], 0.0035, 5))
        add("int", "dark", box(-0.85 + i * 0.065, -0.265, -5.372, 0.045, 0.028, 0.012, 0.003))
    add("int", "trim", box(1.2, -0.7, -5.39, 0.5, 0.3, 0.03, 0.01))
    for i in range(7):
        add("int", "dark", box(1.2, -0.8 + i * 0.034, -5.373, 0.42, 0.014, 0.008, 0.003))
    # Glare shield on the console's top, arms behind the two side screens
    add("int", "vinyl", solid([side(-5.62, -1.5, 1.5, -0.1, -0.055, 0.015), side(-5.9, -1.5, 1.5, -0.1, -0.07, 0.01)]))
    for s in (-1, 1):
        add("int", "trim", tube([(s * 0.66, -0.1, -5.68), (s * 0.66, 0.06, -5.64)], 0.022, 10) + box(s * 0.66, -0.055, -5.68, 0.12, 0.03, 0.12, 0.01))
    # Overhead panel: bezel and a row of guarded switches, hanging down
    for z in (-4.52, -4.24):
        add("int", "trim", box(0, 1.322, z, 1.26, 0.024, 0.03, 0.006))
    add("int", "dark", box(0, 1.317, -4.32, 1.12, 0.01, 0.12, 0.003))
    for i in range(20):
        for z in (-4.475, -4.42):
            add("int", "dark", box(-0.5225 + i * 0.055, 1.316, z, 0.048, 0.014, 0.048, 0.004))
    for i in range(12):
        x = -0.5 + i * 0.09
        add("int", "metal", cyl(x, 1.315, -4.33, 0.01, 0.014, "y", 8) + tube([(x, 1.318, -4.33), (x, 1.292, -4.322 - 0.016 * (i % 2))], 0.0035, 5))
        if i % 4 == 1:
            add("int", "red", box(x, 1.297, -4.31, 0.024, 0.034, 0.007, 0.002))


# --- output ---------------------------------------------------------------------------------------------------------

def check():
    """The rules this ship's fittings must keep: nobody walks into them and they block no view, line or opening."""
    for (group, material), faces in parts.items():
        for x, y, z in (p for f in faces for p in f):
            at = f"{group}/{material} at {x:.2f}, {y:.2f}, {z:.2f}"
            if group == "ext":
                assert y >= -1.601, "below the belly: " + at
                on_pod = abs(x) < 1.3 and 2.05 < z < 4.55
                assert y <= HULL_TOP + 0.002 or on_pod, "above the walked hull top: " + at
                if abs(x) < 0.6 and z > 5.95:
                    assert y < HULL_TOP + 0.002 - math.tan(math.radians(30)) * (z - 5.95), "in the boarding ramp: " + at
                assert not (abs(x) < 0.5 and 4.3 < z < 4.7 and HULL_TOP + 0.01 < y < 3.7), "in the airlock doorway: " + at
                if z < -6.1:
                    assert y < 0.35 - 0.2516 * (-4.5 - z) + 0.01, "in the pilot's view over the sill: " + at
                    assert z > -8.35, "past the cannon's muzzle: " + at
            elif -3.4 < z < 4.3:
                assert abs(x) > 0.8 or y > 0.9 or (abs(x - 0.55) < 0.1 and y > 0.35), "in the aisle: " + at
                assert abs(x) > 0.45 or not 2.9 < z < 3.9, "in the ladder shaft: " + at


def main():
    nose(), flanks(), wings(), engines(), pod(), topside(), cabin(), cockpit()
    check()
    label("KESTREL", (2.772, 0.63, -1.77), 90, 0.2)
    label("KESTREL", (-2.772, 0.63, -1.77), -90, 0.2)
    label("HW  K-1", (2.772, 0.63, -0.52), 90, 0.3)
    label("HW  K-1", (-2.772, 0.63, -0.52), -90, 0.3)
    label("RESCUE\nOPEN HATCH AFT", (1.17, 2.28, 3.08), 90, 0.075, "0.85, 0.7, 0.1", 30)
    label("RESCUE\nOPEN HATCH AFT", (-1.17, 2.28, 3.08), -90, 0.075, "0.85, 0.7, 0.1", 30)
    label("DANGER  THRUSTER", (2.59, 0.45, 5.72), 80, 0.06, "0.85, 0.7, 0.1", 30)
    label("DANGER  THRUSTER", (-2.59, 0.45, 5.72), -80, 0.06, "0.85, 0.7, 0.1", 30)
    label("REACTOR\nNO ENTRY UNDER POWER", (-0.4, 0.2, 4.455), 180, 0.055, "0.85, 0.7, 0.1", 12)
    label("STOWAGE 1", (-1.2, 0.45, -2.97), 90, 0.05, "0.75, 0.75, 0.72", 12)
    label("STOWAGE 2", (-1.2, 0.45, -1.95), 90, 0.05, "0.75, 0.75, 0.72", 12)
    label("BUS A   BUS B   FUEL   RCS   ECS", (-0.62, -0.235, -5.373), 0, 0.02, "0.75, 0.75, 0.72", 6)

    os.makedirs(MODELS, exist_ok=True)
    used = {m for _, m in parts}
    ext, nodes = [], []
    for (group, material), faces in sorted(parts.items()):
        write_obj(f"{MODELS}/{group}_{material}.obj", faces)
        ext.append(f'[ext_resource type="ArrayMesh" path="res://{MODELS}/{group}_{material}.obj" id="{group}_{material}"]')
        far = 'visibility_range_end = 60.0\nvisibility_range_end_margin = 5.0\ncast_shadow = 0\n' if group == "int" else \
              "" if material in ("paint", "grey", "trim") else "cast_shadow = 0\n"
        nodes.append(f'[node name="{group.capitalize()}{material.capitalize()}" type="MeshInstance3D" parent="."]\n'
                     f'mesh = ExtResource("{group}_{material}")\nmaterial_override = SubResource("{material}")\n{far}')
    subs = []
    for m in sorted(used):
        body = surfaces.params(**MATERIALS[m], free_form=True)
        subs.append(f'[sub_resource type="ShaderMaterial" id="{m}"]\n' + "\n".join(f"{k} = {v}" for k, v in body.items()) + "\n")
    for i, (text, pos, yaw, size, color, far) in enumerate(labels):
        text = text.replace("\n", "\\n")
        nodes.append(f'[node name="Label{i}" type="Label3D" parent="."]\nposition = Vector3({pos[0]}, {pos[1]}, {pos[2]})\n'
                     f'rotation = Vector3(0, {math.radians(yaw):.5f}, 0)\nvisibility_range_end = {far}.0\ncast_shadow = 0\npixel_size = {size / 64:.6f}\n'
                     f'shaded = true\ndouble_sided = false\nalpha_cut = 1\nmodulate = Color({color}, 1)\ntext = "{text}"\nfont_size = 64\noutline_size = 0\n')
    resources = surfaces.ext_resources() + "\n".join(ext) + "\n"
    needed = "\n".join(line for line in resources.splitlines() if any(f'"{line.split(chr(34))[-2]}"' in s for s in subs + nodes))
    with open(SCENE, "w") as f:
        f.write(f"[gd_scene format=3]\n\n{needed}\n\n" + "\n".join(subs) + '\n[node name="KestrelDetail" type="Node3D"]\n\n' + "\n".join(nodes))
    print(f"{SCENE}: {len(nodes)} nodes, {sum(len(f) - 2 for faces in parts.values() for f in faces)} triangles")


if __name__ == "__main__":
    main()
