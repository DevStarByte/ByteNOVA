#!/usr/bin/env python3
"""The Petrel's fittings: armour fairings, machinery and furnishing detail, imported by petrel_scene.py.

Everything sits under "Fittings" beside Hull, so none of it collides. Parts of one zone and material are merged into one
.obj in ship coordinates (Assets/Models/petrel): thousands of parts, a few dozen draw calls.
"""
import math
import os
import random

import meshes
import surfaces

MODELS = "Assets/Models/petrel"
PORT, STBD = (0, -math.pi / 2, 0), (0, math.pi / 2, 0)   # label facing -X / +X
AFT, FWD = (0, 0, 0), (0, math.pi, 0)                    # label facing +Z / -Z

MATS = {
    "hull": dict(rgb=(0.52, 0.53, 0.54), metallic=0.15, rough=0.48, plate=(1.6, 0.9), fasteners=True, wear=0.45, grime=0.55),
    "armor": dict(rgb=(0.30, 0.32, 0.34), metallic=0.25, rough=0.5, plate=(1.4, 1.0), fasteners=True, wear=0.55),
    "accent": dict(rgb=(0.30, 0.095, 0.06), metallic=0.1, rough=0.55, plate=(1.4, 1.0), wear=0.6, grime=0.6),
    "panel": dict(rgb=(0.50, 0.51, 0.51), rough=0.55, wear=0.25, grime=0.35),
    "frame": dict(rgb=(0.24, 0.25, 0.27), metallic=0.6, rough=0.45),
    "dark": dict(rgb=(0.07, 0.075, 0.08), metallic=0.3, rough=0.55),
    "steel": dict(rgb=(0.55, 0.56, 0.57), metallic=0.9, rough=0.35, wear=0.2),
    "bell": dict(rgb=(0.36, 0.31, 0.27), metallic=0.45, rough=0.42, wear=0.2),
    "copper": dict(rgb=(0.50, 0.36, 0.22), metallic=0.8, rough=0.4),
    "foil": dict(rgb=(0.8, 0.62, 0.3), metallic=0.8, rough=0.5, tile="foil", wear=0),
    "warn": dict(rgb=(0.75, 0.52, 0.08), metallic=0.1, rough=0.6, wear=0.6),
    "red": dict(rgb=(0.55, 0.07, 0.05), metallic=0.1, rough=0.5),
    "cloth": dict(rgb=(0.55, 0.60, 0.70), rough=0.95, tile="fabric", wear=0, grime=0.2),
    "leather": dict(rgb=(0.95, 0.88, 0.8), rough=0.8, tile="leather", wear=0, grime=0.2),
    "strap": dict(rgb=(0.55, 0.42, 0.2), rough=0.95, tile="fabric", wear=0),
}
parts = {}      # (zone, material) -> faces; a face is a list of points, or (points, normals) on round parts
labels = []     # Label3D node texts
clear = []      # (zones it binds, what, lo, hi): space no fitting may enter


# ------------------------------------------------------------------------------------------------ shapes
def add(zone, m, faces):
    parts.setdefault((zone, m), []).extend(faces)


def loft(zone, m, sections, axis="z", caps=True):
    """A convex solid through [(depth, [(a, b), ...])]: (a, b) is (x, y) along z, (z, y) along x, (x, z) along y."""
    place = {"z": lambda a, b, d: (a, b, d), "x": lambda a, b, d: (d, b, a), "y": lambda a, b, d: (a, d, b)}[axis]
    faces = meshes.loft([[place(a, b, d) for a, b in poly] for d, poly in sections], (caps, caps))
    pts = [p for f in faces for p in f]
    mid = [sum(p[i] for p in pts) / len(pts) for i in range(3)]
    out = []
    for f in faces:
        n = meshes.normal(tuple(f))
        if n:
            c = [sum(p[i] for p in f) / len(f) - mid[i] for i in range(3)]
            out.append(list(f) if sum(a * b for a, b in zip(n, c)) > 0 else list(f)[::-1])
    add(zone, m, out)


def box(zone, m, lo, hi, c=0.0):
    """Box between two corners, edges cut by c."""
    lo, hi = [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]
    if not c:
        return loft(zone, m, [(z, [(lo[0], lo[1]), (hi[0], lo[1]), (hi[0], hi[1]), (lo[0], hi[1])]) for z in (hi[2], lo[2])])
    c = min([c] + [(b - a) * 0.45 for a, b in zip(lo, hi)])
    w, h, x, y = (hi[0] - lo[0]) / 2, (hi[1] - lo[1]) / 2, (hi[0] + lo[0]) / 2, (hi[1] + lo[1]) / 2
    cut = lambda i, c: [(px, py) for px, py, _ in meshes.chamfered(w - i, h - i, c, 0, x, y)]
    loft(zone, m, [(hi[2], cut(c, c * 0.5)), (hi[2] - c, cut(0, c)), (lo[2] + c, cut(0, c)), (lo[2], cut(c, c * 0.5))])


def turned(zone, m, a, b, profile, n=20, arc=(0.0, 1.0)):
    """A turned part on the axis a->b: profile [(radius, distance from a)], outer side when the distance grows; smooth round the axis."""
    d = [q - p for p, q in zip(a, b)]
    size = math.sqrt(sum(v * v for v in d))
    d = [v / size for v in d]
    u = (0.0, 0.0, 1.0) if abs(d[2]) < 0.9 else (1.0, 0.0, 0.0)
    e = [u[1] * d[2] - u[2] * d[1], u[2] * d[0] - u[0] * d[2], u[0] * d[1] - u[1] * d[0]]
    s = math.sqrt(sum(v * v for v in e))
    e = [v / s for v in e]
    f = [d[1] * e[2] - d[2] * e[1], d[2] * e[0] - d[0] * e[2], d[0] * e[1] - d[1] * e[0]]
    ring = []
    for i in range(n + 1):
        t = math.tau * (arc[0] + (arc[1] - arc[0]) * i / n)
        ring.append([math.cos(t) * p + math.sin(t) * q for p, q in zip(e, f)])
    at = lambda i, r, t: tuple(p + ring[i][k] * r + d[k] * t for k, p in enumerate(a))
    faces = []
    for (r0, t0), (r1, t1) in zip(profile, profile[1:]):
        k = math.hypot(t1 - t0, r1 - r0)
        if k < 1e-6:
            continue
        nr, nt = (t1 - t0) / k, (r0 - r1) / k
        for i in range(n):
            na, nb = ([ring[j][q] * nr + d[q] * nt for q in range(3)] for j in (i, i + 1))
            corners = [(at(i, r0, t0), na), (at(i + 1, r0, t0), nb), (at(i + 1, r1, t1), nb), (at(i, r1, t1), na)]
            corners = [c for q, c in enumerate(corners) if c[0] != corners[q - 1][0]]   # a cone's tip
            faces.append(([c[0] for c in corners], [c[1] for c in corners]))
    add(zone, m, faces)


def rod(zone, m, a, b, r, n=8):
    size = math.dist(a, b)
    turned(zone, m, a, b, [(0.0, 0.0), (r, 0.0), (r, size), (0.0, size)], n)


def pipe(zone, m, pts, r, clamps=0.0, n=8):
    """A pipe run with a coupling at every bend and a clamp every so many metres."""
    for a, b in zip(pts, pts[1:]):
        rod(zone, m, a, b, r, n)
        size = math.dist(a, b)
        for k in range(1, int(size / clamps) + 1 if clamps else 0):
            p, q = ([u + (v - u) * min(1.0, (k * clamps + o) / size) for u, v in zip(a, b)] for o in (-0.02, 0.02))
            rod(zone, "frame", p, q, r * 1.35, n)
    for a, p, b in zip(pts, pts[1:], pts[2:]):
        for q in (a, b):
            step = [(v - u) / math.dist(p, q) * r * 1.6 for u, v in zip(p, q)]
            rod(zone, m, [u - v * 0.75 for u, v in zip(p, step)], [u + v for u, v in zip(p, step)], r * 1.25, n)


def handle(zone, m, a, b, out, r=0.012):
    """A grab bar from a to b standing off its wall by the vector out."""
    p, q = ([u + v for u, v in zip(e, out)] for e in (a, b))
    pipe(zone, m, [a, p, q, b], r, n=6)


def label(zone, text, pos, rot, height, rgb=(0.85, 0.85, 0.82), alpha=0.9):
    """Stencilled text; height is the capital height in metres."""
    # shortcut: the engine's built-in font; swap in a stencil face when the project has one
    labels.append((zone, f'''type="Label3D" parent="Fittings"]
position = Vector3({pos[0]:.4g}, {pos[1]:.4g}, {pos[2]:.4g})
rotation = Vector3({rot[0]:.4g}, {rot[1]:.4g}, {rot[2]:.4g})
pixel_size = {height / 70:.5g}
shaded = true
double_sided = false
modulate = Color({rgb[0]}, {rgb[1]}, {rgb[2]}, {alpha})
text = "{text}"
font_size = 96
outline_size = 0
''', 0 if zone == "ext" else 12))


# ------------------------------------------------------------------------------------------------ exterior
def side(s, pts):
    return [(s * x, y) for x, y in pts]


def slab(s, x0, x1, y0, y1, c):
    """Section of a side fairing: x0 inboard, the outboard corners cut."""
    return side(s, [(x0, y0), (x1 - c, y0), (x1, y0 + c), (x1, y1 - c), (x1 - c, y1), (x0, y1)])


def bow(hw, top, bot, ct, cb):
    return [(hw - cb, bot), (hw, bot + cb), (hw, top - ct), (hw - ct * 1.6, top), (-hw + ct * 1.6, top), (-hw, top - ct), (-hw, bot + cb), (-hw + cb, bot)]


def segments(z0, z1, n, gap=0.025):
    d = (z1 - z0) / n
    return [(z0 + d * k + gap / 2, z0 + d * (k + 1) - gap / 2) for k in range(n)]


