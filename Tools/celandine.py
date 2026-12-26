#!/usr/bin/env python3
"""Celandine Institute: what its ship generators share (seed-shaped shell, livery parts, clinical interior kit, scene output).

Used by Tools/celandine_comfrey.py and Tools/celandine_eyebright.py. Ship frame: +X starboard, +Y up, -Z forward.
Walkable collision comes from hidden boxes under Hull; everything seen is merged per material under Fittings, so a ship
stays cheap to draw. `wall()` makes both from the same corners, so they cannot drift apart.
Angles round the shell are degrees: 0 starboard, 90 top, 180 port, -90 belly.
"""
import json
import math
import os

import surfaces
from kestrel_detail import box, cyl, ring, side, solid, tube
from meshes import normal

DECK = -0.5
WHITE = dict(rgb=(0.80, 0.81, 0.79), rough=0.36, wear=0.10, grime=0.22)
MATERIALS = {
    "shell": dict(WHITE, plate=(2.4, 1.5), seam=0.005),
    "white": dict(WHITE),
    "belly": dict(rgb=(0.30, 0.32, 0.32), metallic=0.1, rough=0.5, plate=(1.2, 0.8), fasteners=True, wear=0.3, grime=0.45),
    "green": dict(rgb=(0.055, 0.231, 0.180), rough=0.35, wear=0.15, grime=0.2),
    "yellow": dict(rgb=(0.949, 0.718, 0.020), rough=0.4, wear=0.2, grime=0.2),
    "trim": dict(rgb=(0.13, 0.14, 0.145), metallic=0.5, rough=0.42, wear=0.3),
    "dark": dict(rgb=(0.035, 0.036, 0.04), metallic=0.2, rough=0.6, wear=0.1),
    "metal": dict(rgb=(0.50, 0.50, 0.49), metallic=0.9, rough=0.3, wear=0.2, grime=0.25),
    "bell": dict(rgb=(0.20, 0.17, 0.15), metallic=0.9, rough=0.35, wear=0.2, grime=0.4),
    "radiator": dict(rgb=(0.075, 0.08, 0.085), metallic=0.3, rough=0.55, plate=(0.5, 0.35), wear=0.15, grime=0.3),
    "foil": dict(rgb=(0.95, 0.80, 0.50), metallic=0.5, rough=0.5, wear=0.0, grime=0.2, tile="foil"),
    "panel": dict(rgb=(0.83, 0.845, 0.835), rough=0.40, plate=(1.9, 1.2), seam=0.003, wear=0.03, grime=0.1),
    "smooth": dict(rgb=(0.85, 0.86, 0.85), rough=0.38, wear=0.03, grime=0.1),
    "floor": dict(rgb=(0.62, 0.72, 0.68), rough=0.75, plate=(1.5, 1.5), seam=0.004, wear=0.05, grime=0.3),
    "sage": dict(rgb=(0.36, 0.47, 0.42), rough=0.5, wear=0.05, grime=0.12),
    "pad": dict(rgb=(0.12, 0.30, 0.25), rough=0.6, wear=0.0, grime=0.15),
    "sheet": dict(rgb=(0.80, 0.87, 0.86), rough=0.9, wear=0.0, grime=0.08),
    "steel": dict(rgb=(0.62, 0.64, 0.65), metallic=0.45, rough=0.32, wear=0.1, grime=0.12),
    "rubber": dict(rgb=(0.28, 0.28, 0.29), rough=0.8, wear=0.0, tile="rubber"),
    "red": dict(rgb=(0.60, 0.05, 0.04), rough=0.45, wear=0.1),
}
PLAIN = {   # StandardMaterial3D: glass and lit parts
    "glass": "transparency = 1\nalbedo_color = Color(0.32, 0.46, 0.42, 0.13)\nmetallic = 0.6\nroughness = 0.04\n",
    "clear": "transparency = 1\ncull_mode = 2\nalbedo_color = Color(0.7, 0.85, 0.82, 0.12)\nmetallic = 0.2\nroughness = 0.05\n",
    "strip": "resource_local_to_scene = true\nalbedo_color = Color(0.95, 0.95, 0.92, 1)\nemission_enabled = true\nemission = Color(1, 0.94, 0.86, 1)\nemission_energy_multiplier = 1.5\n",
    "lamp": "albedo_color = Color(0.9, 0.92, 0.95, 1)\nemission_enabled = true\nemission = Color(0.9, 0.95, 1, 1)\nemission_energy_multiplier = 4.0\n",
    "beacon": "albedo_color = Color(0.95, 0.72, 0.02, 1)\nemission_enabled = true\nemission = Color(1, 0.66, 0.08, 1)\nemission_energy_multiplier = 4.0\n",
    "navred": "albedo_color = Color(0.8, 0.1, 0.1, 1)\nemission_enabled = true\nemission = Color(1, 0.12, 0.08, 1)\nemission_energy_multiplier = 4.0\n",
    "navgreen": "albedo_color = Color(0.1, 0.8, 0.3, 1)\nemission_enabled = true\nemission = Color(0.15, 1, 0.35, 1)\nemission_energy_multiplier = 4.0\n",
    "drive": "albedo_color = Color(0.1, 0.15, 0.2, 1)\nemission_enabled = true\nemission = Color(0.45, 0.75, 1, 1)\nemission_energy_multiplier = 5.0\n",
    "display": "albedo_color = Color(0.01, 0.03, 0.03, 1)\nroughness = 0.2\nemission_enabled = true\nemission = Color(0.03, 0.11, 0.09, 1)\nemission_energy_multiplier = 0.6\n",
    "trace": "shading_mode = 0\nalbedo_color = Color(0.35, 0.95, 0.65, 1)\n",
    "trace2": "shading_mode = 0\nalbedo_color = Color(0.98, 0.78, 0.25, 1)\n",
}
CAST = {"shell", "belly", "white", "green", "trim", "radiator"}   # exterior materials that throw shadows
parts = {}          # (group, material) -> faces; a face is points, or (points, normals) where smooth
colliders = []      # (name, lo, hi)
nodes = []          # further node text
LOOK = {"Tint": "Color(0.74, 0.95, 0.82, 1)", "Background": "Color(0.008, 0.04, 0.03, 1)"}     # displays: pale leaf green on near-black green
BEZEL = {"Bezel": "Color(0.045, 0.17, 0.14, 1)"}
SCRIPTS = {}        # script path -> id, in use


OFFSET = [0.0]      # see at()


class at:
    """Within it, everything added by hand (not laid on a shell) is built dz further aft: rooms two ships share."""

    def __init__(self, dz):
        self.dz = dz

    def __enter__(self):
        self.old, OFFSET[0] = OFFSET[0], self.dz

    def __exit__(self, *_):
        OFFSET[0] = self.old


def add(group, material, faces, both=False):
    faces = list(faces) + (flip_x(faces) if both else [])
    if OFFSET[0]:
        faces = [([aft(p) for p in f[0]], f[1]) if is_smooth(f) else tuple(aft(p) for p in f) for f in faces]
    parts.setdefault((group, material), []).extend(faces)


def aft(p):
    return (p[0], p[1], p[2] + OFFSET[0])


def flip_x(faces):
    out = []
    for f in faces:
        if is_smooth(f):
            out.append(([(-x, y, z) for x, y, z in reversed(f[0])], [(-x, y, z) for x, y, z in reversed(f[1])]))
        else:
            out.append(tuple((-x, y, z) for x, y, z in reversed(f)))
    return out


def is_smooth(f):
    return len(f) == 2


