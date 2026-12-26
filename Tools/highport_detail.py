#!/usr/bin/env python3
"""Highport's fittings: shaped detail merged into a few .obj meshes per area (Assets/Models/highport), used by highport_scene.py.

Everything here is shown by MultiMeshInstance3D nodes, which MeshColliders.cs skips: fittings never collide. So the checks
keep them out of the clear zones and, below head height, off every floor a player can stand on.
"""
import math
import os
import random
import re

import meshes
import surfaces

MODELS = "Assets/Models/highport"
STEEL = dict(metallic=0.6, rough=0.42, wear=0.3, grime=0.4)
CASTERS = {"roof_radiator", "roof_steel", "rear_tank", "mouth_plate_a", "side_l_steel", "side_r_steel"}   # the rest is too flat to throw a shadow worth its draws
SURFACES = {
    "plate_a": dict(rgb=(0.56, 0.57, 0.58), metallic=0.1, rough=0.5, plate=(3.6, 2.6), fasteners=True, wear=0.3, grime=0.5),
    "plate_b": dict(rgb=(0.36, 0.38, 0.40), metallic=0.2, rough=0.5, plate=(3.0, 2.4), fasteners=True, wear=0.35, grime=0.5),
    "plate_c": dict(rgb=(0.13, 0.14, 0.15), metallic=0.3, rough=0.6, wear=0.3, grime=0.4),
    "steel": dict(rgb=(0.30, 0.32, 0.34), **STEEL),
    "pipe": dict(rgb=(0.50, 0.50, 0.48), **STEEL),
    "tank": dict(rgb=(0.68, 0.68, 0.66), metallic=0.1, rough=0.45, plate=(3.0, 2.0), wear=0.2, grime=0.55),
    "radiator": dict(rgb=(0.74, 0.74, 0.71), metallic=0.0, rough=0.4, plate=(1.0, 2.0), wear=0.05, grime=0.3),
    "yellow": dict(rgb=(0.72, 0.50, 0.08), metallic=0.1, rough=0.6, wear=0.5, grime=0.5),
    "red": dict(rgb=(0.50, 0.07, 0.05), metallic=0.1, rough=0.5, wear=0.3, grime=0.3),
    "paint": dict(rgb=(0.66, 0.66, 0.62), metallic=0.0, rough=0.75, wear=0.6, grime=0.7),
    "wall": dict(rgb=(0.47, 0.48, 0.48), metallic=0.05, rough=0.55, wear=0.2, grime=0.4),
    "grating": dict(rgb=(0.7, 0.7, 0.7), metallic=0.6, rough=0.8, tile="grating", wear=0.1),
}
GLOW = {   # name: colour, energy
    "win_hi": ((1.0, 0.84, 0.62), 1.3), "win_lo": ((1.0, 0.76, 0.50), 0.35), "lamp": ((1.0, 0.95, 0.86), 2.5),
    "glass": ((0.10, 0.32, 0.38), 0.12), "ui": ((0.35, 0.72, 0.82), 0.7), "ui_amber": ((0.95, 0.60, 0.22), 0.7), "booth": ((0.9, 0.80, 0.62), 0.22),
}
EXTERIOR = ("side_l", "side_r", "roof", "belly", "rear", "wing", "tower", "mouth", "ring_e", "ring_a")
parts = {}       # (area, material) -> [(points, normals or None)]
bounds = []      # (area, lo, hi) of every primitive
offsets = {}     # area -> translations of its repeats
labels = []


# ------------------------------------------------------------------------------------------------ shapes
def add(area, mat, faces, normals=None):
    pts = [p for f in faces for p in f]
    bounds.append((area, [min(p[i] for p in pts) for i in range(3)], [max(p[i] for p in pts) for i in range(3)]))
    parts.setdefault((area, mat), []).extend(zip(faces, normals or [None] * len(faces)))


def convex(area, mat, faces):
    """Adds a convex solid; each face is turned to point away from the middle."""
    pts = [p for f in faces for p in f]
    mid = [sum(p[i] for p in pts) / len(pts) for i in range(3)]
    out = []
    for f in faces:
        n = meshes.normal(tuple(f))
        if n:
            out.append(tuple(f) if sum(n[i] * (f[0][i] - mid[i]) for i in range(3)) > 0 else tuple(reversed(f)))
    add(area, mat, out)


def prism(area, mat, section, axis, a, b):
    """A convex 2D section (in the other two axes, in xyz order) extruded along axis from a to b."""
    def at(p, t):
        q = list(p)
        q.insert(axis, t)
        return tuple(q)
    n = len(section)
    convex(area, mat, [tuple(at(p, a) for p in section), tuple(at(p, b) for p in section)]
           + [(at(section[i], a), at(section[(i + 1) % n], a), at(section[(i + 1) % n], b), at(section[i], b)) for i in range(n)])


def block(area, mat, lo, hi):
    lo, hi = [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]
    prism(area, mat, [(lo[0], lo[1]), (hi[0], lo[1]), (hi[0], hi[1]), (lo[0], hi[1])], 2, lo[2], hi[2])


def pad(area, mat, axis, base, height, u0, u1, v0, v1, bevel=0.04):
    """A plate standing on a surface (normal along axis, signed height) with cut edges; no back face."""
    def at(u, v, t):
        q = [u, v]
        q.insert(axis, t)
        return tuple(q)
    b = min(bevel, 0.4 * (u1 - u0), 0.4 * (v1 - v0))
    top = base + height
    foot = [at(u, v, base) for u, v in ((u0, v0), (u1, v0), (u1, v1), (u0, v1))]
    edge = [at(u, v, top - math.copysign(min(b, abs(height)), height)) for u, v in ((u0, v0), (u1, v0), (u1, v1), (u0, v1))]
    head = [at(u, v, top) for u, v in ((u0 + b, v0 + b), (u1 - b, v0 + b), (u1 - b, v1 - b), (u0 + b, v1 - b))]
    ring = lambda a, c: [(a[i], a[(i + 1) % 4], c[(i + 1) % 4], c[i]) for i in range(4)]
    convex(area, mat, [tuple(head)] + ring(foot, edge) + ring(edge, head))


def _frame(d):
    size = math.sqrt(sum(v * v for v in d))
    w = [v / size for v in d]
    side = (0, 1, 0) if abs(w[1]) < 0.9 else (1, 0, 0)
    cross = lambda a, b: [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]
    u = cross(side, w)
    s = math.sqrt(sum(v * v for v in u))
    u = [v / s for v in u]
    return u, cross(w, u), w, size


def lathe(area, mat, profile, at, direction, n=16):
    """A round part: (radius, distance along direction) points, walked with the outside on the right; smooth around."""
    u, v, w, _ = _frame(direction)
    faces, normals = [], []
    for (r0, h0), (r1, h1) in zip(profile, profile[1:]):
        size = math.hypot(r1 - r0, h1 - h0)
        nr, nh = (h1 - h0) / size, (r0 - r1) / size
        for k in range(n):
            ring = [(math.cos(2 * math.pi * j / n), math.sin(2 * math.pi * j / n)) for j in (k, k + 1)]
            corners = [(r0, h0, ring[0]), (r0, h0, ring[1]), (r1, h1, ring[1]), (r1, h1, ring[0])]
            if r0 < 1e-6:
                corners.pop(1)
            elif r1 < 1e-6:
                corners.pop(2)
            faces.append(tuple(tuple(at[i] + r * (c * u[i] + s * v[i]) + h * w[i] for i in range(3)) for r, h, (c, s) in corners))
            normals.append(tuple(tuple(nr * (c * u[i] + s * v[i]) + nh * w[i] for i in range(3)) for _, _, (c, s) in corners))
    add(area, mat, faces, normals)


def pipe(area, mat, points, r, n=8):
    """A pipe through points; each run reaches r past its ends, which closes the corners."""
    for p, q in zip(points, points[1:]):
        w, size = _frame([b - a for a, b in zip(p, q)])[2:]
        lathe(area, mat, [(0, -r), (r * 0.8, -r), (r, -r * 0.6), (r, size + r * 0.6), (r * 0.8, size + r), (0, size + r)], p, w, n)