def greeble(rng, spot, lift, zone="ext"):
    """One small fitting in the rectangle spot = (u0, v0, u1, v1); lift(lo, hi, m, c) places a box given as (u, v, height)."""
    u0, v0, u1, v1 = spot
    kind = rng.choice(("plate", "plate", "hatch", "vent", "box", "cleat"))
    if kind == "plate":
        lift((u0, v0, -0.01), (u1, v1, 0.035), rng.choice(("armor", "hull")), 0.015)
    elif kind == "hatch":
        lift((u0, v0, -0.01), (u1, v1, 0.03), "armor", 0.012)
        lift((u0 + 0.05, v0 + 0.05, 0.02), (u1 - 0.05, v1 - 0.05, 0.045), "hull", 0.01)
        mid = (u0 + u1) / 2
        lift((mid - 0.1, v1 - 0.14, 0.09), (mid + 0.1, v1 - 0.115, 0.11), "warn", 0.005)
        for u in (mid - 0.1, mid + 0.08):
            lift((u, v1 - 0.14, 0.04), (u + 0.02, v1 - 0.115, 0.1), "warn", 0)
        for u in (u0 + 0.08, u1 - 0.16):
            lift((u, v0 + 0.01, 0.02), (u + 0.08, v0 + 0.06, 0.065), "frame", 0.01)
    elif kind == "vent":
        lift((u0, v0, -0.01), (u1, v1, 0.02), "dark", 0)
        for lo, hi in (((u0, v0), (u1, v0 + 0.04)), ((u0, v1 - 0.04), (u1, v1)), ((u0, v0), (u0 + 0.04, v1)), ((u1 - 0.04, v0), (u1, v1))):
            lift((*lo, 0), (*hi, 0.06), "frame", 0.008)
        n = int((v1 - v0 - 0.08) / 0.06)
        for k in range(n):
            v = v0 + 0.06 + 0.06 * k
            lift((u0 + 0.04, v, 0.01), (u1 - 0.04, v + 0.018, 0.05), "armor", 0)
    elif kind == "box":
        lift((u0 + 0.08, v0 + 0.08, -0.01), (u1 - 0.08, v1 - 0.08, 0.11), "armor", 0.025)
        lift((u0 + 0.14, v0 + 0.14, 0.1), (u1 - 0.14, v1 - 0.14, 0.13), "frame", 0.01)
        lift((u0, (v0 + v1) / 2 - 0.03, 0), (u1, (v0 + v1) / 2 + 0.03, 0.04), "dark", 0.01)
    else:   # tie-down cleat on its doubler plate
        u, v = (u0 + u1) / 2, (v0 + v1) / 2
        lift((u - 0.14, v - 0.1, -0.01), (u + 0.14, v + 0.1, 0.02), "frame", 0.01)
        lift((u - 0.1, v - 0.02, 0.06), (u + 0.1, v + 0.02, 0.09), "warn", 0.01)
        for q in (-0.05, 0.03):
            lift((u + q, v - 0.02, 0.01), (u + q + 0.02, v + 0.02, 0.07), "warn", 0)


def scatter(rng, area, taken, lift, n):
    """Up to n greebles on a surface area (u0, v0, u1, v1) that miss the taken rectangles and each other."""
    taken = list(taken)
    for _ in range(n * 6):
        w, h = rng.choice(((0.5, 0.7), (0.7, 0.5), (0.4, 0.4), (0.9, 0.6), (0.5, 1.0)))
        u, v = rng.uniform(area[0], area[2] - w), rng.uniform(area[1], area[3] - h)
        u, v = round(u / 0.05) * 0.05, round(v / 0.05) * 0.05
        spot = (u, v, u + w, v + h)
        if any(spot[0] < t[2] + 0.06 and spot[2] > t[0] - 0.06 and spot[1] < t[3] + 0.06 and spot[3] > t[1] - 0.06 for t in taken):
            continue
        taken.append(spot)
        greeble(rng, spot, lift)
        n -= 1
        if not n:
            return


def on_y(y, up):
    """lift() for a deck (up=1) or belly (up=-1) at height y: u = x, v = z."""
    return lambda lo, hi, m, c: box("ext", m, (lo[0], y + up * lo[2], lo[1]), (hi[0], y + up * hi[2], hi[1]), c)


def on_x(x, s):
    """lift() for a side wall at s*x: u = z, v = y."""
    return lambda lo, hi, m, c: box("ext", m, (s * (x + lo[2]), lo[1], lo[0]), (s * (x + hi[2]), hi[1], hi[0]), c)