def unit(v):
    s = math.sqrt(sum(a * a for a in v)) or 1.0
    return tuple(a / s for a in v)


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def surface(grid, out=None):
    """Smooth quads over a grid of (point, normal); wound to agree with the normals."""
    faces = []
    for a, b in zip(grid, grid[1:]):
        for i in range(len(a) - 1):
            quad = [a[i], b[i], b[i + 1], a[i + 1]]
            n = normal(tuple(q[0] for q in quad))
            if n is None:
                continue
            mean = [sum(q[1][k] for q in quad) for k in range(3)]
            if sum(n[k] * mean[k] for k in range(3)) < 0:
                quad.reverse()
            faces.append(([q[0] for q in quad], [q[1] for q in quad]))
    return faces


def revolve(profile, cx, cy, n=48, a0=0.0, a1=360.0):
    """A smooth body of revolution round Z from (z, radius) pairs; the side with the solid is left of the path's direction."""
    grid = []
    for i, (z, r) in enumerate(profile):
        p, q = profile[max(i - 1, 0)], profile[min(i + 1, len(profile) - 1)]
        dz, dr = q[0] - p[0], q[1] - p[1]
        size = math.hypot(dz, dr) or 1.0
        nz, nr = -dr / size, dz / size
        row = []
        for k in range(n + 1):
            t = math.radians(a0 + (a1 - a0) * k / n)
            row.append(((cx + r * math.cos(t), cy + r * math.sin(t), z), (nr * math.cos(t), nr * math.sin(t), nz)))
        grid.append(row)
    return surface(grid)


class Shell:
    """The seed: super-ellipse sections (z, half width, top, bottom, exponent) joined by one smooth curve."""

    def __init__(self, stations, rake=lambda v: 0.0):
        self.s, self.rake = stations, rake
        self.z0, self.z1 = stations[0][0], stations[-1][0]
        self.m = []         # monotone cubic slopes per column: no bulges between stations
        for c in range(1, 5):
            d = [(b[c] - a[c]) / (b[0] - a[0]) for a, b in zip(stations, stations[1:])]
            m = [d[0]] + [0.0 if p * q <= 0 else 2 * p * q / (p + q) for p, q in zip(d, d[1:])] + [d[-1]]
            self.m.append(m)

    def at(self, z):
        z = min(max(z, self.z0), self.z1)
        i = max(k for k in range(len(self.s) - 1) if self.s[k][0] <= z)
        a, b = self.s[i], self.s[i + 1]
        h = b[0] - a[0]
        t = (z - a[0]) / h
        out = []
        for c in range(4):
            m = self.m[c]
            out.append((2 * t**3 - 3 * t**2 + 1) * a[c + 1] + (t**3 - 2 * t**2 + t) * h * m[i] + (3 * t**2 - 2 * t**3) * b[c + 1] + (t**3 - t**2) * h * m[i + 1])
        return out

    def raw(self, v, deg):
        t = math.radians(deg)
        c, s = math.cos(t), math.sin(t)
        z = min(max(v + self.rake(v) * s, self.z0), self.z1)
        w, top, bot, n = self.at(z)
        return (w * math.copysign(abs(c) ** (2 / n), c), (top + bot) / 2 + (top - bot) / 2 * math.copysign(abs(s) ** (2 / n), s), z)

    def normal(self, v, deg):
        e = 0.02
        a, b = self.raw(v - e, deg), self.raw(v + e, deg)
        c, d = self.raw(v, deg - 0.6), self.raw(v, deg + 0.6)
        n = unit(cross([d[k] - c[k] for k in range(3)], [b[k] - a[k] for k in range(3)]))
        return n

    def point(self, v, deg, out=0.0):
        p, n = self.raw(v, deg), self.normal(v, deg)
        return tuple(p[k] + n[k] * out for k in range(3))

    def deg_at(self, v, y, port=False):
        """The angle at which the flank stands at height y."""
        lo, hi = -89.0, 89.0
        for _ in range(40):
            mid = (lo + hi) / 2
            lo, hi = (mid, hi) if self.raw(v, mid)[1] < y else (lo, mid)
        return 180 - lo if port else lo

    def inside(self, x, y, z, margin):
        w, top, bot, n = self.at(z)
        return (abs(x) / (w - margin)) ** n + (abs(y - (top + bot) / 2) / ((top - bot) / 2 - margin)) ** n <= 1

    def skin(self, group, paint, rows, degs, lip=0.10, lip_material="trim"):
        """The shell in cells; paint(v, deg) names each cell's material, None leaves a hole, 'glass' sets glazing in it."""
        cell = [[paint((a + b) / 2, (c + d) / 2) for c, d in zip(degs, degs[1:])] for a, b in zip(rows, rows[1:])]
        pts = [[(self.point(v, d), self.normal(v, d)) for d in degs] for v in rows]
        glaze = [[(self.point(v, d, -0.025), self.normal(v, d)) for d in degs] for v in rows]
        count = len(degs) - 1
        for i in range(len(rows) - 1):
            for j in range(count):
                m = cell[i][j]
                if m:
                    src = glaze if m == "glass" else pts
                    add(group, m, surface([src[i][j:j + 2], src[i + 1][j:j + 2]]))
                for other, e in ((cell[i][(j + 1) % count], ((i, j + 1), (i + 1, j + 1))), (cell[i + 1][j] if i + 2 < len(rows) else m, ((i + 1, j), (i + 1, j + 1)))):
                    if (m in (None, "glass")) != (other in (None, "glass")):    # the skin's cut edge
                        p, q = (pts[a][b] for a, b in e)
                        quad = [p[0], q[0]] + [tuple(r[0][k] - r[1][k] * lip for k in range(3)) for r in (q, p)]
                        add(group, lip_material, [tuple(quad), tuple(reversed(quad))])

    def patch(self, group, material, rows, lo, hi, across=16, out=0.012, skip=None, both=False, inward=False):
        """Paint or a liner on the shell between two angles (each a function of v)."""
        grid = []
        for v in rows:
            a, b = lo(v), hi(v)
            row = []
            for k in range(across + 1):
                d = a + (b - a) * k / across
                n = self.normal(v, d)
                row.append((self.point(v, d, out), tuple(-c for c in n) if inward else n))
            grid.append(row)
        faces = []
        for r0, r1, v in zip(grid, grid[1:], rows):
            for k in range(across):
                mid = [sum(p[0][c] for p in (r0[k], r0[k + 1], r1[k], r1[k + 1])) / 4 for c in range(3)]
                if not (skip and skip(*mid)):
                    faces += surface([r0[k:k + 2], r1[k:k + 2]])
        add(group, material, faces, both)

    def ribbon(self, group, material, path, width, height, sink=0.02, both=False):
        """A bar laid along the shell through (v, deg) points: mullions, seams, stripes, rails."""
        sections = []
        for i, (v, d) in enumerate(path):
            p, n = self.point(v, d), self.normal(v, d)
            a, b = self.point(*path[max(i - 1, 0)]), self.point(*path[min(i + 1, len(path) - 1)])
            s = unit(cross(n, unit([b[k] - a[k] for k in range(3)])))
            sections.append([tuple(p[k] + s[k] * u * width / 2 + n[k] * h for k in range(3)) for u, h in
                             ((-1, -sink), (1, -sink), (1, height * 0.6), (0.8, height), (-0.8, height), (-1, height * 0.6))])
        add(group, material, solid(sections), both)

    def frame(self, v, deg):
        """Axes on the shell: across, outward, aft."""
        n = self.normal(v, deg)
        a, b = self.point(v - 0.05, deg), self.point(v + 0.05, deg)
        t = [b[k] - a[k] for k in range(3)]
        dot = sum(t[k] * n[k] for k in range(3))
        z = unit([t[k] - dot * n[k] for k in range(3)])
        return cross(n, z), n, z

    def place(self, group, material, faces, v, deg, out=0.0, both=False):
        """Sets a shape (x across, y outward, z aft) onto the shell."""
        x, y, z = self.frame(v, deg)
        o = self.point(v, deg, out)
        add(group, material, [tuple(tuple(o[k] + p[0] * x[k] + p[1] * y[k] + p[2] * z[k] for k in range(3)) for p in f) for f in faces], both)

    def section(self, z, inset, n=72):
        """The shell's outline at one z, counter-clockwise seen from +Z."""
        w, top, bot, e = self.at(z)
        out = []
        for k in range(n):
            t = math.tau * k / n
            c, s = math.cos(t), math.sin(t)
            out.append(((w - inset) * math.copysign(abs(c) ** (2 / e), c), (top + bot) / 2 + ((top - bot) / 2 - inset) * math.copysign(abs(s) ** (2 / e), s)))
        return out

    def bulkhead(self, group, material, z, inset, x0, x1, y0, y1, facing):
        """The part of a cross-section within a rectangle, as one face looking along +Z (1) or -Z (-1)."""
        poly = self.section(z, inset)
        for axis, limit, sign in ((0, x0, 1), (0, x1, -1), (1, y0, 1), (1, y1, -1)):
            out = []
            for p, q in zip(poly, poly[1:] + poly[:1]):
                a, b = sign * (p[axis] - limit), sign * (q[axis] - limit)
                if a >= 0:
                    out.append(p)
                if a * b < 0:
                    t = a / (a - b)
                    out.append((p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t))
            poly = out
        if len(poly) > 2:
            face = tuple((x, y, z) for x, y in poly)
            add(group, material, [face if facing > 0 else tuple(reversed(face))])