def beam(area, mat, p, q, w):
    """A square bar between two points."""
    u, v, _, _ = _frame([b - a for a, b in zip(p, q)])
    end = lambda c: [tuple(c[i] + w / 2 * (a * u[i] + b * v[i]) for i in range(3)) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    a, b = end(p), end(q)
    convex(area, mat, [tuple(a), tuple(b)] + [(a[i], a[(i + 1) % 4], b[(i + 1) % 4], b[i]) for i in range(4)])


def truss(area, mat, p, q, across, up, bays, chord=0.14, web=0.08):
    """A box truss from p to q; across and up are its width and height vectors."""
    at = lambda t, a, b: tuple(p[i] + (q[i] - p[i]) * t + across[i] * a + up[i] * b for i in range(3))
    corners = ((-0.5, 0), (0.5, 0), (0.5, 1), (-0.5, 1))
    for c in corners:
        beam(area, mat, at(0, *c), at(1, *c), chord)
    for k in range(bays + 1):
        for i in range(4):
            a, b = corners[i], corners[(i + 1) % 4]
            beam(area, mat, at(k / bays, *a), at(k / bays, *b), web)
            if k < bays:
                beam(area, mat, at(k / bays, *(a if k % 2 else b)), at((k + 1) / bays, *(b if k % 2 else a)), web)


def railing(area, p, q, up=1.1, pitch=2.0):
    """A handrail 1.1 m high along p-q: people-sized, so it gives the hull its scale."""
    length = math.dist(p, q)
    n = max(1, round(length / pitch))
    lift = lambda c, h: (c[0], c[1] + h, c[2])
    for h in (up, up * 0.5):
        pipe(area, "yellow" if h == up else "steel", [lift(p, h), lift(q, h)], 0.03, 5)
    for k in range(n + 1):
        c = tuple(a + (b - a) * k / n for a, b in zip(p, q))
        beam(area, "steel", c, lift(c, up), 0.05)


def ladder(area, x, z, y0, y1, along, out):
    """A caged ladder; along is the axis (0 or 2) its rungs run in, out the signed distance to the cage's back."""
    def at(s, o, y):
        return (x + s, y, z + o) if along == 0 else (x + o, y, z + s)
    for s in (-0.25, 0.25):
        beam(area, "steel", at(s, 0, y0), at(s, 0, y1), 0.06)
    for k in range(int((y1 - y0) / 0.3)):
        beam(area, "steel", at(-0.25, 0, y0 + 0.15 + k * 0.3), at(0.25, 0, y0 + 0.15 + k * 0.3), 0.03)
    hoop = [(-0.25, 0), (-0.4, 0.4 * out), (-0.22, out), (0.22, out), (0.4, 0.4 * out), (0.25, 0)]
    for k in range(int((y1 - y0 - 2.3) / 1.2) + 1):
        for a, b in zip(hoop, hoop[1:]):
            beam(area, "yellow", at(*a, y0 + 2.3 + k * 1.2), at(*b, y0 + 2.3 + k * 1.2), 0.035)
    for s, o in hoop[1:5]:
        beam(area, "yellow", at(s, o, y0 + 2.3), at(s, o, y1), 0.03)


def label(name, text, pos, rot, height, color=(0.8, 0.8, 0.77), shaded=True):
    labels.append((name, text, pos, rot, height, color, shaded))


def plating(area, axis, base, sign, region, existing, seed, cell=(3.4, 2.2)):
    """Covers a flat hull face with plates of mixed height, louvres and hatches, leaving out whatever already stands on it."""
    rnd = random.Random(seed)
    u_axis, v_axis = [i for i in range(3) if i != axis]
    reach = sorted((base + sign * 0.02, base + sign * 0.6))
    taken = [(lo[u_axis], hi[u_axis], lo[v_axis], hi[v_axis]) for _, lo, hi in existing if lo[axis] < reach[1] and hi[axis] > reach[0]]

    def fill(u0, u1, v0, v1):
        if any(u0 < b and u1 > a and v0 < d and v1 > c for a, b, c, d in taken):
            if max(u1 - u0, v1 - v0) < 1.5:
                return
            if u1 - u0 > v1 - v0:
                m = (u0 + u1) / 2
                fill(u0, m, v0, v1), fill(m, u1, v0, v1)
            else:
                m = (v0 + v1) / 2
                fill(u0, u1, v0, m), fill(u0, u1, m, v1)
            return
        w, h = u1 - u0, v1 - v0
        if min(w, h) < 0.3 or rnd.random() < 0.10:
            return
        g = 0.04
        mat = rnd.choices(("plate_a", "plate_b", "plate_c"), (60, 32, 8))[0]
        t = sign * rnd.choice((0.05, 0.08, 0.12, 0.2))
        pad(area, mat, axis, base, t, u0 + g, u1 - g, v0 + g, v1 - g)
        kind = rnd.random()
        if min(w, h) < 1.0 or kind > 0.42:
            return
        cu, cv = (u0 + u1) / 2, (v0 + v1) / 2
        if kind < 0.12:      # louvred vent
            pad(area, "plate_c", axis, base + t, sign * 0.05, cu - 0.4 * w, cu + 0.4 * w, cv - 0.36 * h, cv + 0.36 * h)
            n = max(3, int(h * 0.7 / 0.24))
            for k in range(n):
                c = cv - 0.33 * h + 0.66 * h * k / (n - 1)
                pad(area, "steel", axis, base + t, sign * 0.09, cu - 0.38 * w, cu + 0.38 * w, c - 0.045, c + 0.045, 0)
        elif kind < 0.22:    # hatch with a rim, hinges and a grab bar
            r = min(w, h) * 0.36
            pad(area, "steel", axis, base + t, sign * 0.07, cu - r, cu + r, cv - r, cv + r, 0.06)
            pad(area, "plate_a", axis, base + t, sign * 0.12, cu - r + 0.09, cu + r - 0.09, cv - r + 0.09, cv + r - 0.09, 0.05)
            pad(area, "yellow", axis, base + t, sign * 0.2, cu - 0.2, cu + 0.2, cv - 0.03, cv + 0.03, 0)
        elif kind < 0.32:    # equipment boxes joined by a conduit
            for s in (-1, 1):
                a, b = rnd.uniform(0.12, 0.2) * w, rnd.uniform(0.15, 0.3) * h
                pad(area, rnd.choice(("plate_b", "steel", "plate_c")), axis, base + t, sign * rnd.uniform(0.15, 0.4), cu + s * 0.25 * w - a, cu + s * 0.25 * w + a, cv - b, cv + b, 0.06)
            pad(area, "pipe", axis, base + t, sign * 0.1, cu - 0.3 * w, cu + 0.3 * w, cv - 0.05, cv + 0.05, 0.03)
        else:                # a second layer
            pad(area, "plate_a", axis, base + t, sign * 0.06, u0 + 0.16 * w, u1 - 0.3 * w, v0 + 0.14 * h, v1 - 0.14 * h)

    (u0, u1), (v0, v1) = region
    v = v0
    while v < v1 - 0.3:
        dv = min(rnd.uniform(0.6, 1.3) * cell[1], v1 - v)
        u = u0
        while u < u1 - 0.3:
            du = min(rnd.uniform(0.5, 1.5) * cell[0], u1 - u)
            fill(u, u + du, v, v + dv)
            u += du
        v += dv


def windows(area, axis, base, sign, u_range, v, seed, size=(0.42, 0.6), pitch=0.9):
    """A row of small framed windows with people behind some of them; u runs along the lower free axis unless size says otherwise."""
    rnd = random.Random(seed)
    a, b = u_range
    along = 2 if axis == 0 else 0
    def slab(mat, t, u0, u1, v0, v1, bevel=0.02):
        pad(area, mat, axis, base, sign * t, *((v0, v1, u0, u1) if along == 2 else (u0, u1, v0, v1)), bevel)
    slab("plate_c", 0.22, a - 0.2, b + 0.2, v - 0.18, v + size[1] + 0.18)
    n = int((b - a) / pitch)
    for k in range(n):
        u = a + (k + 0.5) * (b - a) / n
        slab("steel", 0.25, u - size[0] / 2 - 0.05, u + size[0] / 2 + 0.05, v - 0.05, v + size[1] + 0.05, 0)
        mat = rnd.choices(("win_hi", "win_lo", "plate_c"), (25, 40, 35))[0]
        slab(mat, 0.26, u - size[0] / 2, u + size[0] / 2, v, v + size[1], 0)


# ------------------------------------------------------------------------------------------------ exterior
def exterior(skin):
    hull = [b for b in skin if "Ring" not in b[0]]
    for sx, area in ((-1, "side_l"), (1, "side_r")):
        x = lambda v: sx * v
        plating(area, 0, x(27.35), sx, ((4.5, 19.0), (-56.8, 6.8)), hull + [("letters", [-99, 15.1, -24], [99, 18.2, -6.4]), ("gantry", [-99, 9.3, -60], [99, 9.9, 9])], 11 + sx)
        plating(area, 0, x(27.35), sx, ((0.9, 2.2), (-56.8, 6.8)), hull, 21 + sx, (1.4, 3.0))
        for z in range(-57, 5, 8):       # corner fairings in 8 m lengths with a flange at each joint
            z1 = min(z + 7.9, 5.6)
            prism(area, "plate_a", [(x(26.6), 19.05), (x(28.3), 19.05), (x(28.9), 19.6), (x(28.9), 20.2), (x(27.7), 21.0), (x(26.6), 21.0)], 2, z, z1)
            prism(area, "plate_b", [(x(26.6), -2.75), (x(27.4), -2.75), (x(28.6), -1.55), (x(28.6), 0.2), (x(27.9), 0.85), (x(26.6), 0.85)], 2, z, z1)
            prism(area, "steel", [(x(26.5), 18.95), (x(28.35), 18.95), (x(29.0), 19.55), (x(29.0), 20.25), (x(27.75), 21.1), (x(26.5), 21.1)], 2, z1 - 0.14, z1 + 0.08)
            prism(area, "steel", [(x(26.5), -2.85), (x(27.45), -2.85), (x(28.7), -1.6), (x(28.7), 0.25), (x(27.95), 0.95), (x(26.5), 0.95)], 2, z1 - 0.14, z1 + 0.08)
        # service gantry on the belt, 1.1 m wide
        block(area, "grating", (x(27.95), 9.66, -56), (x(29.05), 9.72, 6))
        for s in (27.95, 29.05):
            block(area, "steel", (x(s) - 0.04, 9.52, -56), (x(s) + 0.04, 9.74, 6))
        railing(area, (x(29.05), 9.72, -56), (x(29.05), 9.72, 6))
        for z in range(-55, 7, 4):
            beam(area, "steel", (x(27.4), 9.5, z), (x(29.05), 9.5, z), 0.12)
            beam(area, "steel", (x(27.5), 8.3, z), (x(29.0), 9.45, z), 0.09)
        ladder(area, x(28.35), -25.2, 0.9, 9.6, 2, 0.75 * sx)
        ladder(area, x(29.1), -4.2, 9.8, 21.0, 2, 0.75 * sx)
        # pipe gallery on standoffs outside the ribs
        for k, (y, r, m) in enumerate(((4.75, 0.17, "pipe"), (5.25, 0.24, "tank"), (5.8, 0.17, "steel"), (6.25, 0.1, "yellow"), (6.55, 0.1, "pipe"))):
            end = 5.0 - k * 0.5
            pipe(area, m, [(x(27.4), y, -56.2 + k * 0.4), (x(28.2), y, -56.2 + k * 0.4), (x(28.2), y, end), (x(27.4), y, end)], r, 10)
        for z in range(-54, 5, 4):
            block(area, "steel", (x(27.35), 4.5, z - 0.08), (x(28.0), 6.75, z + 0.08))
            for y, r in ((4.75, 0.17), (5.25, 0.24), (5.8, 0.17), (6.4, 0.24)):
                block(area, "plate_c", (x(27.95), y - r - 0.05, z - 0.13), (x(28.2 + r + 0.05), y + r + 0.05, z + 0.13))
        # radiator bank: thin fins between the old ones, headers and feed lines
        for k in range(48):
            z = -37.8 + k * 0.245
            block(area, "radiator", (x(27.7), 11.25, z - 0.02), (x(27.92), 16.75, z + 0.02))
        for y in (11.0, 17.0):
            pipe(area, "pipe", [(x(27.95), y, -38.3), (x(27.95), y, -25.7)], 0.16, 10)
        pipe(area, "pipe", [(x(27.95), 11.0, -38.3), (x(27.95), 9.95, -38.3), (x(27.4), 9.95, -38.3)], 0.12)
        pipe(area, "pipe", [(x(27.95), 17.0, -25.7), (x(27.95), 18.2, -25.7), (x(27.4), 18.2, -25.7)], 0.12)
        for z in (-54.2, -23.0, -5.6):
            windows(area, 0, x(27.35), sx, (z, z + (14 if z < -50 else 10)), 10.35, int(z) + sx)
        # name board, standing off the ribs
        pad(area, "plate_c", 0, x(27.35), sx * 0.66, 15.25, 18.1, -23.9, -6.5, 0.12)
        label(f"Name{'L' if sx < 0 else 'R'}", "VEYRA HIGHPORT", (x(28.03), 16.68, -15.2), (0, sx * math.pi / 2, 0), 1.4)
        label(f"Bay{'L' if sx < 0 else 'R'}", "BAY 01", (x(27.57), 8.2, -54.0 if sx < 0 else -53.5), (0, sx * math.pi / 2, 0), 1.0)
        # trusses carrying the outboard solar wings
        for z in (-43.5, -20.5):
            truss("roof", "steel", (x(28.6), 19.7, z), (x(44.6), 20.35, z), (0, 0, 1.4), (0, 0.85, 0), 7)
            beam("roof", "steel", (x(27.9), 18.5, z), (x(33.0), 19.8, z), 0.2)
        for z in (-48, -40, -33.6, -20, -9):
            lathe(area, "steel", [(0.2, 0), (0.2, 0.3), (0.34, 0.35), (0.34, 0.5), (0, 0.5)], (x(28.5), 0.5, z), (sx, 0, 0), 10)

    # Roof: plating, walkways with rails, tall radiator wings at the back edge.
    plating("roof", 1, 20.35, 1, ((-26, 26), (-55.5, 3.8)), hull + [("walk", [-4.9, 20, -57], [-3.5, 22, 4])], 31, (6.0, 5.4))
    block("roof", "grating", (-4.75, 20.62, -55), (-3.65, 20.68, 3.6))
    railing("roof", (-4.75, 20.68, -55), (-4.75, 20.68, 3.6))
    for sx in (-1, 1):
        railing("roof", (sx * 26.5, 21.0, -56), (sx * 26.5, 21.0, 4.5))
        for k in range(3):
            x0 = sx * (9.0 + k * 4.6)
            a, b = min(x0, x0 + sx * 4.3), max(x0, x0 + sx * 4.3)
            pad("roof", "radiator", 2, -56.3, 0.1, a, b, 22.4, 34.5, 0.03)
            pad("roof", "radiator", 2, -56.3, -0.1, a, b, 22.4, 34.5, 0.03)
            for y in range(23, 35):
                block("roof", "steel", (a, y - 0.03, -56.44), (b, y + 0.03, -56.16))
            for e in (a, b):
                block("roof", "steel", (e - 0.06, 22.2, -56.5), (e + 0.06, 34.7, -56.1))
            for c in (a + 0.7, b - 0.7):
                beam("roof", "steel", (c, 20.35, -55.2), (c, 23.6, -56.1), 0.16)
                beam("roof", "steel", (c, 20.35, -56.3), (c, 22.4, -56.3), 0.2)
        pipe("roof", "pipe", [(sx * 8.4, 20.5, -56.3), (sx * 8.4, 22.1, -56.3), (sx * 22.8, 22.1, -56.3)], 0.17, 10)
        pipe("roof", "pipe", [(sx * 23.2, 20.5, -56.3), (sx * 23.2, 34.9, -56.3), (sx * 9.0, 34.9, -56.3)], 0.12)
    truss("roof", "steel", (0, 22.4, -46.0), (0, 22.4, -11.0), (3.4, 0, 0), (0, 1.3, 0), 10, 0.16, 0.09)

    # Belly: plating, domed tank ends, crossing pipes.
    plating("belly", 1, -2.35, -1, ((-26.4, 26.4), (-56.5, 6.5)), hull, 41, (8.0, 7.0))
    for sx in (-1, 1):
        for zc in (-38.0, -18.0):
            for e in (-1, 1):
                lathe("belly", "tank", [(0.95 * math.cos(a), 0.6 * math.sin(a)) for a in (0, 0.35, 0.7, 1.05, 1.35)] + [(0, 0.6)], (sx * 12.0, -3.55, zc + e * 6.0), (0, 0, e), 18)
                pipe("belly", "pipe", [(sx * 12.0, -3.55, zc + e * 6.5), (sx * 12.0, -3.55, zc + e * 7.2), (sx * 12.0, -2.4, zc + e * 7.2)], 0.12)
        for k in range(4):
            pipe("belly", "pipe" if k % 2 else "steel", [(sx * (16.2 + k * 0.45), -2.95, -55), (sx * (16.2 + k * 0.45), -2.95, 5)], 0.13)
        for z in range(-53, 5, 5):
            block("belly", "steel", (sx * 15.9, -3.15, z - 0.12), (sx * 17.9, -2.35, z + 0.12))
    truss("belly", "steel", (0, -4.7, -50), (0, -4.7, 0), (3.6, 0, 0), (0, 1.25, 0), 14, 0.18, 0.1)

    # Hangar rear: plating, the tank farm on the free east half, ducts over the wing on the west half.
    plating("rear", 2, -57.4, -1, ((2.9, 26.5), (-1.8, 18.8)), hull, 51)
    plating("rear", 2, -57.4, -1, ((-26.5, -2.9), (7.0, 18.8)), hull, 52)
    for k, x in enumerate((11.6, 17.0, 22.4)):
        dome = [(2.1 * math.sin(a), 1.3 - 1.3 * math.cos(a)) for a in (0, 0.4, 0.8, 1.2, math.pi / 2)]
        lathe("rear", "tank", dome + [(r, 14.6 - h) for r, h in reversed(dome)], (x, 1.0, -60.4), (0, 1, 0), 28)
        for y in (3.4, 8.3, 13.2):
            lathe("rear", "steel", [(2.1, 0), (2.17, 0.02), (2.17, 0.33), (2.1, 0.35)], (x, y, -60.4), (0, 1, 0), 28)
            for s in (-1, 1):
                beam("rear", "steel", (x + s * 1.9, y + 0.17, -59.4), (x + s * 1.2, y + 0.17, -57.3), 0.22)
        lathe("rear", "steel", [(0.9, 0), (0.9, 0.9), (0.4, 0.9), (0.4, 1.6), (0, 1.6)], (x, 1.7, -60.4), (0, -1, 0), 14)
        pipe("rear", "pipe", [(x, 15.4, -60.4), (x, 16.6, -60.4), (x, 16.6, -57.5)], 0.18, 10)
        pipe("rear", "yellow", [(x, 0.3, -60.4), (x, 0.3, -58.2), (7.4, 0.3, -58.2), (7.4, 0.3 + k * 0.01, -57.3)], 0.14)
        label(f"Tank{k}", ("LOX 1", "LOX 2", "H2O")[k], (x, 11.5, -62.53), (0, math.pi, 0), 0.7, (0.12, 0.12, 0.12))
    block("rear", "grating", (8.8, 8.86, -63.6), (25.2, 8.92, -62.6))
    for z in (-63.6, -62.6):
        block("rear", "steel", (8.8, 8.72, z - 0.05), (25.2, 8.94, z + 0.05))
    railing("rear", (8.8, 8.92, -63.6), (25.2, 8.92, -63.6))
    for x in (8.9, 14.3, 19.7, 25.1):
        beam("rear", "steel", (x, 8.75, -63.6), (x, 8.75, -57.4), 0.14)
        beam("rear", "steel", (x, 8.7, -62.8), (x, 5.4, -57.4), 0.14)
    ladder("rear", 9.4, -62.4, -0.5, 8.8, 0, -0.75)
    for k in range(4):
        pipe("rear", ("tank", "pipe", "steel", "pipe")[k], [(-25.0, 9.0 + k * 0.75, -58.0), (-8.0 - k * 0.7, 9.0 + k * 0.75, -58.0), (-8.0 - k * 0.7, 7.0, -58.0)], 0.26 - k * 0.03, 12)
    for x in (-23, -18, -13):
        block("rear", "steel", (x - 0.1, 8.6, -58.35), (x + 0.1, 11.7, -57.4))
    windows("rear", 2, -57.4, -1, (-25.0, -9.0), 14.0, 5)
    windows("rear", 2, -57.4, -1, (-25.0, -9.0), 16.2, 6)

    # Wing: plating on every open face, a rail round the roof, window rows.
    block("wing", "plate_b", (-41.4, -0.8, -57.75), (-27.4, 6.9, -57.45))
    plating("wing", 2, -57.45, 1, ((-41.2, -27.6), (-0.6, 6.7)), hull, 61, (3.4, 3.4))
    plating("wing", 1, 6.9, 1, ((-40.9, -7.0), (-84.3, -58.4)), hull, 62, (6.0, 5.0))
    plating("wing", 1, 6.9, 1, ((-40.9, -7.5), (-100.4, -84.4)), hull, 63, (6.0, 5.0))
    plating("wing", 0, -41.4, -1, ((-0.7, 6.8), (-100.4, -57.6)), hull, 64, (3.4, 3.4))
    plating("wing", 2, -100.6, -1, ((-41.2, -7.6), (-0.7, 6.8)), hull, 65, (3.4, 3.4))
    plating("wing", 0, -7.4, 1, ((-0.7, 6.8), (-100.4, -86.2)), hull, 66, (3.4, 3.4))
    railing("wing", (-40.8, 6.9, -57.8), (-40.8, 6.9, -87.5))
    railing("wing", (-40.6, 6.9, -100.4), (-7.6, 6.9, -100.4))
    windows("wing", 2, -57.45, 1, (-40.4, -28.4), 4.4, 7)
    windows("wing", 2, -57.45, 1, (-40.4, -28.4), 1.6, 8)
    for y in (-0.9, 6.95):       # bevelled edge along the west and south walls
        block("wing", "steel", (-41.75, y - 0.22, -100.95), (-41.35, y + 0.22, -57.4))
        block("wing", "steel", (-41.75, y - 0.22, -100.95), (-7.3, y + 0.22, -100.55))

    # Tower: plating, rails on the roof, a ladder up the front.
    plating("tower", 0, 6.8, 1, ((-0.7, 14.3), (-85.8, -72.5)), hull, 71, (2.4, 1.8))
    plating("tower", 0, -6.8, -1, ((7.4, 14.3), (-85.8, -72.5)), hull, 72, (2.4, 1.8))
    plating("tower", 2, -85.9, -1, ((-6.7, 6.7), (-0.7, 9.3)), hull, 73, (2.4, 1.8))
    plating("tower", 2, -72.4, 1, ((-6.7, 6.7), (4.8, 14.3)), hull, 74, (2.4, 1.8))
    for a, b in (((-6.3, -85.3), (6.3, -85.3)), ((6.3, -85.3), (6.3, -72.9)), ((6.3, -72.9), (-6.3, -72.9)), ((-6.3, -72.9), (-6.3, -85.3))):
        railing("tower", (a[0], 15.1, a[1]), (b[0], 15.1, b[1]))
    ladder("tower", 4.6, -72.1, 4.6, 15.6, 0, 0.75)
    for sx in (-1, 1):               # cut corners up the tower's edges
        for z in (-86.0, -72.3):
            block("tower", "steel", (sx * 6.62, 7.3 if sx < 0 else -0.8, z - 0.14), (sx * 6.98, 9.4 if z < -80 else 14.4, z + 0.14))
    windows("tower", 2, -85.9, -1, (-5.6, 5.6), 2.3, 9)

    # Mouth: sloped visor, lower lip, cheeks, all clear of the approach lane.
    for k in range(6):
        a, b = -26.4 + k * 8.8, -26.4 + (k + 1) * 8.8 - 0.1
        prism("mouth", "plate_a", [(20.36, 4.4), (21.7, 7.2), (21.7, 9.9), (20.7, 11.3), (20.1, 11.3), (19.76, 9.6)], 0, a, b)
        prism("mouth", "plate_b", [(-2.36, 7.0), (-3.4, 7.2), (-3.2, 9.6), (-2.0, 11.0), (-1.1, 11.0), (-0.45, 9.6)], 0, a, b)
        prism("mouth", "steel", [(20.36, 4.3), (21.8, 7.15), (21.8, 9.95), (20.75, 11.42), (20.05, 11.42), (19.76, 9.8)], 0, b - 0.1, b + 0.2)
        prism("mouth", "steel", [(-2.36, 6.9), (-3.5, 7.2), (-3.3, 9.65), (-2.0, 11.12), (-1.05, 11.12), (-0.42, 9.8)], 0, b - 0.1, b + 0.2)
    railing("mouth", (-26, 21.7, 9.7), (26, 21.7, 9.7))
    for sx in (-1, 1):
        x = lambda v: sx * v
        for y0, y1 in ((-2.6, 0.8), (6.8, 11.3), (12.8, 21.2)):
            prism("mouth", "plate_a", [(x(27.6), 5.8), (x(28.9), 6.8), (x(28.9), 9.4), (x(28.0), 10.8), (x(27.0), 10.8), (x(26.8), 9.8)], 1, y0, y1)
            for y in (y0, y1):
                prism("mouth", "steel", [(x(27.6), 5.7), (x(29.0), 6.75), (x(29.0), 9.45), (x(28.05), 10.92), (x(26.95), 10.92), (x(26.7), 9.8)], 1, y - 0.08, y + 0.08)
        for y in (2.0, 5.0, 8.5, 10.6, 13.2):    # clamp housings up the pillar face
            pad("mouth", "plate_c", 2, 9.6, 0.32, min(x(25.5), x(26.15)), max(x(25.5), x(26.15)), y - 0.45, y + 0.45, 0.1)
            lathe("mouth", "steel", [(0.2, 0), (0.2, 0.42), (0.12, 0.46), (0, 0.46)], (x(25.82), y, 9.6), (0, 0, 1), 12)
        label(f"Mouth{sx}", "01", (x(27.5), 17.0, 10.83), (0, 0, 0), 0.75)

    mullions(skin)
    docking_rings()
    for k, (area, p, d) in enumerate(FLOODS):
        u = _frame(d)[2]
        lathe(area, "plate_c", [(0, -0.45), (0.22, -0.45), (0.38, 0.0), (0.38, 0.12), (0.33, 0.12), (0.33, 0.02)], p, d, 12)
        lathe(area, "lamp", [(0.33, 0.03), (0, 0.03)], p, d, 12)
        for s in (-0.3, 0.3):
            beam(area, "steel", (p[0], p[1], p[2] + s), (FLOOD_FEET[k][0], FLOOD_FEET[k][1], FLOOD_FEET[k][2] + s), 0.08)


def mullions(skin):
    """Splits the long lit slabs of the outer hull into panes 0.5 m wide."""
    for name, lo, hi in skin:
        if "Ring" in name or "Frame" in name or not re.search("Win(?!g)|Strip(?!e)|Slit", name):
            continue
        size = [b - a for a, b in zip(lo, hi)]
        thin, long = size.index(min(size)), size.index(max(size))
        n = max(2, round(size[long] / 0.52))
        for k in range(n + 1):
            a, b = list(lo), list(hi)
            a[thin], b[thin] = a[thin] - 0.03, b[thin] + 0.03
            c = lo[long] + size[long] * k / n
            a[long], b[long] = c - 0.035, c + 0.035
            block("tower" if name.startswith(("Tower", "Rear")) else "wing" if name.startswith(("Wing", "Cabin")) else "side_l" if lo[0] < 0 else "side_r", "plate_c", a, b)


# Lamps on short arms that graze the hull: (area, position, direction), and where each arm is fixed.
FLOODS = [
    ("side_l", (-31.0, 10.6, 4.0), (0.10, -0.02, -1)), ("side_l", (-31.0, 18.6, -4.5), (0.13, -0.18, -1)),
    ("side_l", (-31.0, 10.6, -31.0), (0.10, 0.0, -1)), ("side_r", (31.0, 18.6, -4.5), (-0.13, -0.18, -1)),
    ("rear", (25.6, 18.2, -62.5), (-0.75, -0.6, 0.18)), ("wing", (-43.4, 6.4, -60.0), (0.10, -0.12, -1)),
    ("belly", (-24.0, -6.0, 4.0), (0.35, 0.12, -1)), ("wing", (-34.0, 8.6, -54.5), (0.0, -0.75, -0.6)),
]
FLOOD_FEET = [(-29.0, 10.7, 4.0), (-28.8, 19.8, -4.5), (-29.0, 10.7, -31.0), (28.8, 19.8, -4.5), (25.6, 18.6, -57.4), (-41.4, 6.6, -60.0), (-24.0, -2.4, 4.0), (-34.0, 6.9, -57.6)]


def docking_rings():
    """Joint collars, service pipes, rails and docking collars for both rings (sizes as in highport_scene.py)."""
    def collar(area, at, out, r):
        """A docking port: thick ring, seal, twelve latches."""
        lathe(area, "plate_a", [(r * 1.25, -0.9), (r * 1.25, 0.1), (r * 1.12, 0.25), (r * 0.8, 0.25), (r * 0.8, -0.2), (0, -0.2)], at, out, 24)
        lathe(area, "plate_c", [(r * 1.02, 0.25), (r * 1.02, 0.36), (r * 0.9, 0.36), (r * 0.9, 0.25)], at, out, 24)
        u, v, w, _ = _frame(out)
        for k in range(12):
            a = k * math.pi / 6
            c = [at[i] + r * 1.22 * (math.cos(a) * u[i] + math.sin(a) * v[i]) for i in range(3)]
            beam(area, "steel", [c[i] - 0.5 * w[i] for i in range(3)], [c[i] + 0.42 * w[i] for i in range(3)], 0.2)

    for area, (cx, cy, cz), radius, segs, thick, depth, berths, flat, reach in (
            ("ring_e", (-7.0, -8.0, -25.0), 36.0, 24, 1.6, 2.2, (0.5236, 2.6180, 3.6652, 5.7596), True, 4.75),
            ("ring_a", (-24.0, 6.0, -104.0), 14.0, 20, 1.8, 3.2, (0.7854, 2.3562, 3.9270, 5.4978), False, 4.5)):
        def at(a, r, h):
            c, s = r * math.cos(a), r * math.sin(a)
            return (cx + c, cy + h, cz + s) if flat else (cx + c, cy + s, cz + h)
        step = 2 * math.pi / segs
        for k in range(segs):
            a = (k + 0.5) * step
            half = 0.4 / radius
            r0, r1, h = radius - thick / 2 - 0.45, radius + thick / 2 + 0.5, depth / 2 + 0.28
            c = 0.35
            outline = [(r0 + c, -h), (r1 - c, -h), (r1, -h + c), (r1, h - c), (r1 - c, h), (r0 + c, h), (r0, h - c), (r0, -h + c)]
            ends = [[at(a + s * half, r, q) for r, q in outline] for s in (-1, 1)]
            convex(area, "plate_a", [tuple(ends[0]), tuple(ends[1])] + [(ends[0][i], ends[0][(i + 1) % 8], ends[1][(i + 1) % 8], ends[1][i]) for i in range(8)])
            # the chords' ends meet inside the collars
            b = a + step
            for r, q, w, m in ((radius + 0.45, depth / 2 + 0.18, 0.12, "pipe"), (radius + 0.1, depth / 2 + 0.14, 0.08, "steel"),
                               (radius - 0.4, -depth / 2 - 0.16, 0.12, "tank")):
                pipe(area, m, [at(a, r, q), at(b, r, q)], w)
            chord = 2 * radius * math.sin(step / 2)
            for q in ((-1, 1) if not flat else (-1,)):     # panes in the long windows
                for j in range(int(chord * 0.62 / 0.8) + 1):
                    m = a + step / 2 + math.atan((-chord * 0.31 + j * 0.8) / radius)
                    beam(area, "plate_c", at(m, radius - 0.6, q * (depth / 2 + 0.09)), at(m, radius + 0.55, q * (depth / 2 + 0.09)), 0.09)
            for t in (0.25, 0.5, 0.75):          # equipment on the segment's face
                m = a + step * t
                r, sag = radius * math.cos(step / 2) / math.cos(step * (t - 0.5)), 0.22
                beam(area, "plate_c" if t == 0.5 else "plate_b", at(m, r - 0.55, depth / 2 + 0.05), at(m, r + 0.2, depth / 2 + 0.05), sag * 2)
        for a in berths:
            out = [q - p for p, q in zip(at(a, 0, 0), at(a, 1, 0))]
            collar(area, at(a, radius + thick / 2 + reach + 0.5, 0), out, 0.9)
            for s in (-1, 1):                    # braces from the ring to the clamp head
                for h in (-0.8, 0.8):
                    beam(area, "steel", at(a + s * 2.2 / radius, radius + thick / 2, h), at(a, radius + thick / 2 + 3.5, h * 0.7), 0.16)
    for ang in (0.5236, 1.0472, 2.0944, 4.7124, 5.2360, 5.7596):     # braces beside the equatorial ring's posts
        x, z = -7.0 + 36.0 * math.cos(ang), -25.0 + 36.0 * math.sin(ang)
        for s in (-1, 1):
            beam("ring_e", "steel", (x + s * 4.0 * math.sin(ang), -7.0, z - s * 4.0 * math.cos(ang)), (x, -2.6, z), 0.2)


# ------------------------------------------------------------------------------------------------ interior
def container(lo, hi):
    """Corrugated sides, corner posts and castings around a plain box."""
    (x0, y0, z0), (x1, y1, z1) = lo, hi
    for x in (x0, x1):
        for z in (z0, z1):
            block("cargo", "steel", (x - 0.05, y0, z - 0.05), (x + 0.05, y1, z + 0.05))
            for y in (y0 + 0.02, y1 - 0.14):
                block("cargo", "plate_c", (x - 0.08, y, z - 0.08), (x + 0.08, y + 0.14, z + 0.08))
    for axis, faces, span in ((0, (x0, x1), (z0, z1)), (2, (z0, z1), (x0, x1))):
        for s, f in zip((-1, 1), faces):
            n = int((span[1] - span[0] - 0.3) / 0.32)
            for k in range(n):
                c = span[0] + 0.3 + (span[1] - span[0] - 0.6) * k / (n - 1)
                u, v = (c - 0.07, c + 0.07), (y0 + 0.16, y1 - 0.16)
                pad("cargo", "plate_b", axis, f, s * 0.05, *((*v, *u) if axis == 0 else (*u, *v)), 0.03)


def hangar(offsets_z):
    offsets["bay"] = [(0, 0, z) for z in offsets_z]
    bay, wall = "bay", "hangar"
    for sx in (-1, 1):
        x = lambda v: sx * v
        rnd = random.Random(80 + sx)
        # one bay: a column at z 0 and the wall 5 m to either side of it
        for s in (-1, 1):
            block(bay, "plate_b", (x(24.42), 0.0, s * 0.3), (x(25.0), 13.9, s * 0.36))
        for y in range(1, 9):
            block(bay, "plate_b", (x(24.46), y * 1.05 + 0.4, -0.3), (x(24.62), y * 1.05 + 0.45, 0.3))
        block(bay, "steel", (x(24.34), 0.0, -0.55), (x(25.0), 0.06, 0.55))
        for s in (-1, 1):
            prism(bay, "plate_b", [(x(24.42), 0.06), (x(24.42), 0.5), (x(24.42) + 0.02 * sx, 0.5)], 2, s * 0.36, s * 0.52)
            for u in (24.4, 24.55):
                lathe(bay, "plate_c", [(0.03, 0), (0.03, 0.05), (0, 0.05)], (x(u), 0.06, s * 0.45), (0, 1, 0), 6)
        prism(bay, "plate_b", [(x(24.62), 16.35), (x(23.0), 17.25), (x(24.62), 17.25)], 2, -0.2, 0.2)
        for z0, z1 in ((-4.96, -2.78), (-2.68, -0.5), (0.5, 2.68), (2.78, 4.96)):
            pad(bay, "wall", 0, x(25.0), -sx * 0.09, 0.62, 4.7, z0, z1, 0.03)     # lower wall, behind the handrail
            for y0, y1 in ((6.1, 7.4), (9.8, 11.0), (12.4, 14.0)):
                pad(bay, "wall", 0, x(25.0), -sx * 0.17, y0, y1, z0, z1, 0.03)
        for y in (5.75, 9.6, 12.2):
            for s in (-1, 1):
                block(bay, "steel", (x(24.78), y, s * 0.42), (x(25.0), y + 0.1, s * 5.0))
        # cable tray with cables, and the round duct under the catwalk
        for u in (24.42, 24.8):
            block(bay, "steel", (x(u) - 0.02, 5.5, -5), (x(u) + 0.02, 5.66, 5))
        for k in range(20):
            block(bay, "steel", (x(24.42), 5.5, k * 0.5 - 5), (x(24.8), 5.53, k * 0.5 - 4.96))
        for k in range(5):
            pipe(bay, ("plate_c", "plate_c", "red", "plate_c", "steel")[k], [(x(24.48 + k * 0.065), 5.57 + (k % 2) * 0.02, -5), (x(24.48 + k * 0.065), 5.57 + (k % 2) * 0.02, 5)], 0.03, 6)
        lathe(bay, "pipe", [(0.42, 0), (0.42, 10)], (x(24.08), 13.3, -5), (0, 0, 1), 14)
        for k in range(4):
            lathe(bay, "steel", [(0.42, 0), (0.47, 0), (0.47, 0.08), (0.42, 0.08)], (x(24.08), 13.3, k * 2.5 - 3.8), (0, 0, 1), 14)
        for z in (-2.6, 2.6):                    # a grille in the duct's flank
            pad(bay, "plate_c", 0, x(23.68), -sx * 0.06, 13.08, 13.5, z - 0.5, z + 0.5, 0.02)
        # equipment that differs along the wall
        for z in (-46.5, -37.0, -21.5, -16.2, -8.0, -4.0, 2.6):
            w, h = rnd.uniform(0.5, 1.0), rnd.uniform(1.0, 1.9)
            pad(wall, rnd.choice(("plate_a", "plate_b")), 0, x(24.91), -sx * 0.32, 1.25, 1.25 + h, z - w, z + w, 0.03)
            pad(wall, "plate_c", 0, x(24.59), -sx * 0.02, 1.4, 1.75, z - w * 0.7, z - w * 0.2, 0.01)
            pad(wall, "yellow", 0, x(24.59), -sx * 0.02, 1.2 + h * 0.8, 1.2 + h * 0.8 + 0.12, z + w * 0.3, z + w * 0.7, 0.01)
            for s in (-0.3, 0.0, 0.3):
                pipe(wall, "steel", [(x(24.8), 1.25 + h, z + s * w), (x(24.8), 5.5, z + s * w)], 0.035, 6)
        for z in (-12.8, 4.6):                   # fire point
            pad(wall, "red", 0, x(24.91), -sx * 0.3, 1.2, 2.1, z - 0.4, z + 0.4, 0.03)
            lathe(wall, "red", [(0, 0), (0.3, 0), (0.3, 0.12), (0.1, 0.12), (0.1, 0.2), (0, 0.2)], (x(24.9), 2.6, z), (-sx, 0, 0), 16)
        ladder(wall, x(24.45), -52.1, 0.4, 13.6, 2, -0.8 * sx)
        # crane runway hung from the ceiling beams
        for y0, y1, w in ((15.42, 15.5, 0.24), (15.5, 15.9, 0.05), (15.9, 15.98, 0.24)):
            block(wall, "yellow", (x(22.5) - w, y0, -54.5), (x(22.5) + w, y1, 5.5))
        for z in offsets_z:
            block(wall, "steel", (x(22.5) - 0.12, 15.98, z - 0.12), (x(22.5) + 0.12, 17.25, z + 0.12))
        # back wall: columns, panels, a duct riser
        for c in (4.4, 9.5, 14.6, 19.7):
            block("hangar_b", "plate_b", (x(c) - 0.3, 5.45, -55.0), (x(c) + 0.3, 17.6, -54.55))
            for s in (-0.3, 0.3):
                block("hangar_b", "steel", (x(c) + s - 0.04, 5.45, -55.0), (x(c) + s + 0.04, 17.6, -54.42))
        for c, w in ((2.1, 4.9), (7.15, 4.9), (12.2, 4.9), (17.25, 4.9)):
            pad("hangar_b", "wall", 2, -55.0, 0.09, min(x(c), x(c + w)), max(x(c), x(c + w)), 0.62, 4.7, 0.03)
        for c in (4.9, 10.0, 15.1, 20.2):
            for y0, y1 in ((5.5, 7.3), (7.4, 10.6), (10.7, 13.8), (13.9, 17.0)):
                if c > 5 or y0 > 11 or y1 < 7.4:
                    pad("hangar_b", "wall", 2, -55.0, 0.1, min(x(c), x(c + 4.3)), max(x(c), x(c + 4.3)), y0, y1, 0.04)
        pipe("hangar_b", "pipe", [(x(12), 17.0, -54.1), (x(12), 11.8, -54.1), (x(24.0), 11.8, -54.1)], 0.4, 16)

    # traffic booth over the corridor door
    prism("hangar_b", "plate_b", [(7.3, -55.0), (7.3, -53.9), (7.9, -53.5), (8.2, -53.5), (8.2, -55.0)], 0, -7.2, 7.2)
    prism("hangar_b", "plate_b", [(10.4, -55.0), (10.4, -53.0), (10.9, -53.0), (11.3, -53.6), (11.3, -55.0)], 0, -7.2, 7.2)
    prism("hangar_b", "booth", [(8.2, -55.0), (8.2, -53.62), (10.4, -53.12), (10.4, -55.0)], 0, -7.0, 7.0)
    for k in range(9):
        c = -7.0 + k * 1.75
        beam("hangar_b", "plate_c", (c, 8.15, -53.56), (c, 10.45, -53.06), 0.13)
    for k in range(6):                           # controllers' desks and screens seen through the glass
        c = -5.8 + k * 2.2
        block("hangar_b", "plate_c", (c, 8.2, -53.7), (c + 1.5, 8.75, -53.45))
        block("hangar_b", "ui", (c + 0.15, 8.5, -53.45), (c + 0.6, 8.68, -53.44))
    label("Booth", "HANGAR CONTROL", (0, 7.59, -53.68), (0.588, 0, 0), 0.32)

    # ceiling: lattice webs under the beams, bridge crane, lamp louvres
    offsets["truss"] = [(0, 0, z) for z in offsets_z]
    beam("truss", "plate_b", (-23.0, 16.2, 0), (23.0, 16.2, 0), 0.22)
    for k in range(20):
        a, b = -23.0 + k * 2.3, -23.0 + (k + 1) * 2.3
        beam("truss", "steel", (a, 16.2 if k % 2 else 17.3, 0), (b, 17.3 if k % 2 else 16.2, 0), 0.12)
    for z in (-47.2, -45.6):
        block("crane", "yellow", (-22.7, 14.35, z - 0.2), (22.7, 15.3, z + 0.2))
        for k in range(22):
            block("crane", "steel", (-22 + k * 2.1, 14.4, z - 0.24), (-21.94 + k * 2.1, 15.25, z + 0.24))
    for sx in (-1, 1):
        block("crane", "plate_c", (sx * 22.2, 14.9, -48.2), (sx * 22.8, 15.42, -44.6))
    block("crane", "plate_b", (8.0, 15.3, -47.6), (11.0, 15.85, -45.2))
    lathe("crane", "steel", [(0, 0), (0.32, 0), (0.32, 1.8), (0, 1.8)], (8.6, 14.95, -46.4), (1, 0, 0), 14)
    for s in (-0.14, 0.14):
        pipe("crane", "plate_c", [(9.5 + s, 14.9, -46.4), (9.5 + s, 11.2, -46.4)], 0.02, 5)
    block("crane", "yellow", (9.2, 10.4, -46.65), (9.8, 11.2, -46.15))
    pipe("crane", "steel", [(9.5, 10.4, -46.4), (9.5, 9.9, -46.4), (9.75, 9.7, -46.4), (9.75, 9.95, -46.4)], 0.05, 6)
    label("Crane", "SWL 40 t", (0.05, 14.82, -45.39), (0, 0, 0), 0.38, (0.08, 0.08, 0.08))
    for x in (-16.0, 0.0, 16.0):
        for k in range(48):
            block("lamps", "steel", (x - 0.56, 17.7, -54 + k * 1.25), (x + 0.56, 17.84, -53.96 + k * 1.25))
        for k in range(12):                      # solid cover plates split the strip into 3.7 m fixtures
            block("lamps", "plate_b", (x - 0.7, 17.62, -51.5 + k * 5.0), (x + 0.7, 17.82, -50.2 + k * 5.0))

    # Floor: 2 cm at most, like the older markings. The pad's own face is 5 cm up.
    top = 0.056
    def paint_box(m, x0, x1, z0, z1, y=0.012):
        pad("floor", m, 1, 0.0 if y < 0.05 else 0.05, y if y < 0.05 else y - 0.05, x0, x1, z0, z1, 0)
    for s in (-1, 1):
        paint_box("yellow", min(s * 7.4, s * 7.7), max(s * 7.4, s * 7.7), -33.6, -16.4, top)
        paint_box("yellow", -7.7, 7.7, -25.15 + s * 8.45, -24.85 + s * 8.45, top)
        paint_box("paint", min(s * 1.2, s * 5.4), max(s * 1.2, s * 5.4), -25.08, -24.92, top)
        for k in range(26):                      # hatched keep-clear lane by the handrails
            c = -52 + k * 2.2
            prism("floor", "yellow", [(s * 17.9, c), (s * 18.05, c), (s * 18.65, c + 0.6), (s * 18.5, c + 0.6)], 1, 0.0, 0.012)
        for u in (17.75, 18.75):
            paint_box("yellow", min(s * u, s * (u + 0.1)), max(s * u, s * (u + 0.1)), -53.0, 6.0)
        for k in range(15):
            paint_box("paint", s * 10.5 - 0.6, s * 10.5 - 0.45, -53 + k * 4, -51 + k * 4)
        paint_box("plate_c", s * 12.6 - 0.35, s * 12.6 + 0.35, -40, 5.5, 0.008)          # service trench covers
        for k in range(18):
            paint_box("steel", s * 12.6 - 0.33, s * 12.6 + 0.33, -39.9 + k * 2.5, -37.6 + k * 2.5, 0.014)
    for k in range(40):
        a, b = 2 * math.pi * k / 40, 2 * math.pi * (k + 0.96) / 40
        prism("floor", "paint", [(r * math.cos(t), -25 + r * math.sin(t)) for r, t in ((5.6, a), (5.85, a), (5.85, b), (5.6, b))], 1, 0.05, top)
    for x in range(-22, 23, 4):                  # flush tie-downs
        for z in range(-50, 6, 6):
            if abs(x) > 8.5 or abs(z + 25) > 10:
                lathe("floor", "plate_c", [(0.16, 0), (0.15, 0.012), (0, 0.012)], (x, 0, z), (0, 1, 0), 8)
                paint_box("steel", x - 0.12, x + 0.12, z - 0.025, z + 0.025, 0.02)
    label("PadNumber", "01", (0, 0.06, -20.6), (-math.pi / 2, 0, 0), 3.0, (0.62, 0.62, 0.58))
    label("PadNumberAft", "01", (0, 0.06, -29.4), (-math.pi / 2, math.pi, 0), 3.0, (0.62, 0.62, 0.58))
    label("FloorSlow", "KEEP CLEAR", (0, 0.022, -47.5), (-math.pi / 2, 0, 0), 0.9, (0.62, 0.62, 0.58))

    for lo, hi in (((21.0, 0, -47.0), (24.5, 2.6, -43.0)), ((21.5, 2.75, -46.4), (24.0, 4.4, -43.6)), ((21.0, 0, -42.0), (24.5, 2.6, -38.0)),
                   ((-24.5, 0, -38.0), (-21.0, 2.6, -34.0)),
                   ((-23.5, 0, -52.0), (-21.5, 2, -50.0)), ((-23.5, 0, -49.5), (-21.5, 2, -47.5)), ((-23.5, 2, -52.0), (-21.5, 4, -50.0))):   # last three: ConcourseBuilder's crates
        container(lo, hi)
    for sx in (-1, 1):                           # domed ends and straps on the wall tanks
        for e, z in ((-1, -31.0), (1, -25.4)):
            lathe("cargo", "tank", [(0.9 * math.cos(a), 0.3 * math.sin(a)) for a in (0, 0.4, 0.8, 1.2)] + [(0, 0.3)], (sx * 23.5, 1.35, z), (0, 0, e), 18)
        for z in (-30.2, -28.2, -26.2):
            lathe("cargo", "steel", [(0.9, 0), (0.94, 0), (0.94, 0.12), (0.9, 0.12)], (sx * 23.5, 1.35, z), (0, 0, 1), 20)
        pipe("cargo", "pipe", [(sx * 23.5, 2.2, -28.2), (sx * 23.5, 2.7, -28.2), (sx * 24.8, 2.7, -28.2)], 0.05)


def screen(area, axis, face, sign, u0, u1, y0, y1, seed, bezel=0.06):
    """A display's bezel and what it shows (bars, a trace, a table) ; u runs along the wall."""
    rnd = random.Random(seed)
    def slab(m, t0, t, a, b, c, d):
        a, b = u0 + a * (u1 - u0), u0 + b * (u1 - u0)
        c, d = y0 + c * (y1 - y0), y0 + d * (y1 - y0)
        pad(area, m, axis, face + sign * t0, sign * t, *((c, d, a, b) if axis == 0 else (a, b, c, d)), 0)
    bu, bv = bezel / (u1 - u0), bezel / (y1 - y0)
    for a, b, c, d in ((-bu, 0, -bv, 1 + bv), (1, 1 + bu, -bv, 1 + bv), (0, 1, -bv, 0), (0, 1, 1, 1 + bv)):
        slab("plate_c", -0.04, 0.075, a, b, c, d)
    slab("glass", 0.0, 0.003, 0, 1, 0, 1)
    line = lambda m, a, b, c, d: slab(m, 0.0, 0.007, a, b, c, d)
    line("ui", 0.03, 0.97, 0.90, 0.91)
    line("ui", 0.03, 0.25, 0.93, 0.965)
    line("ui_amber", 0.86, 0.97, 0.93, 0.965)
    for k in range(9):                           # table rows
        y = 0.80 - k * 0.085
        line("ui", 0.04, 0.04 + rnd.uniform(0.08, 0.2), y, y + 0.025)
        line("ui_amber" if rnd.random() < 0.2 else "ui", 0.28, 0.28 + rnd.uniform(0.03, 0.09), y, y + 0.025)
    level = 0.6
    for k in range(28):                          # trace over a baseline
        x = 0.44 + k * 0.019
        level = min(0.82, max(0.5, level + rnd.uniform(-0.05, 0.05)))
        line("ui", x, x + 0.017, level, level + 0.012)
    line("ui", 0.44, 0.97, 0.45, 0.453)
    for k in range(14):
        x = 0.45 + k * 0.037
        line("ui_amber" if k == 9 else "ui", x, x + 0.022, 0.1, 0.12 + rnd.uniform(0.02, 0.27))


def desk(area, axis, face, sign, u_range, top, depth, seed):
    """Keyboards, switch rows and trays on a console top."""
    rnd = random.Random(seed)
    def slab(m, base, h, u0, u1, d0, d1, bevel=0.006):
        a, b = sorted((face + sign * d0, face + sign * d1))
        pad(area, m, 1, base, h, *((a, b, u0, u1) if axis == 0 else (u0, u1, a, b)), bevel)
    u = u_range[0]
    while u < u_range[1] - 0.9:
        slab("plate_c", top, 0.025, u + 0.06, u + 0.58, depth * 0.55, depth * 0.95)
        for r in range(4):
            for k in range(12):
                c, d = u + 0.09 + k * 0.039, depth * (0.58 + r * 0.09)
                slab("steel", top + 0.025, 0.008, c, c + 0.03, d, d + depth * 0.07, 0)
        slab("plate_b", top, 0.05, u + 0.64, u + 0.86, depth * 0.35, depth * 0.95)
        for r in range(3):
            for k in range(3):
                c, d = u + 0.665 + k * 0.066, depth * (0.42 + r * 0.17)
                slab(rnd.choice(("ui", "ui_amber", "steel", "steel", "red")), top + 0.05, 0.012, c, c + 0.04, d, d + 0.045)
        u += 1.0


def rooms():
    # Corridor: ceiling duct, tray and louvres, inset wall panels, a kick rail; 3.1 m of headroom stays.
    offsets["cor_lamp"] = [(0, 0, z) for z in (-70.0, -66.0, -62.0, -58.5)]
    for k in range(7):
        block("cor_lamp", "steel", (-0.46, 3.355, -0.42 + k * 0.14 - 0.008), (0.46, 3.38, -0.42 + k * 0.14 + 0.008))
    for s in (-1, 1):
        for z0, z1 in ((-69.4, -66.6), (-65.4, -62.6), (-61.4, -59.1), (-72.4, -70.6)):     # cover plates between the lamps
            block("rooms", "plate_b", (s * 0.12, 3.385, z0), (s * 0.95, 3.42, z1))
        block("rooms", "steel", (s * 1.05, 3.2, -72.6), (s * 1.4, 3.23, -57.4))
        for k in range(4):
            pipe("rooms", "plate_c" if k % 3 else "pipe", [(s * (1.1 + k * 0.08), 3.26, -72.6), (s * (1.1 + k * 0.08), 3.26, -57.4)], 0.03, 6)
        for z0, z1 in ((-72.6, -66.3), (-62.7, -57.1)) if s < 0 else ((-72.6, -57.1),):
            for y in (2.58, 2.715):              # narrows the light strip to 7 cm
                block("rooms", "plate_c", (s * 1.86, y, z0), (s * 2.0, y + 0.05, z1))
        for k, (z0, z1) in enumerate(((-72.7, -71.2), (-70.8, -68.6), (-68.4, -66.3), (-65.7, -64.1), (-63.9, -62.3), (-61.7, -60.4), (-60.2, -59.2), (-58.8, -57.3))):
            if s < 0 and -66.6 < (z0 + z1) / 2 < -62.4:      # the passage opens here
                continue
            pad("rooms", "wall", 0, s * 2.0, -s * 0.015, 0.42, 2.12, z0, z1, 0.01)      # thin: the hangar lights reach their edges
            if k % 3 == 1:
                pad("rooms", "plate_c", 0, s * 1.955, -s * 0.06, 1.35, 1.8, z0 + 0.3, z0 + 0.7, 0.01)
                pad("rooms", "ui_amber", 0, s * 1.925, -s * 0.004, 1.66, 1.7, z0 + 0.36, z0 + 0.5, 0.001)
    label("CorSign", "OPERATIONS", (0, 3.74, -72.76), (0, 0, 0), 0.15)
    # Operations: ceiling tiles leave two rows of 0.7 m fixtures out of the old light slabs.
    for x0, x1, c in ((-4.86, -1.54, -3.2), (-1.26, 1.26, 0.0)):
        for z0, z1 in ((-84.45, -82.14), (-81.86, -79.14), (-78.86, -76.14), (-75.86, -73.55)):
            for a, b in ((x0, c - 0.35), (c + 0.35, x1)):
                block("rooms", "plate_a", (a, 3.82, z0), (b, 3.895, z1))
            for a, b in ((z0, z0 + 0.35), (z1 - 0.35, z1)):
                block("rooms", "plate_a", (c - 0.35, 3.82, a), (c + 0.35, 3.895, b))
            for k in range(8):
                z = z0 + 0.35 + (z1 - z0 - 0.7) * (k + 0.5) / 8
                block("rooms", "steel", (c - 0.35, 3.84, z - 0.01), (c + 0.35, 3.895, z + 0.01))
    screen("rooms", 2, -84.34, 1, -1.35, 1.75, 1.1, 1.75, 1)
    pad("rooms", "plate_c", 2, -85.0, 0.1, -1.6, 2.0, 2.05, 3.5, 0.02)
    screen("rooms", 2, -84.9, 1, -1.5, 1.9, 2.15, 3.4, 2)
    for z0, z1, n in ((-79.2, -77.8, 3), (-77.0, -75.6, 4)):
        screen("rooms", 0, 5.9, -1, z0, z1, 1.6, 2.4, n)
    for x0, x1, m in ((-5.6, -4.7, "ui"), (-3.9, -3.0, "ui_amber")):     # rack units with status lamps
        rnd = random.Random(int(x0 * 10))
        for k in range(13):
            y = 0.2 + k * 0.17
            pad("rooms", "plate_b" if k % 4 else "steel", 2, -84.35 if 0.85 < y < 2.1 else -84.4, 0.03, x0 - 0.1, x1 + 0.1, y, y + 0.15, 0.01)
            for j in range(6):
                if rnd.random() < 0.6:
                    pad("rooms", m if rnd.random() < 0.8 else "red", 2, -84.32 if 0.85 < y < 2.1 else -84.37, 0.004, x0 + j * 0.06, x0 + j * 0.06 + 0.025, y + 0.06, y + 0.085, 0)
            for s in (x0 - 0.06, x1 + 0.02):
                pad("rooms", "steel", 2, -84.35 if 0.85 < y < 2.1 else -84.4, 0.06, s, s + 0.04, y + 0.03, y + 0.12, 0)
    for k in range(4):
        x = -5.5 + k * 0.72
        for a, b, c, d in ((x - 0.06, x + 0.36, 2.92, 2.98), (x - 0.06, x + 0.36, 3.42, 3.48), (x - 0.06, x, 2.98, 3.42), (x + 0.3, x + 0.36, 2.98, 3.42)):
            pad("rooms", "plate_c", 2, -84.6, 0.07, a, b, c, d, 0.01)
    desk("rooms", 2, -84.86, 1, (-1.6, 2.0), 1.0, 0.54, 5)
    desk("rooms", 0, 6.0, -1, (-80.4, -74.2), 1.02, 0.54, 6)
    for k in range(6):                           # locker doors in the console's front
        z = -80.3 + k * 1.0
        pad("rooms", "plate_b", 0, 5.5, -0.03, 0.12, 0.54, z, z + 0.94, 0.01)
        pad("rooms", "steel", 0, 5.47, -0.03, 0.44, 0.47, z + 0.35, z + 0.6, 0.005)
    for z0, z1 in ((-84.3, -82.2), (-81.9, -80.6), (-73.9, -73.4)):
        pad("rooms", "wall", 0, 6.0, -0.045, 0.7, 2.9, z0, z1, 0.02)
    # Deck: the same treatment for its broad ceiling light, bezels on the side panels.
    for z0, z1 in ((-84.05, -82.14), (-81.86, -79.14), (-78.86, -76.14), (-75.86, -73.95)):
        for a, b in ((-2.56, -1.7), (-1.1, 1.1), (1.7, 2.56)):
            block("rooms", "plate_b", (a, 13.76, z0), (b, 13.835, z1))
        for c in (-1.4, 1.4):
            for k in range(6):
                z = z0 + (z1 - z0) * (k + 0.5) / 6
                block("rooms", "steel", (c - 0.3, 13.78, z - 0.01), (c + 0.3, 13.835, z + 0.01))
    for s in (-1, 1):
        for k, z in enumerate((-82.0, -78.0)):
            screen("rooms", 0, s * 5.92, -s, z, z + 2.0, 11.2, 12.2, 10 + k + s)
    for x in range(-5, 6, 2):
        block("rooms", "steel", (x - 0.03, 10.42, -84.9), (x + 0.03, 11.0, -84.84))
    pipe("rooms", "steel", [(-5.8, 11.0, -84.87), (5.8, 11.0, -84.87)], 0.025, 8)


# ------------------------------------------------------------------------------------------------ checks and output
WALK = [   # where a player's body can be: room, floor height, area at body height
    (0.0, (-24.3, -54.55), (24.3, 6.9)), (0.0, (-1.8, -73.0), (1.8, -57.0)), (0.0, (-6.6, -65.8), (-2.0, -63.2)),
    (0.0, (-5.85, -84.8), (5.45, -73.1)), (10.0, (-5.85, -84.8), (5.85, -73.1)), (0.0, (-39.6, -83.6), (-6.9, -58.4)), (0.0, (-39.6, -99.8), (-8.2, -84.4)),
]


def check(zones, solid):
    """Exterior parts stay out of the clear zones; interior parts below 1.9 m stay off the floor unless they sit on something solid."""
    bad = set()
    for area, lo0, hi0 in bounds:
        for off in offsets.get(area, [(0, 0, 0)]):
            lo, hi = [a + b for a, b in zip(lo0, off)], [a + b for a, b in zip(hi0, off)]
            if area in EXTERIOR:
                bad |= {f"{area} {lo} cuts into {n}" for n, zlo, zhi in zones if all(lo[i] < zhi[i] - 0.05 and hi[i] > zlo[i] + 0.05 for i in range(3))}
                continue
            for floor, a, b in WALK:
                if lo[0] < b[0] and hi[0] > a[0] and lo[2] < b[1] and hi[2] > a[1] and lo[1] < floor + 1.9 and hi[1] > floor + 0.061 \
                        and not any(s[0] - 0.12 < lo[0] and hi[0] < e[0] + 0.12 and s[2] - 0.12 < lo[2] and hi[2] < e[2] + 0.12 and e[1] > floor + 0.3 and s[1] < floor + 1.0 for _, s, e in solid):
                    bad.add(f"{area} {[round(v, 2) for v in lo]}..{[round(v, 2) for v in hi]} stands where players walk")
    if bad:
        raise SystemExit("fittings in the way:\n  " + "\n  ".join(sorted(bad)[:30]))


def write_obj(path, faces):
    """Like meshes.write_obj, plus smooth normals for round parts."""
    v, vn, f, index = {}, {}, [], lambda d, p: d.setdefault("{:.3f} {:.3f} {:.3f}".format(*p), len(d) + 1)
    for pts, normals in faces:
        normals = normals or [meshes.normal(pts)] * len(pts)
        f.append("f " + " ".join(f"{index(v, p)}//{index(vn, n)}" for p, n in zip(pts, normals)))
    with open(path, "w") as file:
        file.write("\n".join([f"v {p}" for p in v] + [f"vn {n}" for n in vn] + f) + "\n")
    return sum(len(p) - 2 for p, _ in faces)


PROBES = [   # room, middle, size, ambient fill
    ("Hangar", (0, 9, -24), (50.4, 18.4, 62.4), 0.16), ("Corridor", (0, 1.75, -65), (4.2, 3.7, 16.0), 0.6), ("Ops", (0, 2.05, -79), (12.4, 4.3, 12.2), 0.6),
    ("Deck", (0, 12, -79), (12.4, 4.2, 12.2), 0.4), ("Concourse", (-23.3, 3, -71), (33.6, 6.2, 26.2), 0.3),
]


def build(sub, skin, solid, zones):
    """Writes the meshes; returns (ext_resource lines, node text)."""
    exterior(skin)
    hangar([-50, -40, -30, -20, -10, 0])
    rooms()
    check(zones, solid)
    os.makedirs(MODELS, exist_ok=True)
    mats = {n: sub("ShaderMaterial", surfaces.params(**s, free_form=True)) for n, s in SURFACES.items()}
    for n, (rgb, energy) in GLOW.items():
        c = "Color({}, {}, {}, 1)".format(*rgb)
        mats[n] = sub("StandardMaterial3D", {"albedo_color": "Color(0.05, 0.05, 0.05, 1)", "roughness": 0.3, "emission_enabled": "true", "emission": c, "emission_energy_multiplier": energy})
    ext, nodes, tris = [], ['[node name="Fittings" type="Node3D" parent="."]\n'], 0
    for (area, mat), faces in sorted(parts.items()):
        name = f"{area}_{mat}"
        at = offsets.get(area, [(0, 0, 0)])
        tris += write_obj(f"{MODELS}/{name}.obj", faces) * len(at)
        ext.append(f'[ext_resource type="ArrayMesh" path="res://{MODELS}/{name}.obj" id="f_{name}"]\n')
        rows = ", ".join(f"1, 0, 0, {x}, 0, 1, 0, {y}, 0, 0, 1, {z}" for x, y, z in at)
        # instance_count allocates the buffer, so it must come before it
        mm = sub("MultiMesh", {"transform_format": 1, "instance_count": len(at), "mesh": f'ExtResource("f_{name}")', "buffer": f"PackedFloat32Array({rows})"})
        shadow = "" if name in CASTERS else "cast_shadow = 0\n"
        nodes.append(f'[node name="{name}" type="MultiMeshInstance3D" parent="Fittings"]\n{shadow}material_override = SubResource("{mats[mat]}")\nmultimesh = SubResource("{mm}")\n')
    vec = lambda v: "Vector3({:.5g}, {:.5g}, {:.5g})".format(*v)
    for name, text, pos, rot, height, color, shaded in labels:
        nodes.append(f'[node name="{name}" type="Label3D" parent="Fittings"]\nposition = {vec(pos)}\nrotation = {vec(rot)}\npixel_size = {height / 92:.5f}\n'
                     f'shaded = {str(shaded).lower()}\ndouble_sided = false\nmodulate = Color({color[0]}, {color[1]}, {color[2]}, 1)\ntext = "{text}"\nfont_size = 128\noutline_size = 0\n')
    for k, (_, p, d) in enumerate(FLOODS):
        u, v, w, _ = _frame([-c for c in d])     # a spot shines along its -Z
        basis = ", ".join(f"{u[i]:.5g}, {v[i]:.5g}, {w[i]:.5g}" for i in range(3))
        nodes.append(f'[node name="Flood{k}" type="SpotLight3D" parent="Fittings"]\ntransform = Transform3D({basis}, {p[0]}, {p[1]}, {p[2]})\n'
                     'light_color = Color(1, 0.93, 0.82, 1)\nlight_energy = 9.0\nspot_range = 34.0\nspot_attenuation = 0.8\nspot_angle = 32.0\n')
    for name, mid, size, fill in PROBES:
        nodes.append(f'[node name="{name}Probe" type="ReflectionProbe" parent="Fittings"]\nposition = {vec(mid)}\nsize = {vec(size)}\nbox_projection = true\ninterior = true\n'
                     f'ambient_mode = 2\nambient_color = Color(0.86, 0.9, 1, 1)\nambient_color_energy = {fill}\n')
    print(f"{MODELS}: {len(parts)} meshes, {tris} triangles, {len(labels)} labels, {len(FLOODS)} lamps, {len(PROBES)} probes")
    return "".join(ext), "\n" + "\n".join(nodes)