def exterior():
    E = "ext"
    # Bow: a raked wedge under the glazing over the stepped nose; undercut so the chin guns fire past it
    loft(E, "hull", [(-15.55, bow(2.66, 0.45, -1.66, 0.22, 0.3)), (-16.32, bow(2.3, 0.40, -1.5, 0.2, 0.2))])
    loft(E, "hull", [(-16.32, bow(2.3, 0.40, -0.95, 0.2, 0.1)), (-16.95, bow(1.85, 0.27, -0.95, 0.2, 0.1)),
                     (-17.42, bow(1.2, 0.11, -0.86, 0.18, 0.1)), (-17.6, bow(0.8, -0.02, -0.7, 0.15, 0.1))])
    loft(E, "armor", [(-16.3, bow(1.42, -0.8, -1.14, 0.02, 0.01)), (-16.93, bow(1.41, -0.8, -1.12, 0.02, 0.01)), (-17.43, bow(0.88, -0.75, -0.9, 0.02, 0.02))])
    for lo, hi in ((0.06, 1.05), (-1.05, -0.06)):
        loft(E, "armor", [(z, [(lo * w, y), (hi * w, y), (hi * w, y + 0.035), (lo * w, y + 0.035)]) for z, y, w in ((-16.0, 0.405, 1.25), (-16.32, 0.39, 1.2), (-16.95, 0.26, 1.0), (-17.35, 0.125, 0.72))])
    turned(E, "frame", (0, -0.35, -17.4), (0, -0.35, -18), [(0.62, 0.0), (0.62, 0.2), (0.56, 0.24), (0.47, 0.24), (0.47, 0.1)], 28)
    for x, y in ((-0.62, -0.55), (0.62, -0.55), (0.62, -0.15)):   # air data and field probes
        rod(E, "steel", (x, y, -17.5), (x, y, -18.0), 0.014, 6)
        rod(E, "frame", (x, y, -17.5), (x, y, -17.7), 0.03, 8)
    box(E, "frame", (-0.2, -1.2, -16.85), (0.2, -1.1, -16.45), 0.02)   # chin camera ball
    turned(E, "dark", (0, -1.12, -16.65), (0, -1.6, -16.65), [(0.17, 0), (0.17, 0.12), (0.145, 0.22), (0.09, 0.29), (0, 0.31)], 20)
    turned(E, "steel", (0, -1.24, -16.79), (0, -1.24, -16.9), [(0.07, 0), (0.07, 0.05), (0.05, 0.05)], 16)
    # Raked brow and cheeks round the windscreen
    loft(E, "armor", [(-15.55, bow(2.64, 2.52, 1.99, 0.2, 0.02)), (-16.2, bow(2.5, 2.24, 2.13, 0.03, 0.02))])
    for s in (-1, 1):
        loft(E, "armor", [(0.2, [(s * 2.46, -15.56), (s * 2.64, -15.56), (s * 2.6, -16.02), (s * 2.46, -16.08)]),
                          (2.14, [(s * 2.46, -15.56), (s * 2.64, -15.56), (s * 2.6, -15.98), (s * 2.46, -16.02)])], "y")
        turned(E, "frame", (s * 1.5, -1.25, -16.3), (s * 1.5, -1.25, -17), [(0.24, 0), (0.22, 0.06), (0.12, 0.06), (0.12, 0)], 20)
        box(E, "frame", (s * 1.6, 0.0, -17.02), (s * 1.95, 0.16, -16.7), 0.03)
        box(E, "lamp", (s * 1.64, 0.03, -17.04), (s * 1.78, 0.13, -17.0))
        # Shoulders and bilges: the hull's long edges, cut back by sloped armour
        port = s < 0
        shoulder = [(2.46, 1.87), (2.72, 1.87), (2.72, 2.12), (2.32, 2.66), (2.02, 2.66), (1.93, 2.45)]
        bilge = [(2.46, -0.62), (2.74, -0.62), (2.74, -1.02), (2.4, -1.72), (2.0, -1.72), (2.1, -1.6)]
        runs = [(-15.5, -6.62, 4)] + ([] if port else [(-6.6, -2.35, 2)])
        for z0, z1, n in runs:
            for k, (a, b) in enumerate(segments(z0, z1, n)):
                m = "accent" if n == 4 and k == 2 else "hull"
                loft(E, m, [(a, side(s, shoulder)), (b, side(s, shoulder))])
                loft(E, "armor", [(a, side(s, bilge)), (b, side(s, bilge))])
        # Side: armour belt under the windows, deep window reveals
        for a, b in [(-15.4, -12.55), (-11.45, -9.62), (-9.38, -8.35 if port else -7.05)] + ([] if port else [(-5.95, -4.0)]):
            box(E, "armor", (s * 2.6, -0.55, a), (s * 2.71, 0.3, b), 0.03)
        for a, b in ((-15.5, -14.64), (-13.36, -12.94), (-11.06, -10.02)):
            box(E, "hull", (s * 2.42, 0.42, a), (s * 2.61, 1.63, b), 0.02)
        for a, b in ((-14.6, -13.4), (-12.9, -11.1)):
            for y0, y1 in ((0.37, 0.43), (1.62, 1.68)):
                box(E, "frame", (s * 2.44, y0, a - 0.06), (s * 2.68, y1, b + 0.06), 0.015)
        # Crew hull to cargo hull: long sloped faces instead of a step; port, the airlock pod runs into it
        if port:
            loft(E, "hull", [(-8.3, slab(s, 2.5, 2.68, -1.0, 1.75, 0.08)), (-6.55, slab(s, 2.5, 4.04, -1.4, 2.24, 0.25))])
            loft(E, "hull", [(-3.86, slab(s, 2.5, 4.04, -1.4, 2.24, 0.25)), (-2.02, slab(s, 2.5, 3.5, -1.55, 2.88, 0.25))])
            for z0, z1 in ((-6.5, -5.22), (-5.18, -3.9)):
                loft(E, "armor", [(z, side(s, [(2.65, 2.2), (4.03, 2.2), (4.03, 2.3), (3.55, 2.55), (2.65, 2.64)])) for z in (z0, z1)])
                loft(E, "armor", [(z, side(s, [(2.65, -1.38), (4.03, -1.38), (3.6, -1.66), (2.65, -1.72)])) for z in (z0, z1)])
        else:
            loft(E, "hull", [(-4.0, slab(s, 2.5, 2.68, -1.3, 1.75, 0.08)), (-2.02, slab(s, 2.5, 3.5, -1.55, 2.88, 0.25))])
        loft(E, "armor", [(z, side(s, [(1.56, 2.35), (2.66, 2.35), (2.66, y), (1.56, y)])) for z, y in ((-3.5, 2.44), (-2.02, 2.93))])
        # Cargo hull
        shoulder = [(3.3, 2.36), (3.62, 2.36), (3.62, 2.46), (3.12, 3.1), (2.78, 3.1), (2.62, 2.9)]
        bilge = [(3.3, -0.95), (3.6, -0.95), (3.6, -1.18), (3.24, -1.74), (2.98, -1.74), (2.96, -1.6)]
        for k, (a, b) in enumerate(segments(-1.98, 6.98, 6)):
            loft(E, "accent" if k == 0 else "hull", [(a, side(s, shoulder)), (b, side(s, shoulder))])
            loft(E, "armor", [(a, side(s, bilge)), (b, side(s, bilge))])
            if k in (1, 3, 5):   # equipment covers on the belt, proud of it
                box(E, "hull", (s * 3.46, 0.6, a + 0.3), (s * 3.56, 1.7, b - 0.3), 0.03)
                handle(E, "warn", (s * 3.55, 0.9, a + 0.45), (s * 3.55, 1.3, a + 0.45), (s * 0.06, 0, 0))
        pipe(E, "steel", [(s * 3.56, 2.02, -1.8), (s * 3.56, 2.02, 6.9)], 0.035, 0.75)
        pipe(E, "copper", [(s * 3.56, 2.12, -1.8), (s * 3.56, 2.12, 5.2), (s * 3.56, 0.4, 5.2)], 0.025, 0.75)
        # Cargo hull down to the engine hull
        loft(E, "hull", [(7.12, slab(s, 2.7, 3.48, -1.55, 2.9, 0.25)), (8.52, slab(s, 2.7, 2.9, -1.35, 2.2, 0.08))])
        shoulder = [(2.66, 1.85), (2.95, 1.85), (2.95, 2.1), (2.52, 2.62), (2.22, 2.62), (2.1, 2.4)]
        bilge = [(2.66, -0.9), (2.95, -0.9), (2.95, -1.15), (2.55, -1.72), (2.3, -1.72), (2.25, -1.6)]
        for k, (a, b) in enumerate(segments(8.55, 17.2, 4)):
            loft(E, "accent" if k == 3 else "hull", [(a, side(s, shoulder)), (b, side(s, shoulder))])
            loft(E, "armor", [(a, side(s, bilge)), (b, side(s, bilge))])
        loft(E, "armor", [(s * 2.8, [(8.9, -0.5), (16.2, -0.5), (16.2, 0.7), (8.9, 0.7)]), (s * 3.42, [(9.7, -0.22), (15.5, -0.22), (15.5, 0.42), (9.7, 0.42)])], "x")
        nacelle(s)
        wing(s)
        # RCS quads: shroud plate and bells on the bare blocks
        for z, x in ((-14.0, 2.62), (15.0, 2.85)):
            for sy, y in ((-1, -1.4), (1, 2.15)):
                box(E, "frame", (s * (x + 0.05), y - 0.22, z - 0.36), (s * (x + 0.12), y + 0.22, z + 0.36), 0.03)
                for a, d in (((s * (x + 0.24), y, z), (s, 0, 0)), ((s * (x + 0.12), y + sy * 0.17, z), (0, sy, 0)), ((s * (x + 0.12), y, z + math.copysign(0.29, z)), (0, 0, math.copysign(1, z)))):
                    turned(E, "bell", a, [p + q for p, q in zip(a, d)], [(0.05, 0), (0.06, 0.05), (0.095, 0.14), (0.085, 0.14), (0.05, 0.06)], 14)
    loft(E, "armor", [(z, [(-2.68, 2.3), (2.68, 2.3), (2.68, y), (-2.68, y)]) for z, y in ((7.14, 2.93), (8.32, 2.43))])
    loft(E, "armor", [(z, [(-1.54, 2.35), (1.54, 2.35), (1.54, y), (-1.54, y)]) for z, y in ((-2.24, 2.72), (-2.02, 2.93))])
    # Turret: sloped skirt round the room, bearing ring with teeth under the gun house
    plan = lambda hx, hz, c: [(hx, -4 - hz + c), (hx, -4 + hz - c), (hx - c, -4 + hz), (-hx + c, -4 + hz), (-hx, -4 + hz - c), (-hx, -4 - hz + c), (-hx + c, -4 - hz), (hx - c, -4 - hz)]
    loft(E, "armor", [(2.42, plan(1.76, 1.74, 0.35)), (2.78, plan(1.6, 1.68, 0.3)), (2.98, plan(1.24, 1.44, 0.06))], "y", caps=False)
    turned(E, "frame", (0, 3.9, -4), (0, 5, -4), [(1.3, 0.1), (1.42, 0.1), (1.5, 0.16), (1.5, 0.22), (1.4, 0.29), (1.36, 0.29)], 40)
    for k in range(40):
        a = math.tau * k / 40
        x, z = 1.44 * math.cos(a), -4 + 1.44 * math.sin(a)
        rod(E, "steel", (x, 4.1, z), (x, 4.21, z), 0.022, 6)
    # Transom: drive bell, plate field and decoy muzzles
    turned(E, "bell", (0, 0.4, 17.15), (0, 0.4, 19), [(1.02, 0), (0.98, 0.2), (1.08, 0.4), (1.24, 0.62), (1.21, 0.62), (0.9, 0.3)], 36)
    for t in (0.28, 0.42, 0.54):
        turned(E, "frame", (0, 0.4, 17.15 + t), (0, 0.4, 19), [(1.0, 0), (1.06 + t * 0.32, 0), (1.06 + t * 0.32, 0.03), (1.0, 0.03)], 36)
    for s in (-1, 1):
        for y0, y1 in ((-0.65, 0.35), (0.4, 1.15), (1.2, 1.95)):
            box(E, "armor", (s * 1.42, y0, 17.15), (s * 2.6, y1, 17.27), 0.04)
        pipe(E, "copper", [(s * 1.32, -0.6, 17.3), (s * 1.32, 1.6, 17.3), (s * 0.6, 1.85, 17.3)], 0.04, 0.5)
        box(E, "frame", (s * 1.38, -1.2, 17.15), (s * 2.48, -0.82, 17.26), 0.03)
        for k in range(4):
            turned(E, "dark", (s * (1.55 + 0.25 * k), -1.01, 17.2), (s * (1.55 + 0.25 * k), -1.01, 18), [(0.11, 0), (0.11, 0.1), (0.085, 0.1), (0.085, 0.0)], 14)
    # Dish feed, mast feet, blade aerials
    for k in range(3):
        a = math.tau * k / 3
        rod(E, "steel", (0.45 * math.cos(a), 2.63, 13.5 + 0.45 * math.sin(a)), (0, 3.0, 13.5), 0.012, 6)
    turned(E, "dark", (0, 2.94, 13.5), (0, 4, 13.5), [(0.05, 0), (0.07, 0.04), (0.05, 0.16), (0, 0.18)], 12)
    for x, z in ((1.2, 3.0), (-1.2, 5.0)):
        turned(E, "frame", (x, 2.9, z), (x, 4, z), [(0.16, 0), (0.16, 0.05), (0.07, 0.09), (0.05, 0.3), (0.03, 0.32)], 14)
    for x, z in ((-0.9, -9.92), (0.9, -7.95), (0.0, 11.2), (-1.6, 15.8)):
        y = 2.4
        loft(E, "hull", [(y, [(x - 0.03, z), (x, z - 0.25), (x + 0.03, z), (x, z + 0.25)]), (y + 0.5, [(x - 0.012, z + 0.2), (x, z + 0.08), (x + 0.012, z + 0.2), (x, z + 0.28)])], "y")
    for z in (-1.0, 1.5, 4.0, 6.5):     # feet under the spine rails
        for x in (-0.55, 0.55):
            box(E, "warn", (x - 0.03, 2.9, z - 0.02), (x + 0.03, 2.98, z + 0.02))
    # Small fittings on the open plating; taken = what is there already
    rng = random.Random(17)
    rails = [(-0.65, z - 0.15, 0.65, z + 0.15) for z in (-1.0, 1.5, 4.0, 6.5, 8.5)]
    scatter(rng, (-2.6, -1.85, 2.6, 6.85), rails + [(1.0, 2.8, 1.4, 3.2), (-1.4, 4.8, -1.0, 5.2), (-0.1, 0.9, 0.1, 1.1), (-0.1, 4.9, 0.1, 5.1), (-2.6, -1.9, -2.1, 6.9), (2.1, -1.9, 2.6, 6.9)], on_y(2.92, 1), 18)
    scatter(rng, (-2.05, 8.6, 2.05, 16.6), rails + [(-0.6, 12.9, 0.6, 14.1), (-0.1, 10.9, 0.1, 11.5), (-1.7, 15.5, -1.5, 16.1), (1.55, 8.5, 2.05, 16.8)], on_y(2.4, 1), 14)
    scatter(rng, (-1.9, -11.6, 1.9, -2.5), [], on_y(-1.62, -1), 22)
    scatter(rng, (-2.2, 6.4, 2.2, 16.6), [(-2.35, 8.4, 2.35, 10.6)], on_y(-1.62, -1), 20)
    for s in (-1, 1):
        scatter(rng, (8.6, -0.8, 16.6, -0.5), [], on_x(2.85, s), 0)
        scatter(rng, (8.7, 0.75, 16.7, 1.8), [(8.4, -0.2, 9.6, 1.0), (12.4, -0.2, 13.6, 1.0)] + [(z - 0.06, 0, z + 0.06, 2) for z in (9.5, 12.5, 15.5)], on_x(2.85, s), 9)
    scatter(rng, (-9.9, 0.45, -4.1, 1.7), [(-7.0, -0.2, -6.0, 0.8), (-9.56, 0, -9.44, 2), (-6.06, 0, -5.94, 2)], on_x(2.62, 1), 7)
    for s, x, y, z0, z1 in ((-1, 2.3, 2.92, -1.8, 6.8), (1, 2.3, 2.92, -1.8, 6.8), (1, 1.8, 2.4, 8.7, 16.6)):    # armoured conduit runs
        for a, b in segments(z0, z1, 5, 0.12):
            box(E, "armor", (s * (x - 0.16), y - 0.01, a), (s * (x + 0.16), y + 0.09, b), 0.035)
        rod(E, "steel", (s * (x - 0.05), y + 0.04, z0 - 0.1), (s * (x - 0.05), y + 0.04, z1 + 0.1), 0.03)
        rod(E, "copper", (s * (x + 0.06), y + 0.04, z0 - 0.1), (s * (x + 0.06), y + 0.04, z1 + 0.1), 0.025)
    # Markings
    for s, rot in ((-1, PORT), (1, STBD)):
        label(E, "HW-0417", (s * 2.72, -0.13, -13.95 if s < 0 else -13.95), rot, 0.36)
        label(E, "PETREL", (s * 3.51, -0.62, 3.5), rot, 0.34)
        label(E, "HALDEN ORBITAL WORKS", (s * 2.625, 1.95 - 0.32, -8.0) if s > 0 else (s * 2.63, 1.3, -8.88), rot, 0.09 if s > 0 else 0.055)
        label(E, "DANGER  THRUSTER", (s * 2.72, 0.12, -14.9), rot, 0.05, (0.75, 0.2, 0.1))
    label(E, "RESCUE\nCYCLE FROM PANEL", (-4.06, 1.0, -6.28), PORT, 0.035, (0.8, 0.6, 0.15))
    label(E, "0417", (0.0, 2.505, -12.6), (-math.pi / 2, 0, 0), 0.8, alpha=0.7)