def span_faces(lo, hi, c=0.004):
    return box(*[(a + b) / 2 for a, b in zip(lo, hi)], *[abs(b - a) for a, b in zip(lo, hi)], c)


def block(material, lo, hi, c=0.012, group="int", both=False):
    """A visible chamfered box between two corners."""
    lo, hi = [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]
    add(group, material, span_faces(lo, hi, c), both)


def solid_box(name, lo, hi):
    """Something crew can stand on or bump into (not drawn)."""
    lo, hi = aft(lo), aft(hi)
    colliders.append((name, [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]))


def wall(name, lo, hi, material="panel"):
    """Structure: collides and is drawn."""
    solid_box(name, lo, hi)
    block(material, lo, hi, 0.003, "structure")


def cove(x, z0, z1, ceil, r=0.32, lit=True):
    """The brand's room edge: a quarter-round between wall and ceiling carrying a light line. x is the wall's inner face."""
    s = 1 if x > 0 else -1
    rows = []
    for z in (z0, z1):
        row = []
        for k in range(9):
            t = math.radians(90 * k / 8)
            row.append(((x - s * r * (1 - math.cos(t)), ceil - r * (1 - math.sin(t)), z), (-s * math.cos(t), -math.sin(t), 0.0)))
        rows.append(row)
    add("structure", "smooth", surface(rows))
    if lit:
        t = math.radians(45)
        cx, cy = x - s * (r * (1 - math.cos(t)) + 0.012), ceil - r * (1 - math.sin(t)) - 0.012
        a = [[(cx - s * 0.03, cy + 0.03, z), (cx + s * 0.03, cy - 0.03, z), (cx + s * 0.045, cy + 0.0, z), (cx, cy + 0.045, z)] for z in (z0 + 0.06, z1 - 0.06)]
        add("structure", "strip", solid(a))


def ceiling_light(x, z, w, l, ceil):
    block("trim", (x - w / 2 - 0.03, ceil - 0.018, z - l / 2 - 0.03), (x + w / 2 + 0.03, ceil + 0.005, z + l / 2 + 0.03), 0.006, "structure")
    block("strip", (x - w / 2, ceil - 0.026, z - l / 2), (x + w / 2, ceil - 0.01, z + l / 2), 0.006, "structure")


def door_frame(axis, at, centre, width, top, depth=0.17):
    """A rounded pressure-door surround on both faces of a bulkhead. axis 'z': the bulkhead stands across Z at `at`."""
    h = depth / 2
    for u0, u1, y0, y1 in ((-width / 2 - 0.11, -width / 2, DECK, top + 0.11), (width / 2, width / 2 + 0.11, DECK, top + 0.11), (-width / 2, width / 2, top, top + 0.11)):
        for a, b in ((-h, -0.05), (0.05, h)):
            lo, hi = ((centre + u0, y0, at + a), (centre + u1, y1, at + b)) if axis == "z" else ((at + a, y0, centre + u0), (at + b, y1, centre + u1))
            block("sage", lo, hi, 0.02)
    for s in (-1, 1):       # yellow edge light-line, both faces
        for u in (-width / 2 - 0.03, width / 2 + 0.03):
            lo, hi = ((centre + u - 0.008, DECK + 0.1, at + s * (h - 0.002)), (centre + u + 0.008, top, at + s * (h + 0.004))) if axis == "z" else \
                     ((at + s * (h - 0.002), DECK + 0.1, centre + u - 0.008), (at + s * (h + 0.004), top, centre + u + 0.008))
            block("yellow", lo, hi, 0.002)


def monitor(x, y, z, w, h, yaw=0.0, traces=4):
    """A patient monitor or lab screen: bezel, glass and drawn curves (dressing, not a live display)."""
    c, s = math.cos(yaw), math.sin(yaw)

    def put(material, faces):
        add("int", material, [tuple((x + p[0] * c + p[2] * s, y + p[1], z - p[0] * s + p[2] * c) for p in f) for f in faces])
    put("smooth", box(0, 0, -0.025, w + 0.04, h + 0.04, 0.05, 0.015))
    put("display", box(0, 0, 0.001, w, h, 0.004, 0.001))
    for i in range(traces):
        cy = h * (0.36 - 0.72 * i / max(traces - 1, 1))
        pts = []
        for k in range(25):
            u = k / 24
            beat = math.exp(-((u * 3 % 1 - 0.45) / 0.05) ** 2) - 0.35 * math.exp(-((u * 3 % 1 - 0.58) / 0.05) ** 2) if i % 2 == 0 else 0.5 * math.sin(u * 14 + i)
            pts.append((-w * 0.44 + u * w * 0.66, cy + beat * h * 0.09, 0.005))
        put("trace" if i % 2 == 0 else "trace2", [((a[0], a[1] - 0.0022, a[2]), (b[0], b[1] - 0.0022, b[2]), (b[0], b[1] + 0.0022, b[2]), (a[0], a[1] + 0.0022, a[2])) for a, b in zip(pts, pts[1:])])
        put("trace" if i % 2 == 0 else "trace2", box(w * 0.35, cy, 0.005, w * 0.14, h * 0.07, 0.002, 0.0005))