def nacelle(s):
    E, x, y = "ext", s * 4.2, 0.1
    ax = lambda z: ((x, y, z), (x, y, z + 1))
    turned(E, "steel", *ax(8.6), [(0.6, 0.5), (0.64, 0.15), (0.72, 0.03), (0.82, 0.0), (0.92, 0.04), (1.0, 0.18), (1.03, 0.6), (0.96, 0.62)], 32)
    turned(E, "dark", *ax(8.45), [(0, 0), (0.09, 0.04), (0.2, 0.2), (0.24, 0.4)], 20)
    for k in range(14):
        a = math.tau * k / 14
        rod(E, "frame", (x + 0.2 * math.cos(a), y + 0.2 * math.sin(a), 8.76), (x + 0.68 * math.cos(a), y + 0.68 * math.sin(a), 8.76), 0.022, 6)
    # Cowl plates between the collars, open on the pylon side
    for b, (z0, z1) in enumerate(((9.3, 10.08), (10.32, 11.88), (12.12, 13.68), (13.92, 15.48))):
        for k in range(8):
            t = k / 8
            if (k * 45 + 22.5) % 360 > 0 and s * math.cos(math.tau * (t + 0.0625)) < -0.75:
                continue
            m = "accent" if b == 3 else ("armor" if (k + b) % 3 == 0 else "hull")
            turned(E, m, *ax(z0), [(0.94, 0), (1.03, 0.02), (1.045, 0.05), (1.045, z1 - z0 - 0.05), (1.03, z1 - z0 - 0.02), (0.94, z1 - z0)], 5, (t + 0.004, t + 0.121))
    # Bell: throat, ribs, coolant tubes and gimbal rams
    turned(E, "bell", *ax(16.95), [(0.74, 0), (0.7, 0.12), (0.76, 0.3), (0.86, 0.55), (0.98, 0.95), (0.95, 0.95), (0.82, 0.55), (0.68, 0.25), (0.64, 0.12)], 36)
    for t, r in ((0.2, 0.75), (0.38, 0.82), (0.56, 0.89), (0.74, 0.945), (0.91, 0.995)):
        turned(E, "steel", *ax(16.95 + t), [(r - 0.05, 0), (r, 0), (r, 0.025), (r - 0.05, 0.025)], 36)
    for k in range(18):
        a = math.tau * k / 18
        c, d = math.cos(a), math.sin(a)
        rod(E, "copper", (x + 0.73 * c, y + 0.73 * d, 17.1), (x + 0.98 * c, y + 0.98 * d, 17.86), 0.016, 5)
    for k in range(4):
        a = math.tau * (k + 0.5) / 4
        c, d = math.cos(a), math.sin(a)
        rod(E, "frame", (x + 1.0 * c, y + 1.0 * d, 15.9), (x + 0.98 * c, y + 0.98 * d, 16.7), 0.055, 10)
        rod(E, "steel", (x + 0.98 * c, y + 0.98 * d, 16.6), (x + 0.86 * c, y + 0.86 * d, 17.4), 0.03, 8)
    pipe(E, "copper", [(x - s * 0.55, y + 0.98, 9.8), (x - s * 0.55, y + 0.98, 15.8), (x - s * 0.55, y + 0.8, 16.5)], 0.04, 0.8)
    pipe(E, "steel", [(x - s * 0.68, y - 0.92, 9.8), (x - s * 0.68, y - 0.92, 15.8)], 0.05, 0.8)


def wing(s):
    E = "ext"
    for z0, z1 in ((1.0, 4.4), (5.2, 8.8)):
        for k in range(7):      # finer fins between the big ones
            x = 4.35 + 2.5 / 7 * (k + 0.5)
            for y0, y1 in ((0.15, 0.24), (-0.24, -0.15)):
                box(E, "copper", (s * x - 0.008, y0, z0 + 0.1), (s * x + 0.008, y1, z1 - 0.1))
        for y in (0.2, -0.2):   # headers at both ends of a panel
            for z in (z0 - 0.02, z1 + 0.02):
                rod(E, "steel", (s * 4.0, y, z), (s * 7.05, y, z), 0.045, 10)
    for y in (0.24, -0.24):
        pipe(E, "steel", [(s * 4.05, y, 0.95), (s * 4.05, y, 8.85)], 0.06, 0.65, 10)
        pipe(E, "copper", [(s * 3.93, y, 1.2), (s * 3.93, y, 8.6)], 0.035, 0.65)
    for z in (2.7, 4.8, 7.0):   # feeds into the hull with a valve
        pipe(E, "steel", [(s * 4.05, 0.24, z), (s * 3.75, 0.5, z), (s * 3.48, 0.5, z)], 0.045)
        turned(E, "red", (s * 3.75, 0.52, z), (s * 3.75, 1, z), [(0.02, 0), (0.02, 0.12), (0.08, 0.12), (0.08, 0.145), (0, 0.145)], 12)
    for z in (1.6, 4.8, 8.0):   # struts to the keel
        rod(E, "frame", (s * 3.45, -1.05, z), (s * 5.6, -0.14, z), 0.06, 10)
        box(E, "frame", (s * 5.45, -0.2, z - 0.14), (s * 5.75, -0.1, z + 0.14), 0.02)
    tip = lambda hw, hh, x=7.35: [(s * x + a, b) for a, b, _ in meshes.chamfered(hw, hh, hw * 0.5, 0)]
    loft(E, "armor", [(0.42, tip(0.16, 0.31)), (-0.5, tip(0.06, 0.1))])
    loft(E, "armor", [(9.18, tip(0.16, 0.31)), (9.8, tip(0.09, 0.16))])
    for z0, z1 in segments(0.6, 9.0, 4, 0.12):
        box(E, "hull", (s * 7.48, -0.2, z0), (s * 7.55, 0.2, z1), 0.03)


# ------------------------------------------------------------------------------------------------ interior
def switches(zone, x0, z0, nx, nz, y, up=1, d=0.075):
    """A block of toggles and caps on a horizontal face at height y (up=-1: hanging from it)."""
    box(zone, "frame", (x0 - 0.04, y, z0 - 0.04), (x0 + d * (nx - 1) + 0.04, y + up * 0.008, z0 + d * (nz - 1) + 0.04))
    for i in range(nx):
        for j in range(nz):
            x, z, k = x0 + d * i, z0 + d * j, (i * 5 + j * 7) % 17
            if k == 0:
                box(zone, "red", (x - 0.018, y, z - 0.018), (x + 0.018, y + up * 0.022, z + 0.018), 0.005)
            elif k in (3, 11):
                box(zone, "lamp", (x - 0.012, y, z - 0.012), (x + 0.012, y + up * 0.016, z + 0.012))
            elif k in (1, 5, 8, 14):
                rod(zone, "dark", (x, y, z), (x, y + up * 0.03, z), 0.016, 7)
            else:
                rod(zone, "steel", (x, y, z), (x, y + up * 0.035, z - 0.012), 0.005, 5)
                rod(zone, "dark", (x, y, z), (x, y + up * 0.012, z), 0.011, 5)