def lockers(face, a0, a1, y0, y1, depth_to, columns, rows=1, axis="z", s=1, material="smooth"):
    """A bank of doors. Their faces stand at x (axis 'z': bank runs along Z) = face, body reaches to depth_to; s: the way they look."""
    def b(m, u0, u1, v0, v1, d0, d1, c):
        block(m, *(((face + s * d0, v0, u0), (face + s * d1, v1, u1)) if axis == "z" else ((u0, v0, face + s * d0), (u1, v1, face + s * d1))), c)
    lo, hi = ((face, y0, a0), (depth_to, y1, a1)) if axis == "z" else ((a0, y0, face), (a1, y1, depth_to))
    block("smooth", lo, hi, 0.004)
    block("dark", *(((face - s * 0.001, y0 + 0.004, a0 + 0.004), (face + s * 0.003, y1 - 0.004, a1 - 0.004)) if axis == "z" else ((a0 + 0.004, y0 + 0.004, face - s * 0.001), (a1 - 0.004, y1 - 0.004, face + s * 0.003))), 0.001)
    w, h = (a1 - a0) / columns, (y1 - y0) / rows
    for i in range(columns):
        for j in range(rows):
            u, v = a0 + i * w, y0 + j * h
            b(material, u + 0.006, u + w - 0.006, v + 0.006, v + h - 0.006, 0.0, 0.02, 0.008)
            b("steel", u + w * 0.5 - 0.06, u + w * 0.5 + 0.06, v + h * 0.80, v + h * 0.80 + 0.012, 0.02, 0.042, 0.004)
            b("yellow", u + 0.03, u + 0.07, v + h - 0.05, v + h - 0.035, 0.02, 0.022, 0.0005)


def seat(x, y, z, yaw=0.0, harness=True):
    """A shaped crew seat facing -Z (yaw turns it); y is the cushion's top, z its middle. Collider included."""
    c, s = math.cos(yaw), math.sin(yaw)

    def put(material, faces):
        add("int", material, [tuple((x + p[0] * c + p[2] * s, y + p[1], z - p[0] * s + p[2] * c) for p in f) for f in faces])

    def back(w, d0, d1, y0, y1, lean=0.16):
        rows = []
        for k in range(7):
            t = k / 6
            yy = y0 + (y1 - y0) * t
            ww = w * (1 - 0.30 * max(0, t - 0.55) / 0.45) * (0.93 + 0.07 * math.sin(math.pi * min(1, t * 1.5)))
            zz = 0.27 + lean * t - 0.03 * math.sin(math.pi * t)
            rows.append([(-ww, yy, zz + d0 + 0.05), (-ww * 0.72, yy, zz + d0 + 0.0), (ww * 0.72, yy, zz + d0), (ww, yy, zz + d0 + 0.05), (ww, yy, zz + d1), (-ww, yy, zz + d1)])
        return solid(rows)
    put("smooth", back(0.29, 0.07, 0.12, -0.02, 0.80))
    put("pad", back(0.25, -0.02, 0.07, 0.03, 0.56))
    put("pad", [f for f in box(0, 0.715, 0.455, 0.27, 0.17, 0.09, 0.03)])
    put("smooth", solid([[(px * 1.12, py - 0.05, pz) for px, py in ((-0.26, 0.0), (-0.22, -0.05), (0.22, -0.05), (0.26, 0.0), (0.26, 0.03), (-0.26, 0.03))] for pz in (-0.27, 0.30)]))
    put("pad", box(0, 0, -0.14, 0.44, 0.09, 0.24, 0.03) + box(0, 0, 0.10, 0.44, 0.09, 0.24, 0.03))
    for e in (-1, 1):
        put("pad", box(e * 0.245, 0.03, 0.0, 0.06, 0.10, 0.46, 0.025))
        put("smooth", box(e * 0.33, 0.16, 0.06, 0.07, 0.035, 0.34, 0.015))
        put("steel", tube([(e * 0.33, 0.15, 0.18), (e * 0.32, -0.06, 0.2)], 0.014, 8))
        if harness:
            put("yellow", solid([[(e * a - 0.02, b, d), (e * a + 0.02, b, d), (e * a + 0.02, b, d + 0.006), (e * a - 0.02, b, d + 0.006)] for a, b, d in ((0.10, 0.60, 0.325), (0.11, 0.35, 0.262), (0.08, 0.13, 0.245))]))
    if harness:
        put("steel", box(0, 0.13, 0.235, 0.07, 0.06, 0.02, 0.008))
    foot = DECK - y
    put("steel", cyl(0, foot / 2 - 0.05, 0.03, 0.055, -foot - 0.06, "y", 14))
    put("trim", solid([[(px * k, foot + h, 0.03 + pz * k) for px, pz in ((0.2, 0.14), (0.14, 0.2), (-0.14, 0.2), (-0.2, 0.14), (-0.2, -0.14), (-0.14, -0.2), (0.14, -0.2), (0.2, -0.14))] for h, k in ((0.0, 1.0), (0.025, 0.95), (0.05, 0.4))]))
    solid_box("Seat", (x - 0.28, y - 0.08, z - 0.28), (x + 0.28, y + 0.04, z + 0.28))
    bx, bz = 0.38 * s, 0.38 * c
    solid_box("SeatBack", (x + bx - 0.05 - 0.23 * abs(c), y + 0.04, z + bz - 0.05 - 0.23 * abs(s)), (x + bx + 0.05 + 0.23 * abs(c), y + 0.75, z + bz + 0.05 + 0.23 * abs(s)))


def berth(x0, x1, y, z0, z1, wall_side):
    """A patient berth along Z, head forward: shell tray, mattress, pillow, straps, folded rail. y: mattress base."""
    xc, w = (x0 + x1) / 2, x1 - x0
    add("int", "smooth", solid([side(z1, x0, x1, y - 0.10, y, 0.04), side(z0, x0, x1, y - 0.10, y, 0.04)]))
    for lo, hi in ((0.0, 0.30), (0.305, 0.62), (0.625, 1.0)):       # a mattress in three hinged sections
        a, b = z0 + 0.05 + (z1 - z0 - 0.1) * lo, z0 + 0.05 + (z1 - z0 - 0.1) * hi
        add("int", "pad", box(xc, y + 0.055, (a + b) / 2, w - 0.08, 0.11, b - a - 0.008, 0.035))
    add("int", "sheet", box(xc, y + 0.15, z0 + 0.25, w * 0.62, 0.09, 0.30, 0.04))
    add("int", "sheet", box(xc, y + 0.118, z1 - 0.52, w - 0.06, 0.03, 0.85, 0.012))
    for k in (0.34, 0.6):
        z = z0 + (z1 - z0) * k
        add("int", "yellow", box(xc, y + 0.115, z, w - 0.05, 0.012, 0.05, 0.004))
        add("int", "steel", box(xc - wall_side * 0.08, y + 0.125, z, 0.07, 0.014, 0.065, 0.005))
    x = x0 if wall_side > 0 else x1
    add("int", "steel", tube([(x, y - 0.03, z0 + 0.55), (x, y + 0.2, z0 + 0.58), (x, y + 0.2, z1 - 0.58), (x, y - 0.03, z1 - 0.55)], 0.013, 8))
    add("int", "steel", tube([(x, y + 0.10, z0 + 0.565), (x, y + 0.10, z1 - 0.565)], 0.009, 6))


def petal(cx, cy, deg, root, length, z, chord, sweep, tip=0.0):
    """A radiator petal growing out from radius `root` at an angle round Z: white rim, dark ribbed heart, yellow tip."""
    t = math.radians(deg)
    e, up = (math.cos(t), math.sin(t)), (-math.sin(t), math.cos(t))

    def shape(s):
        c = chord * (0.62 + 0.62 * math.sin(math.pi * min(1.0, s * 0.80 + 0.06)) ** 1.1) * (1 - max(0.0, (s - 0.55) / 0.45) ** 2.6) ** 0.5
        return z + sweep * s + 0.18 * chord * s * s, max(c, 0.02), 0.075 - 0.045 * s, tip * s * s

    def p(s, u, h):
        zc, c, th, bend = shape(s)
        r = root + length * s
        lift = bend + h * th
        return (cx + e[0] * r + up[0] * lift, cy + e[1] * r + up[1] * lift, zc + u * c / 2)
    steps = [k / 22 for k in range(23)]
    lens = ((-1, 0), (-0.8, 0.75), (-0.3, 1), (0.3, 1), (0.8, 0.75), (1, 0), (0.8, -0.75), (0.3, -1), (-0.3, -1), (-0.8, -0.75))
    add("ext", "white", solid([[p(s, u, h) for u, h in lens] for s in steps if s < 0.86]))
    add("ext", "yellow", solid([[p(s, u, h) for u, h in lens] for s in steps if s >= 0.8181]))
    for sgn in (1, -1):
        heart = [0.05 + 0.75 * k / 14 for k in range(15)]
        rows = [[p(s, u, sgn * h) for u, h in ((-0.74, 0.6), (-0.70, 1.12), (-0.3, 1.16), (0.3, 1.16), (0.70, 1.12), (0.74, 0.6))] for s in heart]
        add("ext", "radiator", solid(rows))
        for u in (-0.56, -0.42, -0.28, -0.14, 0.0, 0.14, 0.28, 0.42, 0.56):     # heat pipes
            add("ext", "metal" if u == 0 else "trim", tube([p(s, u, sgn * 1.32) for s in heart[::2]], 0.017 if u == 0 else 0.013, 5))
        for s in (0.05, 0.8):
            add("ext", "trim", tube([p(s, u, sgn * 1.25) for u in (-0.72, -0.3, 0.3, 0.72)], 0.024, 6))


def halo(cx, cy, r, z0, z1, thick, lip="yellow", a0=0.0, a1=360.0):
    """The open ring at a Celandine ship's working end: a thin airfoil hoop."""
    m, h = z1 - z0, thick / 2
    outer = [(0.0, 0.0), (0.02, 0.45), (0.07, 0.8), (0.18, 1.0), (0.4, 1.0), (0.7, 0.7), (0.92, 0.3), (1.0, 0.08)]
    add("ext", "white", revolve([(z0 + m * a, r + h * b) for a, b in outer], cx, cy, 72, a0, a1))
    add("ext", "trim", revolve([(z0 + m * a, r - h * b) for a, b in reversed(outer)], cx, cy, 72, a0, a1))
    add("ext", lip, revolve([(z0 + m * a, r + h * b + 0.006) for a, b in ((0.05, 0.72), (0.07, 0.82), (0.12, 0.93))], cx, cy, 72, a0, a1))
    for k in range(24):     # panel joints
        if not a0 <= k * 15 <= a1 and not a0 <= k * 15 - 360 <= a1:
            continue
        t = math.radians(k * 15)
        add("ext", "dark", tube([(cx + (r + h * b + 0.001) * math.cos(t), cy + (r + h * b + 0.001) * math.sin(t), z0 + m * a) for a, b in outer[4:]], 0.006, 4))


def nozzle(x, y, z, r, length, material="bell"):
    """A main drive bell opening aft: throat at z, lip at z + length."""
    prof = [(z + length * k / 10, r * (0.52 + 0.48 * math.sin(math.pi / 2 * (k / 10) ** 0.8))) for k in range(11)]
    add("ext", material, revolve([(a, b + 0.025) for a, b in prof], x, y, 36))
    add("ext", "dark", revolve([(a, b) for a, b in reversed(prof)], x, y, 36))
    for k in (0.25, 0.45, 0.65, 0.85):
        i = int(k * 10)
        add("ext", "metal", ring(x, y, prof[i][0], prof[i][1] + 0.05, 0.03, 0.04, 28))
    add("ext", "metal", ring(x, y, z + length, r + 0.045, 0.05, 0.05, 32))
    for i in range(18):
        t = math.tau * i / 18
        add("ext", "metal", tube([(x + (b + 0.03) * math.cos(t), y + (b + 0.03) * math.sin(t), a) for a, b in prof[::2]], 0.012, 5))
    add("ext", "drive", cyl(x, y, z + 0.06, r * 0.5, 0.02, "z", 24))


def thruster_quad(shell, v, deg, both=True):
    """Four attitude thrusters in a low fairing on the shell."""
    shell.place("ext", "trim", solid([[(x * a, h, z * a) for x, z in ((0.12, 0.26), (0.18, 0.16), (0.18, -0.16), (0.12, -0.26), (-0.12, -0.26), (-0.18, -0.16), (-0.18, 0.16), (-0.12, 0.26))]
                                      for h, a in ((-0.05, 1.12), (0.03, 1.05), (0.08, 0.75))]), v, deg, both=both)
    for x, z in ((0.12, 0), (-0.12, 0), (0, 0.17), (0, -0.17)):
        d = unit((x, 0.10, z))
        a, b = (x * 0.8, 0.045, z * 0.8), (x, 0.045, z)
        tip = tuple(b[k] + d[k] * 0.06 for k in range(3))
        shell.place("ext", "metal", tube([a, b, tip], 0.036, 12), v, deg, both=both)
        shell.place("ext", "dark", tube([tip, tuple(tip[k] + d[k] * 0.003 for k in range(3))], 0.028, 12), v, deg, both=both)


def service_hatch(shell, v, deg, w, l, both=True, material="white"):
    shell.place("ext", "dark", box(0, 0.0, 0, w + 0.03, 0.02, l + 0.03, 0.004), v, deg, both=both)
    shell.place("ext", material, box(0, 0.006, 0, w, 0.022, l, 0.008), v, deg, both=both)
    for sz in (-1, 1):
        shell.place("ext", "metal", cyl(w / 2 - 0.03, 0.018, sz * l * 0.32, 0.012, 0.09, "z", 8), v, deg, both=both)
    shell.place("ext", "trim", box(-w / 2 + 0.06, 0.016, 0, 0.03, 0.012, 0.12, 0.004), v, deg, both=both)


def handrail(shell, path, both=False, gap=0.07):
    pts = [shell.point(v, d, gap) for v, d in path]
    add("ext", "yellow", tube(pts, 0.015, 8), both)
    for (v, d), p in zip(path, pts):
        add("ext", "trim", tube([p, shell.point(v, d, -0.02)], 0.012, 6), both)


# --- nodes ----------------------------------------------------------------------------------------------------------

def vec(v):
    return f"Vector3({v[0]:.5g}, {v[1]:.5g}, {v[2]:.5g})"


def transform(x, y, z, o):
    """Transform3D from axis vectors and an origin (Godot writes the basis by rows)."""
    return "Transform3D(" + ", ".join(f"{v:.6g}" for v in (x[0], y[0], z[0], x[1], y[1], z[1], x[2], y[2], z[2], *o)) + ")"


def script_node(name, script, pos, props, rot=None, paths=("Ship",)):
    if script.endswith("CockpitMfd.cs"):
        props = {**props, **LOOK, **BEZEL}
    elif script.endswith("CanopyHud.cs"):
        props = {**props, "Tint": LOOK["Tint"], **BEZEL}
    sid = SCRIPTS.setdefault(script, f"c{len(SCRIPTS)}")
    lines = [f'[node name="{name}" type="Node3D" parent="." node_paths=PackedStringArray({", ".join(chr(34) + p + chr(34) for p in paths)})]' if paths
             else f'[node name="{name}" type="Node3D" parent="."]', f"position = {vec(aft(pos))}"]
    if rot:
        lines.append(f"rotation = {vec(rot)}")
    lines.append(f'script = ExtResource("{sid}")')
    if "Ship" in paths:
        lines.append('Ship = NodePath("..")')
    nodes.append("\n".join(lines + [f"{k} = {v}" for k, v in props.items()]) + "\n")