def tray(zone, x, y, z0, z1, w=0.24):
    """Open cable tray along the ceiling with a loose bundle in it."""
    for q in (-w / 2, w / 2):
        box(zone, "frame", (x + q - 0.006, y, z0), (x + q + 0.006, y + 0.06, z1))
    n = round((z1 - z0) / 0.3)
    for k in range(n + 1):
        z = z0 + (z1 - z0) * k / n
        box(zone, "frame", (x - w / 2, y - 0.004, z - 0.015), (x + w / 2, y + 0.006, z + 0.015))
    for i, (m, r) in enumerate((("dark", 0.018), ("accent", 0.011), ("dark", 0.014), ("steel", 0.01), ("dark", 0.02))):
        xs = x - w / 2 + 0.035 + i * (w - 0.07) / 4
        pts = [(xs + 0.012 * math.sin(k * 1.7 + i * 2), y + 0.022 + 0.006 * math.sin(k * 2.3 + i), z0 + (z1 - z0) * k / (n // 2)) for k in range(n // 2 + 1)]
        for a, b in zip(pts, pts[1:]):
            rod(zone, m, a, b, r, 5)


def pad(zone, lo, hi, m="cloth", n=1):
    """Quilted wall padding, split into n cushions along z."""
    for a, b in segments(lo[2], hi[2], n, 0.02):
        box(zone, m, (lo[0], lo[1], a), (hi[0], hi[1], b), 0.02)


def fixture(zone, x, y, z, along="z"):
    """A caged ceiling lamp; its lens is the alarm-driven strip material."""
    a, b = (0.06, 0.22) if along == "z" else (0.22, 0.06)
    box(zone, "frame", (x - a - 0.02, y - 0.02, z - b - 0.02), (x + a + 0.02, y, z + b + 0.02), 0.008)
    box(zone, "strip", (x - a, y - 0.045, z - b), (x + a, y - 0.02, z + b), 0.008)
    for q in (-0.6, 0.0, 0.6):
        dx, dz = (a + 0.01, 0.006) if along == "z" else (0.006, b + 0.01)
        ox, oz = (0, q * b) if along == "z" else (q * a, 0)
        box(zone, "frame", (x + ox - dx, y - 0.055, z + oz - dz), (x + ox + dx, y - 0.043, z + oz + dz))


def door_frame(zone, half, top, z, d):
    """Frame, hazard corners and a sill on one face of a bulkhead at z, standing off by d."""
    for s in (-1, 1):
        box(zone, "frame", (s * (half + 0.01), -0.5, z), (s * (half + 0.09), top + 0.09, z + d), 0.012)
        for y in (-0.35, 0.3, 0.95):
            box(zone, "warn", (s * (half + 0.025), y, z + d), (s * (half + 0.075), y + 0.18, z + d * 1.15))
    box(zone, "frame", (-half - 0.09, top + 0.01, z), (half + 0.09, top + 0.09, z + d), 0.012)


def seat(zone, x, z, y, face, headrest=False):
    """Cushions and a five-point harness on a bare seat (and a headrest if it has none); face = direction the sitter looks: (dx, dz)."""
    dx, dz = face
    def put(m, a0, a1, y0, y1, f0, f1, c=0.0):    # a: across, f: forward of the back's front face
        lo, hi = ((x + dz * a0 + dx * f0, y + y0, z + dx * a0 + dz * f0), (x + dz * a1 + dx * f1, y + y1, z + dx * a1 + dz * f1))
        box(zone, m, lo, hi, c)
    for a in (-0.27, 0.03):
        put("leather", a, a + 0.24, 0.0, 0.05, 0.05, 0.56, 0.02)
    for h in (0.06, 0.26, 0.46, 0.66):
        put("leather", -0.21, 0.21, h, h + 0.185, -0.02, 0.05, 0.02)
    for s in (-1, 1):
        put("leather", s * 0.22, s * 0.3, 0.05, 0.8, -0.02, 0.09, 0.025)      # bolsters
        put("strap", s * 0.09 - 0.025, s * 0.09 + 0.025, 0.12, 0.84, 0.05, 0.058)
        put("strap", s * 0.06, s * 0.27, 0.05, 0.058, 0.13, 0.18)
        put("steel", s * 0.09 - 0.035, s * 0.09 + 0.035, 0.5, 0.54, 0.055, 0.068, 0.004)
    put("steel", -0.035, 0.035, 0.05, 0.075, 0.12, 0.19, 0.01)
    # shell, frame tubes and headrest posts behind; -0.15 is the bare seat's rear face
    put("frame", -0.25, 0.25, 0.1, 0.78, -0.18, -0.15, 0.02)
    if headrest:
        put("leather", -0.15, 0.15, 0.86, 1.08, -0.13, -0.04, 0.03)
    for h in (0.2, 0.42, 0.64):
        put("dark", -0.18, 0.18, h, h + 0.1, -0.186, -0.178, 0.004)
    for s in (-1, 1):
        put("steel", s * 0.27 - 0.015, s * 0.27 + 0.015, 0.02, 0.82, -0.185, -0.155, 0.01)
        put("steel", s * 0.07 - 0.012, s * 0.07 + 0.012, 0.78, 0.95, -0.12, -0.096, 0.004)


def bridge():
    B = "bridge"
    for s in (-1, 1):
        tray(B, s * 1.75, 1.75, -14.9, -10.15)
        seat(B, s * 0.85, -12.15, 0.12, (0, -1))
        switches(B, s * 1.45 - 0.09, -13.2, 3, 13, 0.2)
        switches(B, s * 0.85 - 0.4, -14.85, 11, 6, 1.78, -1)
        switches(B, s * 0.85 - 0.4, -13.75, 11, 7, 1.78, -1)
        # window reveals, sill rail and padded lower wall
        for a, b in ((-14.6, -13.4), (-12.9, -11.1)):
            for y0, y1 in ((0.39, 0.45), (1.6, 1.66)):
                box(B, "frame", (s * 2.15, y0, a - 0.06), (s * 2.22, y1, b + 0.06), 0.012)
            for z in (a - 0.03, b + 0.03):
                box(B, "frame", (s * 2.15, 0.45, z - 0.03), (s * 2.22, 1.6, z + 0.03), 0.012)
        pad(B, (s * 2.13, -0.35, -11.9 if s < 0 else -11.95), (s * 2.21, 0.3, -11.25 if s < 0 else -10.8), n=1 if s < 0 else 2)
        handle(B, "warn", (s * 2.2, 1.0, -13.3), (s * 2.2, 1.45, -13.3), (-s * 0.07, 0, 0))
        pipe(B, "steel", [(s * 2.17, -0.42, -13.4), (s * 2.17, -0.42, -10.2)], 0.025, 0.5)
        # console bezels: raised frame, side cheeks and a hand rail in front of the screens
        x0, x1 = (-1.52, -0.18) if s < 0 else (0.18, 1.52)
        box(B, "frame", (x0, 0.24, -13.68), (x1, 0.275, -13.59), 0.012)
        for x in (x0, x1):
            box(B, "frame", (x - 0.02, 0.24, -14.6), (x + 0.02, 0.28, -13.6), 0.01)
        handle(B, "steel", (x0 + 0.15, 0.2, -13.6), (x1 - 0.15, 0.2, -13.6), (0, 0, 0.05), 0.014)
        if s < 0:
            switches(B, -1.45, -13.78, 17, 2, 0.25)
        else:
            switches(B, 0.28, -13.78, 16, 2, 0.25)
        for k in range(3):      # kick panels
            x = x0 + 0.05 + 0.42 * k
            box(B, "panel", (x, -0.4, -13.61), (x + 0.38, 0.12, -13.585), 0.01)
            for q in range(5):
                box(B, "dark", (x + 0.06, -0.32 + 0.045 * q, -13.587), (x + 0.32, -0.305 + 0.045 * q, -13.58))
        for x in (0.45, 1.25):      # instrument cowls behind the main screens
            loft(B, "dark", [(z, [(s * x - 0.25, 0.34), (s * x + 0.25, 0.34), (s * x + 0.25, y), (s * x - 0.25, y)]) for z, y in ((-15.02, 0.66), (-15.09, 0.77), (-15.34, 0.62))])
    switches(B, -0.09, -13.4, 3, 9, 0.1)
    for x in (-0.05, 0.05):     # drive levers
        rod(B, "steel", (x, 0.1, -12.72), (x, 0.24, -12.78), 0.01, 6)
        box(B, "red" if x > 0 else "dark", (x - 0.03, 0.22, -12.81), (x + 0.03, 0.27, -12.75), 0.01)
    door_frame(B, 0.45, 1.5, -9.905, -0.05 - 0.19)
    for y in (-0.3, 0.4, 1.05):     # aft locker doors
        box(B, "panel", (1.55, y, -10.72), (2.15, y + 0.58, -10.69), 0.01)
        box(B, "dark", (1.62, y + 0.26, -10.735), (1.66, y + 0.38, -10.715), 0.005)
    box(B, "frame", (-2.18, 0.45, -11.18), (-1.52, 0.465, -10.22), 0.005)   # chart table: glass, edge and lamp
    box(B, "dark", (-2.12, 0.46, -11.1), (-1.58, 0.47, -10.3))
    pipe(B, "steel", [(-2.1, 0.46, -10.3), (-2.1, 0.8, -10.3), (-1.9, 0.86, -10.45)], 0.01)
    fixture(B, 0, 1.9, -11.3)
    label(B, "BRIDGE", (0, 1.66, -10.13), FWD, 0.07, (0.7, 0.7, 0.68))
    label(B, "PETREL GS-1  HW-0417\nHALDEN ORBITAL WORKS", (-1.1, 1.2, -10.11), FWD, 0.035, (0.75, 0.6, 0.3))


def crew():
    C = "crew"
    tray(C, 1.2, 1.7, -9.8, -2.2)
    tray(C, -1.18, 1.7, -9.8, -2.2)
    for z in (-8.4, -6.2, -4.4):
        fixture(C, 0.0, 1.9, z)
    pipe(C, "steel", [(0.95, 1.8, -9.85), (0.95, 1.8, -2.15)], 0.03, 0.8)
    pipe(C, "copper", [(0.86, 1.8, -9.85), (0.86, 1.8, -2.15)], 0.02, 0.8)
    for z0, z1 in ((-9.85, -7.85), (-3.95, -2.15)):
        for y in (-0.15, 0.8):
            top = y + 0.14
            for a, b in segments(z0 + 0.08, z1 - 0.08, 3, 0.012):
                box(C, "cloth", (-2.14, top - 0.02, a), (-1.46, top + 0.035, b), 0.025)
            box(C, "panel", (-2.08, top + 0.02, z0 + 0.12), (-1.56, top + 0.12, z0 + 0.45), 0.045)       # pillow
            box(C, "accent", (-2.1, top + 0.02, z1 - 0.55), (-1.5, top + 0.075, z1 - 0.12), 0.02)       # folded blanket
            for z in (z0 + 0.7, z1 - 0.7):
                box(C, "strap", (-1.447, top - 0.13, z - 0.025), (-1.44, top + 0.04, z + 0.025))
            box(C, "strip", (-2.19, top + 0.52, z0 + 0.1), (-2.13, top + 0.55, z0 + 0.4))
            box(C, "frame", (-2.2, top + 0.55, z0 + 0.08), (-2.12, top + 0.57, z0 + 0.42))
            pad(C, (-2.21, top + 0.06, z0 + 0.5), (-2.17, top + 0.46, z1 - 0.1), "cloth", 3)
            box(C, "dark", (-1.4, y - 0.075, z0 + 0.5), (-1.385, y - 0.03, z1 - 0.5))                     # drawer pull
        box(C, "frame", (-1.44, 1.72, z0), (-1.38, 1.8, z1), 0.01)
        for k in range(3):       # ladder rungs on the bunk end
            z = z0 if z0 > -5 else z1
            d = -0.05 if z0 > -5 else 0.05
            handle(C, "warn", (-1.75, -0.05 + 0.4 * k, z), (-1.47, -0.05 + 0.4 * k, z), (0, 0, d))
    # Galley: doors, sink, tap, oven front
    for k, (a, b) in enumerate(segments(-9.82, -7.63, 4, 0.03)):
        box(C, "panel", (1.53, -0.42, a), (1.56, 0.4, b), 0.01)
        box(C, "steel", (1.51, 0.3, a + 0.12), (1.53, 0.32, b - 0.12))
        box(C, "panel", (1.73, 1.04, a), (1.76, 1.66, b), 0.01)
        box(C, "steel", (1.71, 1.09, a + 0.12), (1.73, 1.11, b - 0.12))
    box(C, "strip", (1.8, 0.985, -9.6), (1.86, 1.0, -7.9))
    box(C, "steel", (1.6, 0.5, -9.6), (2.08, 0.52, -9.0), 0.01)
    box(C, "dark", (1.66, 0.51, -9.54), (2.02, 0.524, -9.06))
    pipe(C, "steel", [(2.1, 0.5, -9.3), (2.1, 0.76, -9.3), (1.9, 0.76, -9.3), (1.9, 0.7, -9.3)], 0.014)
    box(C, "frame", (1.69, 0.52, -8.53), (1.705, 0.68, -8.18), 0.006)
    switches(C, 1.78, -8.0, 3, 3, 0.5, d=0.06)
    # Mess: table edge, seat cushions, padded wall
    box(C, "frame", (0.88, 0.19, -7.02), (0.92, 0.27, -5.58), 0.012)
    for z0, z1 in ((-7.5, -7.15), (-5.45, -5.1)):
        for a, b in segments(0.92, 2.18, 3, 0.02):
            box(C, "leather", (a, -0.07, z0 + 0.01), (b, -0.01, z1 - 0.01), 0.02)
    pad(C, (2.13, 0.38, -7.42), (2.21, 1.0, -5.15), "cloth", 5)
    box(C, "frame", (2.14, 1.03, -7.5), (2.2, 1.08, -5.05), 0.01)
    for z in (-7.54, -5.03):
        box(C, "frame", (2.12, -0.5, z - 0.04), (2.21, 1.7, z + 0.04), 0.015)
    # Lockers: vented doors, latches
    for k, (a, b) in enumerate(segments(-4.93, -3.62, 3, 0.02)):
        box(C, "panel", (1.625, -0.42, a), (1.655, 1.7, b), 0.012)
        for q in range(5):
            box(C, "dark", (1.618, 1.3 + 0.05 * q, a + 0.08), (1.628, 1.32 + 0.05 * q, b - 0.08))
        label(C, f"0{k + 1}", (1.612, 1.1, (a + b) / 2), PORT, 0.06, (0.2, 0.2, 0.2))
    for z in (-3.42, -2.2):     # shield bay rack
        box(C, "frame", (1.72, -0.45, z - 0.02), (1.76, 1.18, z + 0.02))
    for y in (-0.35, -0.1, 0.15):
        box(C, "frame", (1.725, y, -3.36), (1.755, y + 0.2, -2.26), 0.01)
        for z in (-3.3, -2.33):
            box(C, "steel", (1.715, y + 0.05, z - 0.01), (1.73, y + 0.15, z + 0.01))
    # Port wall: med cabinet edge, frames, handholds, airlock surround
    box(C, "frame", (-2.2, 0.36, -7.64), (-1.93, 0.4, -6.46), 0.01)
    box(C, "frame", (-2.2, 1.4, -7.64), (-1.93, 1.44, -6.46), 0.01)
    box(C, "steel", (-1.95, 0.85, -6.62), (-1.92, 1.05, -6.6))
    for z in (-7.75, -6.4, -4.1):
        box(C, "frame", (-2.21, -0.5, z - 0.04), (-2.12, 1.7, z + 0.04), 0.015)
    for z in (-5.72, -4.68):
        box(C, "frame", (-2.21, -0.5, z - 0.05), (-2.14, 1.58, z + 0.05), 0.012)
        for y in (-0.3, 0.3, 0.9):
            box(C, "warn", (-2.145, y, z - 0.035), (-2.132, y + 0.2, z + 0.035))
    box(C, "frame", (-2.21, 1.5, -5.77), (-2.14, 1.58, -4.63), 0.012)
    pad(C, (-2.21, -0.35, -7.6), (-2.14, 0.3, -6.5), "cloth", 3)
    handle(C, "warn", (-2.2, 0.5, -4.4), (-2.2, 1.1, -4.4), (0.07, 0, 0))
    door_frame(C, 0.45, 1.5, -9.905, 0.05)
    door_frame(C, 0.7, 1.6, -2.095, -0.05)
    for z in (-3.0, -3.45):
        for x in (-0.56, 0.56):
            box(C, "dark", (x - 0.045, 0.5, z), (x + 0.045, 0.52, z + 0.2))
    label(C, "AIRLOCK", (-2.13, 1.64, -5.2), STBD, 0.06, (0.8, 0.6, 0.15))
    label(C, "CARGO  >", (-1.45, 1.35, -2.105), FWD, 0.07, (0.3, 0.3, 0.3))
    label(C, "TURRET LIFT\nONE PERSON", (1.15, 1.2, -2.105), FWD, 0.045, (0.3, 0.3, 0.3))
    label(C, "BRIDGE", (0.9, 1.35, -9.895), AFT, 0.07, (0.3, 0.3, 0.3))
    label(C, "MED", (-1.94, 1.28, -7.05), STBD, 0.05, (0.5, 0.08, 0.06))


def airlock():
    A = "airlock"
    for k, (a, b) in enumerate(segments(-3.75, -2.45, 3, 0.02)):
        box(A, "panel", (a, -0.42, -4.575), (b, 1.55, -4.545), 0.012)
        for q in range(4):
            box(A, "dark", (a + 0.08, 1.2 + 0.05 * q, -4.582), (b - 0.08, 1.22 + 0.05 * q, -4.572))
        box(A, "steel", (b - 0.09, 0.5, -4.59), (b - 0.06, 0.7, -4.57), 0.004)
        label(A, f"SUIT {k + 1}", ((a + b) / 2, 1.05, -4.58), FWD, 0.035, (0.25, 0.25, 0.25))
    box(A, "leather", (-3.78, -0.11, -6.14), (-2.92, -0.05, -5.86), 0.02)
    for x in (-3.6, -2.55):
        handle(A, "warn", (x, 0.3, -6.2), (x, 1.1, -6.2), (0, 0, 0.07))
    pipe(A, "steel", [(-2.65, 1.4, -6.16), (-3.55, 1.4, -6.16)], 0.02, 0.3)
    pipe(A, "copper", [(-2.65, 1.5, -6.16), (-3.55, 1.5, -6.16), (-3.55, 1.85, -6.16)], 0.025, 0.3)
    for x in (-3.25, -2.95):
        turned(A, "steel", (x, 1.4, -6.16), (x, 1.4, -5), [(0.05, 0), (0.05, 0.06), (0.045, 0.07), (0, 0.07)], 16)
    for z in (-5.8, -4.62):
        box(A, "frame", (-3.8, -0.5, z - 0.03), (-3.74, 1.72, z + 0.03), 0.01)
    box(A, "frame", (-3.8, 1.65, -5.83), (-3.74, 1.73, -4.59), 0.01)
    box(A, "red", (-3.79, 1.75, -5.35), (-3.74, 1.85, -5.05), 0.01)
    label(A, "DANGER  VACUUM", (-3.735, 1.69, -5.2), STBD, 0.04, (0.8, 0.6, 0.15))


def turret():
    T = "turret"
    seat(T, 0, -4.1, 2.6, (0, -1), headrest=True)
    for s in (-1, 1):
        pipe(T, "dark", [(s * 0.96, 2.1, -5.1), (s * 0.96, 2.1, -2.9)], 0.025, 0.4)
        pipe(T, "steel", [(s * 0.96, 2.2, -5.1), (s * 0.96, 2.2, -2.9)], 0.018, 0.4)
        box(T, "frame", (s * 0.94, 2.9, -5.18), (s * 1.0, 2.96, -2.82), 0.01)
        pad(T, (s * 0.96, 2.35, -4.95), (s * 1.01, 2.85, -3.75), "cloth", 2)
        handle(T, "warn", (s * 0.99, 2.4, -3.3), (s * 0.99, 2.8, -3.3), (-s * 0.06, 0, 0))
        rod(T, "frame", (s * 0.28, 2.0, -4.9), (s * 0.28, 2.76, -4.9), 0.02, 8)
        box(T, "frame", (s * 0.28 - 0.05, 2.0, -4.95), (s * 0.28 + 0.05, 2.03, -4.85), 0.008)
    rod(T, "frame", (0, 2.0, -5.12), (0, 3.06, -5.12), 0.03, 10)
    box(T, "dark", (-0.17, 3.24, -5.17), (0.17, 3.27, -5.0), 0.005)
    switches(T, -0.07, -4.95, 3, 1, 2.0)
    label(T, "KEEP HANDS CLEAR OF RING", (0, 2.72, -2.81), FWD, 0.035, (0.7, 0.5, 0.12))


def cargo():
    G = "cargo"
    for s in (-1, 1):
        tray(G, s * 1.25, 2.2, -1.85, 6.85, 0.3)
        pipe(G, "steel", [(s * 1.6, 2.3, -1.85), (s * 1.6, 2.3, 6.85)], 0.045, 0.9, 10)
        pipe(G, "red", [(s * 0.9, 2.32, -1.85), (s * 0.9, 2.32, 6.85)], 0.028, 0.9)
        rng = random.Random(5 + s)
        f = s * 1.95                      # the crates' face to the aisle
        out = lambda d: f - s * d
        for r, z in enumerate((-1.4, 1.2, 3.8)):
            for k, y in enumerate((-0.5, 0.65)):
                for j, z0 in enumerate((z + 0.1, z + 1.15)):
                    z1, mid = z0 + 0.95, z0 + 0.475
                    # moulded ribs, corner castings, latches and a label
                    for q in (0.0, 0.42, 0.79):
                        box(G, "frame", (f, y + q, z0), (out(0.02), y + q + 0.055, z1), 0.006)
                    for q in range(6):
                        zr = z0 + 0.09 + q * 0.154
                        if q in (0, 1, 4, 5):
                            box(G, "crate" if (k + j) % 2 else "crate2", (f, y + 0.06, zr - 0.025), (out(0.018), y + 0.42, zr + 0.025), 0.006)
                        box(G, "crate" if (k + j) % 2 else "crate2", (f, y + 0.48, zr - 0.025), (out(0.018), y + 0.79, zr + 0.025), 0.006)
                    for zc in (z0, z1 - 0.07):
                        for q in (0.0, 0.775):
                            box(G, "steel", (f, y + q, zc), (out(0.03), y + q + 0.075, zc + 0.07), 0.01)
                    for zc in (z0 + 0.22, z1 - 0.22):
                        box(G, "steel", (f, y + 0.4, zc - 0.03), (out(0.032), y + 0.52, zc + 0.03), 0.008)
                    box(G, "panel", (f, y + 0.12, mid - 0.15), (out(0.012), y + 0.36, mid + 0.15))
                    if rng.random() < 0.6:
                        label(G, rng.choice(("MEDICAL\nKEEP DRY", "REACTOR SPARES\n240 KG", "RATIONS\nLOT 88", "FILTERS\nCLASS B", "TOOLING\nTHIS SIDE UP")),
                              (out(0.014), y + 0.24, mid), PORT if s > 0 else STBD, 0.028, (0.12, 0.12, 0.12))
                    if (r + j + k) % 2:
                        for zc in (z0 + 0.36, z1 - 0.36):
                            box(G, "strap", (f, y, zc - 0.022), (out(0.028), y + 0.85, zc + 0.022))
            # lashed cases on the open top shelf
            for z0, w, h in ((z + 0.12, 0.8, 0.42), (z + 1.0, 0.55, 0.55), (z + 1.62, 0.45, 0.35)):
                m = rng.choice(("dark", "panel", "crate"))
                box(G, m, (s * 2.02, 1.6, z0), (s * 2.9, 1.6 + h, z0 + w), 0.03)
                for zc in (z0 + w * 0.25, z0 + w * 0.75):
                    box(G, "strap", (s * 2.012, 1.6, zc - 0.02), (s * 2.91, 1.606 + h, zc + 0.02))
                box(G, "steel", (s * 2.005, 1.62 + h * 0.6, z0 + w / 2 - 0.05), (s * 2.02, 1.66 + h * 0.6, z0 + w / 2 + 0.05), 0.005)
            for y in (0.6, 1.55):         # load bars across the shelf fronts
                box(G, "warn", (s * 1.895, y + 0.01, z + 0.03), (s * 1.905, y + 0.04, z + 2.17))
            label(G, f"{'P' if s < 0 else 'S'}{r + 1}", (s * 1.893, 1.9, z + 2.2), PORT if s > 0 else STBD, 0.05, (0.8, 0.6, 0.15))
        for z in (-1.7, 6.35, 6.75):      # wall frames beside the racks
            box(G, "frame", (s * 2.9, -0.5, z - 0.05), (s * 3.01, 2.35, z + 0.05), 0.02)
        for k in range(9):                # deck lashing rings on the rail
            z = -1.6 + k
            box(G, "steel", (s * 1.5 - 0.07, -0.5, z - 0.05), (s * 1.5 + 0.07, -0.455, z + 0.05), 0.012)
        for z0, z1 in ((-1.95, 6.85),):
            box(G, "frame", (s * 1.93, 2.33, z0), (s * 2.03, 2.4, z1), 0.012)
    for k in range(6):
        z = -1.2 + 1.45 * k
        box(G, "frame", (-1.93, 2.34, z - 0.04), (1.93, 2.4, z + 0.04), 0.012)
    # Crane: hoist drum, cable, hook block
    rod(G, "steel", (-0.22, 2.0, 2.25), (0.22, 2.0, 2.25), 0.07, 14)
    for x in (-0.24, 0.24):
        box(G, "frame", (x - 0.02, 1.92, 2.12), (x + 0.02, 2.06, 2.38), 0.01)
    rod(G, "dark", (0, 2.0, 2.31), (0, 1.72, 2.31), 0.008, 6)
    box(G, "warn", (-0.05, 1.6, 2.27), (0.05, 1.73, 2.35), 0.015)
    pipe(G, "steel", [(0, 1.62, 2.31), (0, 1.54, 2.31), (0, 1.5, 2.28), (0, 1.5, 2.23), (0, 1.54, 2.21)], 0.012)
    door_frame(G, 0.7, 1.6, -1.905, 0.05)
    door_frame(G, 0.45, 1.5, 6.905, -0.05)
    # Bulkheads: conduits, junction boxes, gauges
    for z, d in ((-1.9, 1), (6.9, -1)):
        for s in (-1, 1):
            pipe(G, "steel", [(s * 1.15, 2.3, z + d * 0.04), (s * 1.15, 0.9, z + d * 0.04)], 0.022, 0.4)
            box(G, "panel", (s * 1.0, 0.45, z), (s * 1.3, 0.9, z + d * 0.09), 0.015)
            box(G, "lamp", (s * 1.05, 0.8, z + d * 0.09), (s * 1.09, 0.83, z + d * 0.097))
            box(G, "frame", (s * 1.42, -0.5, z), (s * 1.5, 2.35, z + d * 0.07), 0.015)
    label(G, "ENGINEERING\nAUTHORISED CREW", (0, 1.92, 6.89), FWD, 0.07, (0.3, 0.3, 0.3))
    label(G, "CREW DECK", (0, 1.95, -1.89), AFT, 0.08, (0.3, 0.3, 0.3))
    label(G, "MAX 48 T", (1.75, 1.7, -1.89), AFT, 0.08, (0.75, 0.55, 0.12))
    label(G, "RAMP  KEEP CLEAR", (0, -0.494, 0.75), (-math.pi / 2, 0, 0), 0.12, (0.75, 0.55, 0.12))


def engineering():
    N = "eng"
    seat(N, -1.0, 9.2, 0.12, (-1, 0), headrest=True)
    tray(N, 0.9, 1.7, 7.2, 11.1)
    tray(N, -1.0, 1.7, 7.2, 11.1)
    fixture(N, 0, 1.9, 8.2)
    fixture(N, 0, 1.9, 10.2)
    # Coolant main overhead with valves, drops to the reactor bulkhead
    turned(N, "foil", (0.45, 1.68, 7.2), (0.45, 1.68, 11.2), [(0, 0), (0.12, 0), (0.12, 4.0), (0, 4.0)], 18)
    for z in (7.6, 8.6, 9.6, 10.6):
        turned(N, "steel", (0.45, 1.68, z), (0.45, 1.68, z + 1), [(0.11, 0), (0.15, 0), (0.15, 0.05), (0.11, 0.05)], 18)
    pipe(N, "copper", [(-0.35, 1.76, 7.2), (-0.35, 1.76, 10.9), (-0.95, 1.76, 10.9), (-0.95, 1.76, 11.34)], 0.04, 0.6, 10)
    pipe(N, "steel", [(-0.5, 1.78, 7.2), (-0.5, 1.78, 11.34)], 0.03, 0.6)
    # Aft bulkhead: pipe runs with hand wheels and gauges, reactor door dogs
    for k, (x, m, y) in enumerate(((-2.25, "steel", 0.7), (-2.05, "copper", 0.3), (-1.85, "steel", 0.95), (-1.4, "copper", 0.5), (1.0, "steel", 0.8), (0.85, "copper", 0.35), (1.35, "steel", 0.55))):
        pipe(N, m, [(x, -0.5, 11.33), (x, 1.85, 11.33)], 0.045 if m == "steel" else 0.03, 0.55, 10)
        turned(N, "steel", (x, y, 11.36), (x, y, 10), [(0.07, 0), (0.07, 0.06), (0.05, 0.1), (0.018, 0.1), (0.018, 0.17)], 12)
        turned(N, "red" if k % 2 else "warn", (x, y, 11.2), (x, y, 10), [(0.06, 0), (0.085, 0), (0.085, 0.022), (0.06, 0.022), (0.06, 0)], 16)
        for q in (0, 1):
            d = (0.07 * (1 - q), 0.07 * q)
            rod(N, "steel", (x - d[0], y - d[1], 11.19), (x + d[0], y + d[1], 11.19), 0.008, 5)
        turned(N, "panel", (x, y + 0.28, 11.3), (x, y + 0.28, 10), [(0.055, 0), (0.055, 0.03), (0.047, 0.03), (0.047, 0.022), (0, 0.022)], 16)
    for s in (-1, 1):
        box(N, "frame", (s * 0.7, -0.5, 11.27), (s * 0.78, 1.66, 11.4), 0.015)
        for y in (-0.2, 0.25, 1.3):
            box(N, "steel", (s * 0.56, y, 11.28), (s * 0.74, y + 0.07, 11.31), 0.01)
    box(N, "frame", (-0.78, 1.58, 11.27), (0.78, 1.66, 11.4), 0.015)
    label(N, "REACTOR  FR-5\nRADIATION AREA", (0, 0.36, 11.312), FWD, 0.055, (0.75, 0.55, 0.12))
    # Port: console bezel, switch rows, frames, padding
    box(N, "frame", (-1.99, 0.39, 8.38), (-1.93, 0.43, 10.02), 0.012)
    for z in (8.4, 10.0):
        box(N, "frame", (-2.27, 0.4, z - 0.03), (-2.18, 1.5, z + 0.03), 0.012)
    box(N, "frame", (-2.27, 1.47, 8.37), (-2.15, 1.53, 10.03), 0.012)
    switches(N, -2.06, 8.5, 2, 6, 0.4)
    switches(N, -2.06, 9.5, 2, 6, 0.4)
    for z0, z1 in segments(8.42, 9.98, 3, 0.03):
        box(N, "panel", (-1.965, -0.4, z0), (-1.935, 0.3, z1), 0.012)
        for q in range(6):
            box(N, "dark", (-1.937, -0.3 + 0.05 * q, z0 + 0.08), (-1.93, -0.28 + 0.05 * q, z1 - 0.08))
    for z in (7.25, 8.25, 10.15):
        box(N, "frame", (-2.41, -0.5, z - 0.05), (-2.31, 1.7, z + 0.05), 0.02)
    box(N, "panel", (-2.41, 0.0, 7.4), (-2.29, 1.4, 8.1), 0.02)      # distribution board
    for y in (0.95, 0.6, 0.25):
        box(N, "dark", (-2.295, y, 7.48), (-2.28, y + 0.24, 8.02), 0.004)
        for k in range(6):
            box(N, "steel" if (k + int(y * 10)) % 4 else "red", (-2.285, y + 0.08, 7.53 + 0.08 * k), (-2.255, y + 0.16, 7.56 + 0.08 * k), 0.004)
    label(N, "MAIN BUS  600 V", (-2.284, 1.28, 7.75), STBD, 0.045, (0.5, 0.08, 0.06))
    for y, m, r in ((1.2, "steel", 0.035), (1.05, "copper", 0.03), (0.0, "steel", 0.045), (-0.2, "dark", 0.03)):
        pipe(N, m, [(-2.35, y, 10.25), (-2.35, y, 11.33)], r, 0.35, 10)
    # Starboard: power cabinet doors, life support panelling, hoses to the tank
    for a, b in segments(7.24, 8.38, 2, 0.02):
        box(N, "panel", (1.725, -0.4, a), (1.755, -0.12, b), 0.01)
        box(N, "panel", (1.725, 1.15, a), (1.755, 1.62, b), 0.01)
        box(N, "steel", (1.71, 1.3, b - 0.1), (1.73, 1.45, b - 0.07), 0.004)
        for y in (0.0, 0.5, 1.0):
            for k in range(5):
                box(N, "steel" if k % 3 else "lamp", (1.705, y - 0.025, a + 0.07 + 0.09 * k), (1.72, y + 0.025, a + 0.1 + 0.09 * k))
    label(N, "HIGH VOLTAGE", (1.722, 1.52, 7.8), PORT, 0.05, (0.75, 0.55, 0.12))
    box(N, "dark", (1.535, 0.7, 9.95), (1.56, 1.15, 11.15), 0.008)
    for k in range(9):
        box(N, "frame", (1.52, 0.73 + 0.045 * k, 9.99), (1.54, 0.75 + 0.045 * k, 11.11))
    for a, b in segments(9.83, 11.27, 2, 0.03):
        box(N, "panel", (1.525, -0.42, a), (1.555, 0.62, b), 0.012)
        box(N, "steel", (1.51, 0.2, b - 0.1), (1.53, 0.4, b - 0.07), 0.004)
    label(N, "LIFE SUPPORT  LS-6", (1.52, 0.52, 10.18), PORT, 0.04, (0.2, 0.2, 0.2))
    for z in (10.32, 10.55, 10.78):
        turned(N, "frame", (2.05, 1.6, z), (2.05, 1.6, z + 1), [(0.24, 0), (0.265, 0), (0.265, 0.035), (0.24, 0.035)], 16)
    pipe(N, "steel", [(2.05, 1.6, 10.2), (2.05, 1.6, 10.02), (1.75, 1.6, 10.02), (1.75, 1.3, 10.02)], 0.03, n=10)
    pipe(N, "copper", [(1.75, 1.3, 10.95), (1.75, 1.62, 10.95), (1.75, 1.62, 11.33)], 0.03, n=10)
    for z in (8.55, 9.6):
        box(N, "frame", (2.31, -0.5, z - 0.05), (2.41, 1.7, z + 0.05), 0.02)
    door_frame(N, 0.45, 1.5, 7.095, 0.05)


# ------------------------------------------------------------------------------------------------ checks and output
ROOMS = ("bridge", "crew", "airlock", "turret", "cargo", "eng")
PROBES = {   # zone: lo, hi
    "bridge": ((-2.3, -0.55, -15.5), (2.3, 1.95, -10.0)), "crew": ((-2.3, -0.55, -10.0), (2.3, 1.95, -2.0)), "airlock": ((-3.9, -0.55, -6.3), (-2.3, 1.95, -4.1)),
    "turret": ((-1.1, 1.95, -5.3), (1.1, 4.05, -2.7)), "cargo": ((-3.1, -0.55, -2.0), (3.1, 2.45, 7.0)), "eng": ((-2.5, -0.55, 7.0), (2.5, 1.95, 11.45)),
}


def keep_clear(zones):
    E, I = ("ext",), ROOMS
    clear.extend((E, f"zone {z['id']}", [v + 0.05 for v in z["min"]], [v - 0.05 for v in z["max"]]) for z in zones)
    clear.extend([
        (E, "windscreen", (-2.05, 0.46, -18.5), (2.05, 1.9, -15.6)), (E, "turret swing", (-3.5, 4.23, -7.5), (3.5, 6, -0.5)),
        (E, "dome glazing", (-3, 3.0, -7.5), (3, 3.7, -2.05)), (E, "airlock hatch", (-5.5, -0.4, -5.8), (-4.07, 1.7, -3.44)),
        (E, "cargo ramp", (-1.7, -4, 0.95), (1.7, -1.75, 6.15)), (E, "drive", (-0.55, -0.15, 17.6), (0.55, 0.95, 22)),
        (I, "bridge aisle", (-0.4, -0.47, -11.85), (0.4, 1.4, -9.95)), (I, "crew aisle", (-1.35, -0.47, -9.8), (0.85, 1.4, -3.8)),
        (I, "airlock door", (-2.45, -0.47, -5.62), (-1.4, 1.45, -4.78)), (I, "airlock chamber", (-3.7, -0.47, -5.75), (-2.45, 1.4, -4.65)),
        (I, "turret lift", (-0.5, -0.47, -3.7), (0.5, 3.95, -2.76)), (I, "cargo aisle", (-1.4, -0.44, -1.8), (1.4, 1.4, 6.8)), (I, "cargo sides", (-1.85, -0.44, -1.3), (1.85, 1.4, 6.2)),
        (I, "cargo door", (-0.7, -0.47, -2.4), (0.7, 1.6, -1.6)), (I, "engineering door", (-0.45, -0.47, 6.6), (0.45, 1.5, 7.4)), (I, "engineering aisle", (-0.45, -0.47, 7.2), (1.45, 1.4, 11.15)),
        (I, "gunner's view", (-0.9, 3.28, -5.2), (0.9, 3.9, -4.4)),
        (I, "airlock panel", (-3.26, 0.59, -6.13), (-2.94, 1.01, -5.8)), (I, "engineering panel", (-0.26, 0.59, 10.8), (0.26, 1.21, 11.27)),
        (I, "thermal panel", (2.0, 0.59, 8.64), (2.37, 1.21, 9.16)), (I, "avionics panel", (-2.17, 0.59, -11.86), (-1.8, 1.21, -11.34)),
        (I, "equipment panel", (1.3, 0.39, -3.06), (1.74, 1.01, -2.54)),
    ])
    for s in (-1, 1):
        span = lambda what, x0, x1, y0, y1, z0, z1: clear.append((E, what, (min(s * x0, s * x1), y0, z0), (max(s * x0, s * x1), y1, z1)))
        span("side window", 2.69, 4, 0.45, 1.6, -14.6, -13.4)
        span("side window", 2.33, 4, 0.45, 1.6, -14.58, -13.42)
        span("side window", 2.33, 4, 0.45, 1.6, -12.88, -11.12)
        span("chin gun", 1.42, 1.58, -1.33, -1.17, -22, -16.37)
        span("missile bay", 1.9, 2.92, -4, -1.75, -2.2, 0.2)
        span("main engine", 3.82, 4.58, -0.28, 0.48, 17.15, 22)
        span("decoy tubes", 1.48, 2.36, -1.08, -0.95, 17.31, 22)


def check():
    """No face of a fitting may enter a space that must stay clear (bounding boxes, so sloped faces are judged on the safe side)."""
    bad = {}
    for (zone, m), faces in parts.items():
        for f in faces:
            pts = f[0] if isinstance(f, tuple) else f
            lo, hi = ([fn(p[i] for p in pts) for i in range(3)] for fn in (min, max))
            for zones, what, a, b in clear:
                if zone in zones and all(lo[i] < b[i] and hi[i] > a[i] for i in range(3)):
                    bad.setdefault((zone, m, what), []).append([round(v, 2) for v in lo])
    return [f"{zone}/{m} enters {what}: {len(at)} faces, near {at[0]}" for (zone, m, what), at in bad.items()]


def write_obj(path, faces):
    """meshes.write_obj plus per-corner normals, for the round parts."""
    verts, norms, lines = {}, {}, []
    for f in faces:
        pts, normals = f if isinstance(f, tuple) else (f, [meshes.normal(tuple(f))] * len(f))
        lines.append("f " + " ".join("{}//{}".format(verts.setdefault("{:.4g} {:.4g} {:.5g}".format(*p), len(verts) + 1), norms.setdefault("{:.2f} {:.2f} {:.2f}".format(*n), len(norms) + 1))
                                     for p, n in zip(pts, normals)))
    out = [f"v {v}" for v in verts] + [f"vn {n}" for n in norms] + lines
    text = "\n".join(out) + "\n"
    if not os.path.exists(path) or open(path).read() != text:     # untouched files need no reimport
        with open(path, "w") as file:
            file.write(text)


def build(zones, sub):
    """Makes all fittings; returns ([ext_resource] lines, node text). sub() is the generator's sub-resource helper."""
    exterior(), bridge(), crew(), airlock(), turret(), cargo(), engineering()
    keep_clear(zones)
    bad = check()
    if bad:
        raise SystemExit("fittings where nothing may be:\n  " + "\n  ".join(bad))
    MATS["crate"] = dict(rgb=(0.36, 0.40, 0.30), metallic=0.1, rough=0.8)
    MATS["crate2"] = dict(rgb=(0.50, 0.33, 0.18), metallic=0.1, rough=0.8)
    lamp = sub("StandardMaterial3D", {"albedo_color": "Color(0.8, 0.75, 0.6, 1)", "emission_enabled": "true", "emission": "Color(1, 0.8, 0.5, 1)", "emission_energy_multiplier": 1.5})
    os.makedirs(MODELS, exist_ok=True)
    ext, out = [], ['[node name="Fittings" type="Node3D" parent="."]\n']
    for (zone, m), faces in parts.items():
        name = f"{zone}_{m}"
        write_obj(f"{MODELS}/{name}.obj", faces)
        ext.append(f'[ext_resource type="ArrayMesh" path="res://{MODELS}/{name}.obj" id="fit_{name}"]\n')
        if m in ("lamp", "strip"):
            mid = lamp if m == "lamp" else "strip_mat"
        else:
            mid = sub("ShaderMaterial", surfaces.params(**MATS[m], free_form=True))
        inside = "" if zone == "ext" else "cast_shadow = 0\nvisibility_range_end = 60.0\n"   # sealed in the hull: no sun, unseen from afar
        if zone == "ext" and m not in ("hull", "armor", "accent", "bell"):     # small parts: their shadows cost more than they show
            inside = "cast_shadow = 0\n"
        out.append(f'[node name="{name.title().replace("_", "")}" type="MeshInstance3D" parent="Fittings"]\nmaterial_override = SubResource("{mid}")\n{inside}mesh = ExtResource("fit_{name}")\n')
    for i, (zone, text, reach) in enumerate(labels):
        out.append(f'[node name="Label{i + 1}" {text}' + (f"visibility_range_end = {reach}.0\n" if reach else ""))
    for zone, (lo, hi) in PROBES.items():
        c, d = [(a + b) / 2 for a, b in zip(lo, hi)], [b - a for a, b in zip(lo, hi)]
        out.append(f'[node name="Probe{zone.title()}" type="ReflectionProbe" parent="Fittings"]\nposition = Vector3({c[0]:.4g}, {c[1]:.4g}, {c[2]:.4g})\n'
                   f'max_distance = 12.0\nsize = Vector3({d[0]:.4g}, {d[1]:.4g}, {d[2]:.4g})\nbox_projection = true\ninterior = true\n'
                   'ambient_mode = 2\nambient_color = Color(1, 0.93, 0.85, 1)\nambient_color_energy = 0.7\n')
    tris = sum(len(f[0] if isinstance(f, tuple) else f) - 2 for faces in parts.values() for f in faces)
    print(f"fittings: {len(parts)} meshes, {len(labels)} labels, {tris} triangles")
    return "".join(ext), "\n".join(out)