def cabin_light(name, pos, rng, energy, first=False):
    sid = SCRIPTS.setdefault("Presentation/Cockpit/CabinLighting.cs", f"c{len(SCRIPTS)}")
    nodes.append(f'[node name="{name}" type="OmniLight3D" parent="." node_paths=PackedStringArray("Ship")]\nposition = {vec(aft(pos))}\n'
                 f'light_color = Color(1, 0.97, 0.92, 1)\nlight_energy = {energy}\nlight_specular = 0.2\nomni_range = {rng}\nomni_attenuation = 0.8\n'
                 f'script = ExtResource("{sid}")\nShip = NodePath("..")\nNormal = Color(1, 0.97, 0.92, 1)\n' + ('Strips = SubResource("strip")\n' if first else ""))


def probe(name, lo, hi, energy=0.10):
    c, s = [(a + b) / 2 for a, b in zip(lo, hi)], [b - a for a, b in zip(lo, hi)]
    nodes.append(f'[node name="{name}" type="ReflectionProbe" parent="."]\nposition = {vec(c)}\nsize = {vec([v + 0.1 for v in s])}\ninterior = true\n'
                 f'ambient_mode = 2\nambient_color = Color(0.93, 0.98, 0.95, 1)\nambient_color_energy = {energy}\n')


def label(text, o, x, y, size, color="0.02, 0.1, 0.07", far=80):
    """Painted lettering: o the middle, x the reading direction, y up."""
    n = sum('type="Label3D"' in t for t in nodes)
    text = text.replace("\n", "\\n")
    nodes.append(f'[node name="Label{n}" type="Label3D" parent="Fittings"]\ntransform = {transform(x, y, cross(x, y), aft(o))}\nvisibility_range_end = {far}.0\n'
                 f'cast_shadow = 0\npixel_size = {size / 64:.6f}\nshaded = true\ndouble_sided = false\nalpha_cut = 1\nmodulate = Color({color}, 1)\n'
                 f'text = "{text}"\nfont_size = 64\noutline_size = 0\n')


def flank_axes(shell, v, deg):
    """Reading axes on a flank: x along the reading direction seen from outside, y up the shell, and the normal."""
    n = shell.normal(v, deg)
    x = unit(cross((0, 1, 0), n))
    return x, cross(n, x), n


def shell_label(shell, text, v, deg, size, color="0.02, 0.1, 0.07", far=120, out=0.02):
    x, y, _ = flank_axes(shell, v, deg)
    label(text, shell.point(v, deg, out), x, y, size, color, far)


def logo(shell, v, deg, size, top=None):
    """The mark, projected onto the shell; `top` overrides which way its top points."""
    x, y, n = flank_axes(shell, v, deg) if top is None else (unit(cross(top, shell.normal(v, deg))), top, shell.normal(v, deg))
    i = sum('type="Decal"' in t for t in nodes)
    nodes.append(f'[node name="Logo{i}" type="Decal" parent="Fittings"]\ntransform = {transform(x, n, tuple(-c for c in y), shell.point(v, deg))}\n'
                 f'size = Vector3({size}, 0.5, {size})\ntexture_albedo = ExtResource("logo")\nupper_fade = 0.0\nlower_fade = 0.0\ndistance_fade_enabled = true\n'
                 f'distance_fade_begin = 90.0\ncull_mask = 1048575\n')


def write_obj(path, faces):
    out, v, vn = [], 0, 0
    tris = 0
    for f in faces:
        pts, ns = f if is_smooth(f) else (f, None)
        flat = normal(tuple(pts))
        if flat is None:
            continue
        out += ["v {:.4f} {:.4f} {:.4f}".format(*p) for p in pts] + ["vn {:.4f} {:.4f} {:.4f}".format(*n) for n in (ns or [flat])]
        out.append("f " + " ".join(f"{v + i + 1}//{vn + (i if ns else 0) + 1}" for i in range(len(pts))))
        v += len(pts)
        vn += len(pts) if ns else 1
        tris += len(pts) - 2
    with open(path, "w") as file:
        file.write("\n".join(out) + "\n")
    return tris


def check(shell, definition, exempt=lambda x, y, z: False):
    """No outer part cuts into a cabin zone, every zone fits the shell, nothing hangs below the pad's height."""
    zones = [(z["id"], z["min"], z["max"]) for z in definition["cabin"]["zones"]]
    bad = set()
    for zid, lo, hi in zones:
        for x in (lo[0], hi[0]):
            for y in (lo[1], hi[1]):
                for z in (lo[2], hi[2]):
                    if not shell.inside(x, y, z, 0.05):
                        bad.add(f"zone {zid} corner {x}, {y}, {z} is outside the shell")
    for (group, material), faces in parts.items():
        if group == "structure":
            bad |= {f"{material} wall pokes through the shell at {x:.2f}, {y:.2f}, {z:.2f}" for f in faces for x, y, z in (f[0] if is_smooth(f) else f)
                    if not shell.inside(x, y, z, 0.0)}
        if group != "ext":
            continue
        for f in faces:
            pts = f[0] if is_smooth(f) else f
            for x, y, z in pts:
                if y < -1.615:
                    bad.add(f"{material} below the pad at {x:.2f}, {y:.2f}, {z:.2f}")
                for zid, lo, hi in zones:
                    if all(lo[k] + 0.05 < c < hi[k] - 0.05 for k, c in enumerate((x, y, z))) and not exempt(x, y, z):
                        bad.add(f"{material} cuts into {zid} at {x:.1f}, {y:.1f}, {z:.1f}")
    # Components: every one is reachable from an access panel
    listed = {s for n in nodes if "Slots = " in n for s in json.loads("[" + n.split("PackedStringArray(")[-1].split(")")[0] + "]")}
    bad |= {f"no access panel reaches {c['slot']}" for c in definition["components"] if c["slot"] not in listed}
    if bad:
        raise SystemExit("self-check failed:\n  " + "\n  ".join(sorted(bad)[:40]))


def check_walk(routes, radius=0.32, step=0.05):
    """Crew can walk the routes (x, z points on the main deck): a floor below, nothing solid at body height, headroom above."""
    for route in routes:
        for (x0, z0), (x1, z1) in zip(route, route[1:]):
            n = max(1, round(math.hypot(x1 - x0, z1 - z0) / step))
            for i in range(n + 1):
                x, z = x0 + (x1 - x0) * i / n, z0 + (z1 - z0) * i / n
                floor = False
                for name, lo, hi in colliders:
                    dx, dz = max(lo[0] - x, 0, x - hi[0]), max(lo[2] - z, 0, z - hi[2])
                    floor |= dx == dz == 0 and abs(hi[1] - DECK) < 0.02
                    assert not (math.hypot(dx, dz) < radius and hi[1] > DECK + 0.05 and lo[1] < DECK + 1.95), f"{name} blocks the way at {x:.2f}, {z:.2f}"
                assert floor, f"no deck at {x:.2f}, {z:.2f}"


def write_scene(root, ship_id, collision, spawn, extinguisher, moving=()):
    """moving: (group, script, pivot, properties) of parts that turn as one; their node stands at the pivot under Fittings."""
    models = f"Assets/Models/{root.lower()}"
    os.makedirs(models, exist_ok=True)
    ext, body = [], []
    total = 0
    pivots = {g: (g.capitalize(), pivot) for g, _, pivot, _ in moving}
    for g, script, pivot, props in moving:
        sid = SCRIPTS.setdefault(script, f"c{len(SCRIPTS)}")
        body.append(f'[node name="{g.capitalize()}" type="Node3D" parent="Fittings" node_paths=PackedStringArray("Ship")]\nposition = {vec(pivot)}\nscript = ExtResource("{sid}")\nShip = NodePath("../..")\n' + "".join(f"{k} = {v}\n" for k, v in props.items()))
    for (group, material), faces in sorted(parts.items()):
        path = f"{models}/{group}_{material}.obj"
        parent, origin = pivots.get(group, ("", (0, 0, 0)))
        if parent:
            faces = [([tuple(a - b for a, b in zip(q, origin)) for q in f[0]], f[1]) if is_smooth(f) else tuple(tuple(a - b for a, b in zip(q, origin)) for q in f) for f in faces]
        total += write_obj(path, faces)
        ext.append(f'[ext_resource type="ArrayMesh" path="res://{path}" id="{group}_{material}"]')
        extra = "" if group in ("ext", *pivots) and material in CAST else "cast_shadow = 0\n"
        if group == "int":
            extra += "visibility_range_end = 45.0\nvisibility_range_end_margin = 5.0\n"
        body.append(f'[node name="{group.capitalize()}{material.capitalize()}" type="MeshInstance3D" parent="Fittings{'/' + parent if parent else ''}"]\nmesh = ExtResource("{group}_{material}")\n'
                    f'material_override = SubResource("{material}")\n{extra}')
    subs = []
    for m in sorted({m for _, m in parts} | {"strip"}):
        if m in PLAIN:
            subs.append(f'[sub_resource type="StandardMaterial3D" id="{m}"]\n{PLAIN[m]}')
        else:
            subs.append(f'[sub_resource type="ShaderMaterial" id="{m}"]\n' + "\n".join(f"{k} = {v}" for k, v in surfaces.params(**MATERIALS[m], free_form=True).items()) + "\n")
    shapes, grid, sizes, used = [], [], {}, set()
    for name, lo, hi in colliders:
        size = vec([b - a for a, b in zip(lo, hi)])
        if size not in sizes:
            sizes[size] = f"b{len(sizes)}"
            subs.append(f'[sub_resource type="BoxMesh" id="{sizes[size]}"]\nsize = {size}\n')
        i, unique = 1, name
        while unique in used:
            i += 1
            unique = f"{name}{i}"
        used.add(unique)
        grid.append(f'[node name="{unique}" type="MeshInstance3D" parent="Hull"]\nvisible = false\nposition = {vec([(a + b) / 2 for a, b in zip(lo, hi)])}\nmesh = SubResource("{sizes[size]}")\n')
    for i, (name, lo, hi) in enumerate(collision):
        subs.append(f'[sub_resource type="BoxShape3D" id="shape{i}"]\nsize = {vec([b - a for a, b in zip(lo, hi)])}\n')
        shapes.append(f'[node name="{name}" type="CollisionShape3D" parent="."]\nposition = {vec([(a + b) / 2 for a, b in zip(lo, hi)])}\nshape = SubResource("shape{i}")\n')
    subs.append('[sub_resource type="CylinderMesh" id="bottle"]\ntop_radius = 0.075\nbottom_radius = 0.075\nheight = 0.42\nmaterial = SubResource("red")\n')
    if ("int", "red") not in parts:
        subs.insert(0, '[sub_resource type="ShaderMaterial" id="red"]\n' + "\n".join(f"{k} = {v}" for k, v in surfaces.params(**MATERIALS["red"], free_form=True).items()) + "\n")
    ctrl, inside = (SCRIPTS.setdefault(p, f"c{len(SCRIPTS)}") for p in ("Gameplay/Ships/ShipController.cs", "Gameplay/Ships/ShipInterior.cs"))
    head = [f'[ext_resource type="Script" path="res://{p}" id="{i}"]' for p, i in SCRIPTS.items()]
    head.append('[ext_resource type="Texture2D" path="res://Assets/Branding/Manufacturers/celandine/logo.png" id="logo"]')
    resources = surfaces.ext_resources().splitlines()
    resources = [r for r in resources if any(r.split('id="')[1].split('"')[0] + '")' in s for s in subs)]
    with open(f"Scenes/Ships/{root}.tscn", "w") as f:
        f.write("[gd_scene format=3]\n\n" + "\n".join(head + resources + ext) + "\n\n" + "\n".join(subs) + "\n")
        f.write(f'[node name="{root}" type="RigidBody3D"]\ncan_sleep = false\ngravity_scale = 0.0\ncenter_of_mass_mode = 1\nlinear_damp_mode = 1\nangular_damp_mode = 1\n'
                f'script = ExtResource("{ctrl}")\nDefinitionPath = "res://Data/Ships/{ship_id}.json"\n\n')
        f.write("\n".join(shapes) + f'\n[node name="Hull" type="Node3D" parent="." node_paths=PackedStringArray("SpawnPoint")]\nscript = ExtResource("{inside}")\nSpawnPoint = NodePath("SpawnPoint")\n\n')
        f.write("\n".join(grid) + f'\n[node name="SpawnPoint" type="Marker3D" parent="Hull"]\nposition = {vec(spawn)}\n\n[node name="Fittings" type="Node3D" parent="."]\n\n')
        f.write("\n".join(body) + f'\n[node name="Extinguisher" type="MeshInstance3D" parent="Fittings"]\nposition = {vec(extinguisher)}\ncast_shadow = 0\nmesh = SubResource("bottle")\n\n' + "\n".join(nodes))
    print(f"Scenes/Ships/{root}.tscn: {len(body)} meshes, {len(nodes)} nodes, {len(grid)} colliders, {total} triangles")


def deg_list(cuts, step):
    """Angles all the way round with the given cut lines exactly on the grid."""
    cuts = sorted({c for c in cuts} | {-90.0, 270.0})
    out = []
    for a, b in zip(cuts, cuts[1:]):
        n = max(1, round((b - a) / step))
        out += [a + (b - a) * k / n for k in range(n)]
    return out + [270.0]


def row_list(z0, z1, cuts, step):
    cuts = sorted({z0, z1, *cuts})
    out = []
    for a, b in zip(cuts, cuts[1:]):
        n = max(1, round((b - a) / step))
        out += [a + (b - a) * k / n for k in range(n)]
    return out + [z1]


# --- family rooms: every Celandine ship so far has the same flight deck, side airlock and engineering room -----------

NOSE = [
    (-11.75, 0.10, -0.24, -0.44, 2.0), (-11.6, 0.42, 0.02, -0.66, 2.0), (-11.2, 0.88, 0.24, -0.90, 2.0), (-10.4, 1.42, 0.62, -1.12, 2.1),
    (-9.5, 1.90, 1.14, -1.28, 2.3), (-8.5, 2.32, 1.72, -1.40, 2.5), (-7.2, 2.92, 2.20, -1.50, 2.7)]
GLASS_V = (-10.15, -9.0, -7.75, -6.7)       # glazing rows; bars between them
GLASS_D = (27.0, 58.0, 122.0, 153.0)
HATCH = dict(z0=-0.3, z1=1.3, y0=DECK, y1=1.5, x=-4.2)      # the hull must be 4.15 m half wide there
JAMB = 0.15
CEIL, LOW, ENG = 1.85, 1.6, 1.7             # ceilings: rooms, cockpit and airlock, engineering


def brow(hull, dz):
    """Glazing bars and the inner lining of the nose."""
    rows_v = [v + dz for v in GLASS_V]
    # Glazing bars: a dark wrap round the brow, one arch and two spines
    for v in (rows_v[0], rows_v[-1]):
        hull.ribbon("ext", "trim", [(v, d) for d in range(27, 154, 7)], 0.11, 0.022)
    for v in rows_v[1:-1]:
        hull.ribbon("ext", "trim", [(v, d) for d in range(27, 154, 7)], 0.06, 0.014, 0.05)
    for d in GLASS_D:
        w = 0.11 if d in (GLASS_D[0], GLASS_D[-1]) else 0.06
        hull.ribbon("ext", "trim", [(rows_v[0] + (rows_v[-1] - rows_v[0]) * k / 14, d) for k in range(15)], w, 0.022 if w > 0.1 else 0.014, 0.05)
    # Inside of the skin round the cockpit, below and behind the glass
    rows = [dz - 10.6 + 0.35 * k for k in range(15)]
    for lo, hi in ((-20, GLASS_D[0]), (GLASS_D[-1], 200)):
        hull.patch("int", "smooth", rows, lambda v: lo, lambda v: hi, 8, -0.09, inward=True)
    hull.patch("int", "smooth", [dz - 6.7 + 0.24 * k for k in range(6)], lambda v: GLASS_D[0], lambda v: GLASS_D[-1], 22, -0.09, inward=True)


def revolve_y(profile, n=24):
    """A smooth dome standing on Y from (height, radius) pairs, as plain faces (place() turns points only)."""
    rows = [[(r * math.cos(math.tau * k / n), h, -r * math.sin(math.tau * k / n)) for k in range(n)] for h, r in profile]
    return solid([[p for p in row] for row in rows if True][:-1] + [[(p[0] * 0.05, profile[-1][0], p[2] * 0.05) for p in rows[0]]])


def cockpit(hull, dz):
    """The family flight deck, for a nose built from NOSE. Call inside `at(dz)`."""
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
            w = hull.at(z + dz)[0] * 0.985 - 0.09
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


def portal(hull, dz):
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
            w = -hull.point(z + dz, hull.deg_at(z + dz, y, True))[0]
            block("trim", (x + 0.05, y - 0.04, z - 0.05), (-w + 0.05, y + 0.04, z + 0.05), 0.01, "ext")
    # Flood lights over the hatch and grab bars beside it
    for z in (z0 + 0.25, 0.5, z1 - 0.25):
        block("trim", (x - 0.12, y1 + 0.16, z - 0.17), (-3.95, y1 + 0.27, z + 0.17), 0.02, "ext")
        block("lamp", (x - 0.10, y1 + 0.145, z - 0.14), (x + 0.08, y1 + 0.165, z + 0.14), 0.005, "ext")
    add("ext", "yellow", tube([(-4.0, 0.0, z0 - 0.28), (-4.22, 0.05, z0 - 0.28), (-4.22, 1.25, z0 - 0.28), (-4.0, 1.3, z0 - 0.28)], 0.018, 10))
    nodes.append(f'[node name="HatchFlood" type="SpotLight3D" parent="Fittings"]\ntransform = {transform((0, 0, -1), unit((-0.75, 0.66, 0)), unit((0.66, 0.75, 0)), (-4.15, 1.6, 0.5 + dz))}\n'
                 'light_color = Color(0.92, 0.96, 1, 1)\nlight_energy = 2.5\nspot_range = 7.0\nspot_angle = 48.0\n')


def airlock_room():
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


def engineering_room():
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


def cockpit_stations(second, prompt2):
    """Seats and displays of the family flight deck. Call inside `at(dz)`."""
    for n, s, role, prompt in (("PilotSeat", -1, 0, "Sit in pilot seat"), (second, 1, 1, prompt2)):
        script_node(n, "Gameplay/Interaction/PilotSeat.cs", (s * 0.8, 0.25, -6.9), {"EyeOffset": "Vector3(0, 0.85, 0.12)", "ExitOffset": f"Vector3({-s * 0.75}, -0.75, 0.85)", "Role": role, "Prompt": f'"{prompt}"'})
    mfd = "Presentation/Cockpit/CockpitMfd.cs"
    for n, x, yaw, page in (("MfdPilotRadar", -1.22, 0.3, 1), ("MfdPilotSystems", -0.78, 0.0, 0), ("MfdPilotNav", -0.34, -0.25, 3),
                            ("MfdRightPower", 0.34, 0.25, 4), ("MfdRightDamage", 0.78, 0.0, 2), ("MfdRightRadar", 1.22, -0.3, 1)):
        script_node(n, mfd, (x, 0.66, -8.06 + 0.10 * abs(yaw)), {"Page": page, "SizeM": "Vector2(0.38, 0.29)"}, rot=(-0.28, yaw, 0))
    script_node("MasterCaution", "Presentation/Cockpit/MasterCaution.cs", (0, 0.56, -7.95), {}, rot=(-0.3, 0, 0))
    script_node("CanopyHud", "Presentation/Diegetic/CanopyHud.cs", (-0.8, 0.98, -7.75), {}, rot=(0.1, 0, 0))
    script_node("FleetConsole", "Gameplay/Interaction/FleetConsole.cs", (1.45, 0.34, -7.25), {"SizeM": "Vector2(0.3, 0.2)"}, rot=(-0.4, -0.9, 0), paths=())


def airlock_stations(lock_id):
    """The hatch, its handle and both cycle panels. Call inside `at(dz)`."""
    dz = OFFSET[0]
    y90 = math.pi / 2
    x, zc, h = HATCH["x"], 0.5, 0.5
    script_node("Airlock", "Gameplay/Interaction/Airlock.cs", (-3.74, 0.6, 1.55), {
        "OuterOffset": f"Vector3({x - 1.1}, 0.4, {zc + dz:g})", "InnerStandPoint": f"Vector3(-2.4, {DECK}, {zc + dz:g})", "AirlockId": f'"{lock_id}"', "Prompt": '"Open the outer hatch"',
        "OpeningCenter": f"Vector3({x}, {h}, {zc + dz:g})", "OpeningNormal": "Vector3(-1, 0, 0)", "OpeningSize": "Vector2(1.6, 2)", "PanelMaterial": 'SubResource("white")'})
    block("trim", (-3.8, 0.45, 1.45), (-3.75, 0.75, 1.65), 0.01)
    block("yellow", (-3.755, 0.50, 1.52), (-3.70, 0.70, 1.56), 0.01)
    script_node("AirlockPanel", "Gameplay/Interaction/AirlockPanel.cs", (-1.8, 0.95, -0.875), {"AirlockId": f'"{lock_id}"'})
    script_node("AirlockPanelInside", "Gameplay/Interaction/AirlockPanel.cs", (-0.97, 0.95, -0.55), {"AirlockId": f'"{lock_id}"'}, rot=(0, y90, 0))


if __name__ == "__main__":
    s = Shell([(-2, 0.5, 0.5, -0.5, 2), (0, 1.0, 1.0, -1.0, 2), (2, 0.5, 0.5, -0.5, 2)])
    assert math.isclose(s.raw(0, 0)[0], 1.0) and s.normal(0, 90)[1] > 0.99 and s.normal(0, 0)[0] > 0.99, "outward normals"
    for f in revolve([(0, 1), (1, 1)], 0, 0, 12):
        n, p = normal(tuple(f[0])), f[0][0]
        assert n[0] * p[0] + n[1] * p[1] > 0, "a revolved outside faces out"
    assert s.inside(0.5, 0, 0, 0.1) and not s.inside(0.95, 0, 0, 0.1)
    print("ok")
