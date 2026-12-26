#!/usr/bin/env python3
"""Tarnholt Heavy Works' parts bin, shared by its ship generators: merged detail meshes, materials and the scene writer.

Ship frame: +X starboard, +Y up, -Z forward, metres. Detail is gathered per material and written as one .obj each, so a
whole hull is a few draw calls. It goes under Fittings (no colliders); Hull holds the walkable boxes.
"""
import contextlib
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import surfaces
from meshes import normal

BRAND = "Tarnholt Heavy Works"
ALONG_X, ALONG_Y, ALONG_Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)

# Palette: foundry ochre hull, graphite load frame, bone bins and lettering, warm grey-green interior
SURFACES = {
    "ochre": dict(rgb=(0.60, 0.33, 0.055), metallic=0.1, rough=0.5, plate=(1.5, 0.95), fasteners=True, wear=0.5, grime=0.6),
    "ochre2": dict(rgb=(0.66, 0.37, 0.06), metallic=0.1, rough=0.45, wear=0.55, grime=0.5),
    "frame": dict(rgb=(0.105, 0.11, 0.118), metallic=0.25, rough=0.5, wear=0.5, grime=0.45),
    "frame2": dict(rgb=(0.19, 0.195, 0.2), metallic=0.4, rough=0.45, wear=0.5, grime=0.5),
    "bone": dict(rgb=(0.58, 0.56, 0.50), metallic=0.1, rough=0.52, plate=(1.35, 1.1), fasteners=True, wear=0.55, grime=0.8),
    "bone2": dict(rgb=(0.66, 0.64, 0.58), metallic=0.1, rough=0.5, wear=0.45, grime=0.6),
    "steel": dict(rgb=(0.46, 0.47, 0.48), metallic=0.85, rough=0.36, wear=0.3, grime=0.5),
    "dark": dict(rgb=(0.035, 0.037, 0.04), metallic=0.2, rough=0.6, wear=0.25, grime=0.3),
    "copper": dict(rgb=(0.50, 0.25, 0.13), metallic=0.9, rough=0.38, wear=0.2, grime=0.5),
    "bell": dict(rgb=(0.17, 0.145, 0.13), metallic=0.85, rough=0.4, wear=0.3, grime=0.4),
    "radiator": dict(rgb=(0.10, 0.088, 0.082), metallic=0.35, rough=0.55, plate=(0.55, 0.55), wear=0.2, grime=0.3),
    "foil": dict(rgb=(0.72, 0.52, 0.22), metallic=0.85, rough=0.5, wear=0.0, grime=0.25, tile="foil"),
    "liner": dict(rgb=(0.50, 0.515, 0.475), metallic=0.0, rough=0.6, plate=(1.0, 0.7), fasteners=True, wear=0.25, grime=0.35, seam=0.004),
    "liner2": dict(rgb=(0.33, 0.35, 0.33), metallic=0.0, rough=0.62, wear=0.3, grime=0.35),
    "fabric": dict(rgb=(0.95, 1.0, 0.92), rough=0.95, wear=0.0, grime=0.3, tile="fabric"),
    "leather": dict(rgb=(1.0, 0.72, 0.45), rough=0.75, wear=0.0, grime=0.3, tile="leather"),
    "rubber": dict(rgb=(0.4, 0.4, 0.4), rough=0.95, wear=0.0, grime=0.2, tile="rubber"),
    "grating": dict(rgb=(0.9, 0.9, 0.92), metallic=0.7, rough=0.7, wear=0.2, grime=0.4, tile="grating"),
    "ore": dict(rgb=(0.20, 0.125, 0.085), metallic=0.1, rough=0.95, wear=0.0, grime=0.8),
}
PLAIN = {   # StandardMaterial3D: lamps, glass, flat paint
    "white": dict(rgb=(0.80, 0.79, 0.75), rough=0.55),
    "black": dict(rgb=(0.02, 0.02, 0.02), rough=0.6),
    "hazard": dict(rgb=(0.80, 0.50, 0.03), rough=0.5),
    "red": dict(rgb=(0.55, 0.04, 0.03), rough=0.45),
    "glass": dict(rgb=(0.40, 0.50, 0.50), metallic=0.9, rough=0.04, alpha=0.10),
    "lamp": dict(rgb=(0.9, 0.9, 0.85), rough=0.4, emit=(1, 0.93, 0.8), energy=4.0),
    "amber": dict(rgb=(0.9, 0.5, 0.1), rough=0.4, emit=(1, 0.55, 0.12), energy=2.5),
    "green": dict(rgb=(0.1, 0.7, 0.3), rough=0.4, emit=(0.2, 1, 0.4), energy=2.5),
    "redlamp": dict(rgb=(0.8, 0.1, 0.1), rough=0.4, emit=(1, 0.12, 0.08), energy=2.5),
    "screen": dict(rgb=(0.01, 0.02, 0.02), rough=0.25, emit=(0.95, 0.55, 0.18), energy=0.02),
    "plasma": dict(rgb=(0.1, 0.1, 0.1), rough=0.4, emit=(0.45, 0.72, 1), energy=5.0),
}


# ------------------------------------------------------------------------------------------------ small vector help
def add(a, b): return tuple(x + y for x, y in zip(a, b))
def sub(a, b): return tuple(x - y for x, y in zip(a, b))
def mul(a, s): return tuple(x * s for x in a)
def dot(a, b): return sum(x * y for x, y in zip(a, b))
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def size(a): return math.sqrt(dot(a, a))
def unit(a): return mul(a, 1 / max(size(a), 1e-9))
def lerp(a, b, t): return tuple(x + (y - x) * t for x, y in zip(a, b))
def centroid(pts): return mul(tuple(map(sum, zip(*pts))), 1 / len(pts))


def basis(z, up=(0, 1, 0)):
    """Right-handed axes with Z along z."""
    z = unit(z)
    if abs(dot(z, unit(up))) > 0.99:
        up = (1, 0, 0)
    x = unit(cross(up, z))
    return x, cross(z, x), z


class Model:
    """Faces per material. Primitives take ship coordinates, or local ones inside `with m.at(...)` / `m.mirrored()`."""

    def __init__(self):
        self.faces = {}
        self.stack = []

    # ---- placing
    def at(self, origin, x=(1, 0, 0), y=(0, 1, 0), z=(0, 0, 1)):
        return _Place(self, origin, x, y, z)

    def mirrored(self):
        """Port side: everything inside is mirrored in X."""
        return _Place(self, (0, 0, 0), (-1, 0, 0), (0, 1, 0), (0, 0, 1))

    def face(self, m, pts, nrm=None):
        for o, x, y, z in reversed(self.stack):
            def turn(p, x=x, y=y, z=z): return tuple(x[i] * p[0] + y[i] * p[1] + z[i] * p[2] for i in range(3))
            pts = [add(o, turn(p)) for p in pts]
            nrm = [turn(n) for n in nrm] if nrm else None
            if dot(cross(x, y), z) < 0:
                pts, nrm = pts[::-1], nrm[::-1] if nrm else None
        self.faces.setdefault(m, []).append((list(pts), nrm))

    def convex(self, m, faces):
        """A closed convex solid: every face is turned outward."""
        c = centroid([p for f in faces for p in f])
        for f in faces:
            n = normal(tuple(f))
            if n is not None:
                self.face(m, f if dot(n, sub(centroid(f), c)) > 0 else f[::-1])

    # ---- solids
    def box(self, m, lo, hi, c=0.012):
        """A box between two corners with chamfered edges (c = 0: sharp)."""
        lo, hi = tuple(map(min, lo, hi)), tuple(map(max, lo, hi))
        c = min(c, *(0.4 * (h - l) for l, h in zip(lo, hi)))
        def v(s, axis): return tuple((hi[i] if s[i] else lo[i]) + (0 if i == axis else (-c if s[i] else c)) for i in range(3))
        out = []
        for a in range(3):
            b, d = (a + 1) % 3, (a + 2) % 3
            for sa in (0, 1):
                def corner(sb, sd): s = [0, 0, 0]; s[a], s[b], s[d] = sa, sb, sd; return s
                out.append([v(corner(*k), a) for k in ((0, 0), (1, 0), (1, 1), (0, 1))])
                if c > 0:
                    for sb in (0, 1):   # edges between the a and b faces
                        out.append([v(corner(sb, 0), a), v(corner(sb, 0), b), v(corner(sb, 1), b), v(corner(sb, 1), a)])
        if c > 0:
            out += [[v((i, j, k), a) for a in range(3)] for i in (0, 1) for j in (0, 1) for k in (0, 1)]
        self.convex(m, out)

    def beam(self, m, p, q, w, h=None, up=(0, 1, 0), c=0.02):
        """A box beam from p to q, w wide and h high."""
        h = h or w
        x, y, z = basis(sub(q, p), up)
        with self.at(p, x, y, z):
            self.box(m, (-w / 2, -h / 2, 0), (w / 2, h / 2, size(sub(q, p))), c)

    def girder(self, p, q, w, h=None, up=(0, 1, 0), m="frame", holes=True, pitch=0.62):
        """Tarnholt's built-up load beam: two flanges on a deep web, lightening holes with pressed rims, stiffeners."""
        h = h or w
        x, y, z = basis(sub(q, p), up)
        length, f = size(sub(q, p)), 0.16 * h
        with self.at(p, x, y, z):
            self.box(m, (-w / 2, h / 2 - f, 0), (w / 2, h / 2, length), 0.014)
            self.box(m, (-w / 2, -h / 2, 0), (w / 2, -h / 2 + f, length), 0.014)
            self.box(m, (-0.3 * w, -h / 2 + f, 0.01), (0.3 * w, h / 2 - f, length - 0.01), 0)
            n = max(1, round(length / pitch))
            for k in range(n + 1):
                t = min(max(length * k / n, 0.03), length - 0.03)
                for s in (-1, 1):
                    self.box(m, (s * 0.29 * w, -h / 2 + f, t - 0.014), (s * 0.47 * w, h / 2 - f, t + 0.014), 0)
            if holes:
                for k in range(n):
                    t, r = length * (k + 0.5) / n, 0.24 * h
                    for s in (-1, 1):
                        self.lathe("frame2", (s * 0.3 * w, 0, t), (s, 0, 0), [(0, r * 1.25), (0.018, r)], 12)
                        self.lathe("black", (s * 0.3 * w, 0, t), (s, 0, 0), [(0.006, r), (0.006, 0)], 12)

    def tube(self, m, pts, r, seg=10, caps=True):
        """A pipe or hose along a polyline, mitred at the bends."""
        dirs = [unit(sub(b, a)) for a, b in zip(pts, pts[1:])]
        x, y, _ = basis(dirs[0])
        rings = []
        for i, p in enumerate(pts):
            d = unit(add(dirs[max(i - 1, 0)], dirs[min(i, len(dirs) - 1)]))
            x = unit(sub(x, mul(d, dot(x, d))))
            y = cross(d, x)
            stretch = 1 / max(0.5, dot(d, dirs[min(i, len(dirs) - 1)]))
            ns = [add(mul(x, math.cos(a)), mul(y, math.sin(a))) for a in (2 * math.pi * k / seg for k in range(seg))]
            rings.append(([add(p, mul(n, r * stretch)) for n in ns], ns))
        for (a, na), (b, nb) in zip(rings, rings[1:]):
            for k in range(seg):
                j = (k + 1) % seg
                self.face(m, [a[k], a[j], b[j], b[k]], [na[k], na[j], nb[j], nb[k]])
        if caps:
            self.face(m, rings[0][0][::-1])
            self.face(m, rings[-1][0])

    def lathe(self, m, at, axis, profile, seg=24, smooth=False):
        """A turned part: profile [(distance along axis, radius), ...] in order along its outside."""
        x, y, z = basis(axis)
        flat = []
        for (t0, r0), (t1, r1) in zip(profile, profile[1:]):
            flat.append(unit((t1 - t0, r0 - r1, 0)) if (t0, r0) != (t1, r1) else (1, 0, 0))   # (radial, axial)
        with self.at(at, x, y, z):
            ca = [(math.cos(2 * math.pi * k / seg), math.sin(2 * math.pi * k / seg)) for k in range(seg)]
            for i, ((t0, r0), (t1, r1)) in enumerate(zip(profile, profile[1:])):
                n0 = n1 = flat[i]
                if smooth:
                    n0 = unit(add(flat[max(i - 1, 0)], flat[i]))
                    n1 = unit(add(flat[i], flat[min(i + 1, len(flat) - 1)]))
                for k in range(seg):
                    (c0, s0), (c1, s1) = ca[k], ca[(k + 1) % seg]
                    pts = [(r0 * c0, r0 * s0, t0), (r0 * c1, r0 * s1, t0), (r1 * c1, r1 * s1, t1), (r1 * c0, r1 * s0, t1)]
                    ns = [(n0[0] * c0, n0[0] * s0, n0[1]), (n0[0] * c1, n0[0] * s1, n0[1]), (n1[0] * c1, n1[0] * s1, n1[1]), (n1[0] * c0, n1[0] * s0, n1[1])]
                    if r0 < 1e-6: pts, ns = pts[1:], ns[1:]
                    elif r1 < 1e-6: pts, ns = pts[:3], ns[:3]
                    self.face(m, pts, ns)

    def rod(self, m, p, q, r, seg=12):
        self.tube(m, [p, q], r, seg)

    def drum(self, m, p, q, r, seg=24, c=0.02):
        """A capped cylinder with chamfered ends."""
        n = size(sub(q, p))
        self.lathe(m, p, sub(q, p), [(0, 0), (0, r - c), (c, r), (n - c, r), (n, r - c), (n, 0)], seg)

    def torus(self, m, at, axis, R, r, seg=32, sides=10):
        self.lathe(m, at, axis, [(-r * math.cos(a), R + r * math.sin(a)) for a in (2 * math.pi * k / sides for k in range(sides + 1))], seg, smooth=True)

    def tank(self, m, p, q, r, seg=24):
        """A pressure vessel with domed ends."""
        n, d = size(sub(q, p)), 0.55 * r
        dome = [(d * (1 - math.cos(a)), r * math.sin(a)) for a in (math.pi / 2 * k / 5 for k in range(6))]
        self.lathe(m, p, sub(q, p), dome + [(n - t, s) for t, s in reversed(dome)], seg, smooth=True)

    def bolts(self, m, pts, axis, r=0.022, h=0.018):
        for p in pts:
            self.lathe(m, p, axis, [(0, r), (h, 0.8 * r), (h, 0)], 6 if r > 0.015 else 4)

    def plate(self, m, pts, thick, c=0.008):
        """A flat convex plate: pts on its back face, thickened along the side their order turns to."""
        n = normal(tuple(pts))
        mid = centroid(pts)
        top = [add(add(p, mul(n, thick)), mul(unit(sub(mid, p)), c)) for p in pts]
        k = len(pts)
        self.face(m, top)
        self.face(m, pts[::-1])
        for i in range(k):
            j = (i + 1) % k
            self.face(m, [pts[i], pts[j], top[j], top[i]])

    # ---- shells: quads (a, b, c, d) counter-clockwise from outside
    def loft(self, m, rings, skip=(), caps=(True, True)):
        for i, (a, b) in enumerate(zip(rings, rings[1:])):
            for k in range(len(a)):
                if (i, k) not in skip and k not in skip:
                    self.quad(m, side(a, b, k))
        if caps[0]: self.face(m, rings[0])
        if caps[1]: self.face(m, rings[-1][::-1])

    def quad(self, m, q):
        """A quad, split in two where it isn't flat."""
        n = normal(tuple(q))
        if n is None:
            return
        if max(abs(dot(n, sub(p, q[0]))) for p in q) < 1e-3:
            self.face(m, q)
        else:
            self.face(m, [q[0], q[1], q[2]])
            self.face(m, [q[0], q[2], q[3]])

    def patch(self, q, u0, u1, v0, v1, h=0.03, c=0.015, lift=0.0, m="ochre2"):
        """A raised plate on part of a shell quad (u along a→b, v along a→d)."""
        n = normal(tuple(q))
        def at(u, v): return add(lerp(lerp(q[0], q[1], u), lerp(q[3], q[2], u), v), mul(n, lift))
        base = [at(u0, v0), at(u1, v0), at(u1, v1), at(u0, v1)]
        self.plate(m, base, h, c * 1.4)

    def pane(self, q, border, depth=0.12, outer="ochre", rim="frame", inner="liner2", glass="glass"):
        """A window in a shell quad: outer frame, reveal, glass, inner frame. border: m at each side or (ab, bc, cd, da)."""
        b = border if isinstance(border, tuple) else (border,) * 4
        n = normal(tuple(q))
        hole = inset(q, b, n)
        deep = [sub(p, mul(n, depth)) for p in hole]
        back = [sub(p, mul(n, depth)) for p in q]
        lip = [add(p, mul(n, 0.018)) for p in hole]
        ring = inset(q, tuple(max(0.0, v - 0.05) for v in b), n)
        for i in range(4):
            j = (i + 1) % 4
            self.quad(outer, [q[i], q[j], ring[j], ring[i]])
            self.quad(rim, [ring[i], ring[j], add(lip[j], (0, 0, 0)), lip[i]])
            self.quad(rim, [lip[i], lip[j], deep[j], deep[i]])
            self.quad(inner, [back[j], back[i], deep[i], deep[j]])
        g = [sub(p, mul(n, depth * 0.45)) for p in hole]
        self.face(glass, g)
        self.face(glass, [sub(p, mul(n, 0.012)) for p in g][::-1])

    def skin(self, q, depth=0.12, outer="ochre", inner="liner"):
        """A shell quad with its inside face."""
        n = normal(tuple(q))
        self.quad(outer, q)
        self.quad(inner, [sub(p, mul(n, depth)) for p in q][::-1])

    def windowed(self, q, u0, u1, v0, v1, border=0.07, depth=0.12, **looks):
        """A shell quad with one window in it (u along a→b, v along a→d)."""
        us, vs = (0, u0, u1, 1), (0, v0, v1, 1)
        def at(u, v): return lerp(lerp(q[0], q[1], u), lerp(q[3], q[2], u), v)
        for i in range(3):
            for j in range(3):
                cell = [at(us[i], vs[j]), at(us[i + 1], vs[j]), at(us[i + 1], vs[j + 1]), at(us[i], vs[j + 1])]
                if us[i + 1] - us[i] < 1e-6 or vs[j + 1] - vs[j] < 1e-6:
                    continue
                if i == j == 1: self.pane(cell, border, depth, **looks)
                else: self.skin(cell, depth, looks.get("outer", "ochre"), "liner")

    def stripes(self, p, along, across, length, width, n, h=0.004):
        """Black slashes on an ochre-yellow strip: p a corner, along/across unit axes; faces along x across."""
        up = cross(along, across)
        def at(u, v, k): return add(add(add(p, mul(along, u)), mul(across, v)), mul(up, k))
        self.face("hazard", [at(0, 0, h), at(length, 0, h), at(length, width, h), at(0, width, h)])
        step = length / n
        for k in range(n):
            a, s = k * step, min(step / 2, width)
            self.face("black", [at(a, 0, 2 * h), at(a + step / 2, 0, 2 * h), at(min(a + step / 2 + s, length), width, 2 * h), at(min(a + s, length), width, 2 * h)])

    # ---- checks and output
    def intruders(self, zones, skip=("liner", "liner2")):
        """Materials whose faces reach into a walkable zone (box shrunk 5 cm)."""
        bad = set()
        for m, faces in self.faces.items():
            if m in skip:
                continue
            for pts, _ in faces:
                for z in zones:
                    lo, hi = [v + 0.05 for v in z["min"]], [v - 0.05 for v in z["max"]]
                    if any(max(p[i] for p in pts) < lo[i] or min(p[i] for p in pts) > hi[i] for i in range(3)):
                        continue
                    if clip(pts, lo, hi):
                        bad.add(f"{m} cuts into {z['id']} near {tuple(round(v, 2) for v in centroid(pts))}")
        return sorted(bad)

    def write(self, folder, prefix):
        os.makedirs(folder, exist_ok=True)
        tris = 0
        for m, faces in self.faces.items():
            vs, ns, out = {}, {}, []      # shared points and normals keep the files small
            for pts, nrm in faces:
                flat = normal(tuple(pts))
                if flat is None:
                    continue
                nrm = nrm or [flat] * len(pts)
                pi = [vs.setdefault("{:.4f} {:.4f} {:.4f}".format(*p), len(vs) + 1) for p in pts]
                ni = [ns.setdefault("{:.3f} {:.3f} {:.3f}".format(*n), len(ns) + 1) for n in nrm]
                out.append("f " + " ".join(f"{i}//{j}" for i, j in zip(pi, ni)))
                tris += len(pts) - 2
            out = [f"v {v}" for v in vs] + [f"vn {v}" for v in ns] + out
            with open(f"{folder}/{prefix}{m}.obj", "w") as f:
                f.write("\n".join(out) + "\n")
        return tris


class _Place:
    def __init__(self, model, *frame): self.model, self.frame = model, frame
    def __enter__(self): self.model.stack.append(self.frame)
    def __exit__(self, *_): self.model.stack.pop()


@contextlib.contextmanager
def placed(models, scene, offset):
    """Builds a module moved by offset: `with placed((x, n), s, (0, 1.2, 0)): ...`"""
    before, scene.offset = scene.offset, add(scene.offset, offset)
    for m in models: m.stack.append((offset, (1, 0, 0), (0, 1, 0), (0, 0, 1)))
    yield
    for m in models: m.stack.pop()
    scene.offset = before


def side(a, b, k):
    """Quad k between two rings (a nearer +Z), counter-clockwise from outside."""
    j = (k + 1) % len(a)
    return [a[k], b[k], b[j], a[j]]


def section(z, w, wt, wb, yb, ylo, yhi, yt, cx=0.0):
    """Tarnholt's hull ring: wide waist, cut shoulders and bilges. Edge 0 starboard, 1 shoulder, 2 roof, 3, 4 port, 5, 6 belly, 7."""
    return [(cx + x, y, z) for x, y in ((w, ylo), (w, yhi), (wt, yt), (-wt, yt), (-w, yhi), (-w, ylo), (-wb, yb), (wb, yb))]


def inset(q, b, n):
    """A convex quad moved in by b[i] at edge i→i+1."""
    lines = []
    for i in range(4):
        d = unit(sub(q[(i + 1) % 4], q[i]))
        lines.append((add(q[i], mul(cross(n, d), b[i])), d))
    out = []
    for i in range(4):
        (p, d), (r, e) = lines[i - 1], lines[i]
        k = cross(d, e)
        out.append(add(p, mul(d, dot(cross(sub(r, p), e), k) / max(dot(k, k), 1e-9))))
    return out


def clip(pts, lo, hi):
    """The part of a polygon inside a box (Sutherland-Hodgman); empty when outside."""
    for i in range(3):
        for bound, s in ((lo[i], 1), (hi[i], -1)):
            out = []
            for a, b in zip(pts, pts[1:] + pts[:1]):
                da, db = s * (a[i] - bound), s * (b[i] - bound)
                if da > 0: out.append(a)
                if (da > 0) != (db > 0): out.append(lerp(a, b, da / (da - db)))
            pts = out
            if len(pts) < 3:
                return []
    return pts


# ------------------------------------------------------------------------------------------------ family parts
def half(z, w, wt, wb, yb, ylo, yhi, yt):
    """Starboard half of a hull ring, belly to roof: quads 0 belly, 1 bilge, 2 side, 3 shoulder, 4 roof."""
    return [(x, y, z) for x, y in ((0, yb), (wb, yb), (w, ylo), (w, yhi), (wt, yt), (0, yt))]


def grow(ring, d):
    """A half ring moved outward by d (same corners, offset edges)."""
    out = []
    for i, p in enumerate(ring):
        a = ring[i - 1] if i else (-1, p[1], p[2])
        b = ring[i + 1] if i + 1 < len(ring) else (-1, p[1], p[2])
        n1, n2 = (unit((q[1] - o[1], o[0] - q[0], 0)) for o, q in ((a, p), (p, b)))
        k = d / max(0.3, 1 + dot(n1, n2))
        out.append((p[0] + (n1[0] + n2[0]) * k if p[0] else 0, p[1] + (n1[1] + n2[1]) * k, p[2]))
    return out


def annulus(m, mat, outer, inner, z, facing):
    """The flat ring between two half rings at depth z."""
    for k in range(len(outer) - 1):
        q = [(*r[i][:2], z) for r, i in ((outer, k), (outer, k + 1), (inner, k + 1), (inner, k))]
        n = normal(tuple(q))
        if n:
            m.face(mat, q if n[2] * facing > 0 else q[::-1])


def hoop(m, mat, ring, z0, z1, d, skip=()):
    """A flat band standing d proud of the hull."""
    out = grow(ring, d)
    a, b = [(*p[:2], z1) for p in out], [(*p[:2], z0) for p in out]
    for k in range(5):
        if k in skip:
            continue
        m.quad(mat, side(a, b, k))
        for z, f in ((z0, -1), (z1, 1)):
            annulus(m, mat, out[k:k + 2], ring[k:k + 2], z, f)


def both(m, build):
    """Builds a part on starboard and mirrored on port; build(s) gets +1 or -1."""
    build(1)
    with m.mirrored():
        build(-1)


PORTAL = ((0, 3.0), (3.4, 3.0), (4.5, 1.9), (4.5, -0.56), (3.7, -1.36), (0, -1.36))   # frame centre line, starboard


def portal(m, z, w=0.30, h=0.34, line=PORTAL):
    """The load frame's ring: girders with bolted gusset plates at the corners."""
    def build(_):
        for a, b in zip(line, line[1:]):
            d = unit((b[0] - a[0], b[1] - a[1], 0))
            ea, eb = (0.0 if p[0] == 0 else 0.1 for p in (a, b))
            m.girder((a[0] - d[0] * ea, a[1] - d[1] * ea, z), (b[0] + d[0] * eb, b[1] + d[1] * eb, z), w, h, up=(-d[1], d[0], 0))
        for i in range(1, len(line) - 1):
            p, a, b = line[i], line[i - 1], line[i + 1]
            da, db = unit(sub(a, p)), unit(sub(b, p))
            for s in (-1, 1):
                pts = []
                for u, v in ((da, db), (db, da)):
                    t = unit(sub(v, mul(u, dot(u, v))))      # in-plane, towards the inside
                    pts += [(p[0] + u[0] * 0.62 + t[0] * k, p[1] + u[1] * 0.62 + t[1] * k, z + s * (w / 2)) for k in ((-0.15, 0.17) if u is da else (0.17, -0.15))]
                q = pts + [(p[0] - (da[0] + db[0]) * 0.2, p[1] - (da[1] + db[1]) * 0.2, z + s * (w / 2))]
                if normal(tuple(q))[2] * s < 0:
                    q = q[::-1]
                m.plate("frame2", q, 0.03)
                spots = [(p[0] + u[0] * t + n[0] * k, p[1] + u[1] * t + n[1] * k, z + s * (w / 2 + 0.03))
                         for u, n in ((da, (-da[1], da[0])), (db, (-db[1], db[0]))) for t in (0.2, 0.36, 0.52) for k in (-0.1, 0.1)]
                m.bolts("steel", spots, (0, 0, s), 0.024, 0.022)
    both(m, build)


def skid(m, x, z, length=1.5, top=-1.2):
    """A landing shoe on two short oleos under the frame (the pad is at y -1.66)."""
    m.box("frame2", (x - 0.34, -1.57, z - length / 2), (x + 0.34, -1.49, z + length / 2), 0.02)
    m.box("rubber", (x - 0.31, -1.655, z - length / 2 + 0.04), (x + 0.31, -1.57, z + length / 2 - 0.04), 0.02)
    for s in (-1, 1):
        m.rod("steel", (x, -1.5, z + s * length * 0.33), (x, top, z + s * length * 0.33), 0.07)
        m.drum("frame", (x, -1.38, z + s * length * 0.33), (x, top + 0.1, z + s * length * 0.33), 0.12, 16)
        m.beam("frame2", (x, -1.47, z + s * length * 0.45), (x, top + 0.05, z + s * length * 0.12), 0.09, 0.05)


def drive(m, x, y, z, barrel="ochre", r=1.0):
    """The MD-900 in Tarnholt's mount: ribbed barrel, reaction chamber, open magnetic nozzle (coils on struts)."""
    at, k = (x, y, z), r
    m.lathe("frame2", at, ALONG_Z, [(0, 0), (0, 0.42 * k), (0.12, 0.52 * k), (0.42, 0.80 * k), (0.8, 0.95 * k), (0.98, 0.97 * k)], 32, smooth=False)
    for i in range(12):     # feed lines over the intake dome
        a = 2 * math.pi * i / 12
        c, s = math.cos(a), math.sin(a)
        m.tube("copper" if i % 3 else "steel", [(x + c * q * k, y + s * q * k, z + t) for t, q in ((-0.05, 0.34), (0.10, 0.58), (0.42, 0.86), (0.85, 0.995), (1.05, 0.97))], 0.028, 7)
    m.lathe("steel", at, ALONG_Z, [(-0.1, 0), (-0.1, 0.2), (-0.04, 0.26), (0.0, 0.26)], 16)
    m.lathe(barrel, at, ALONG_Z, [(0.98, 0.9 * k), (0.98, 0.93 * k), (3.62, 0.93 * k), (3.62, 0.9 * k)], 40)
    for t in (0.98, 1.85, 2.72, 3.58):
        m.lathe("frame", at, ALONG_Z, [(t - 0.09, 0.92 * k), (t - 0.07, 1.0 * k), (t + 0.07, 1.0 * k), (t + 0.09, 0.92 * k)], 40)
        for i in range(20):
            a = 2 * math.pi * i / 20
            m.box("steel", *[(x + math.cos(a) * 0.997 * k + e, y + math.sin(a) * 0.997 * k + e, z + t + e) for e in (-0.02, 0.02)], 0)
    for i in range(8):      # raised service plates between the bands
        a = 2 * math.pi * (i + 0.5) / 8
        n = (math.cos(a), math.sin(a), 0)
        with m.at(add((x, y, z + 1.42 + 0.87 * (i % 3)), mul(n, 0.915 * k)), (-n[1], n[0], 0), (0, 0, 1), n):
            m.box("ochre2" if i % 2 else "frame2", (-0.24, -0.27, 0), (0.24, 0.27, 0.05), 0.012)
            m.bolts("steel", [(u, v, 0.05) for u in (-0.2, 0.2) for v in (-0.23, 0.23)], ALONG_Z, 0.014, 0.01)
    # reaction chamber
    m.lathe("bell", at, ALONG_Z, [(3.62, 0.9 * k), (3.75, 0.78 * k), (4.3, 0.70 * k), (4.6, 0.52 * k), (4.75, 0.45 * k), (4.75, 0.33 * k), (4.5, 0.27 * k)], 32)
    for t, R in ((3.86, 0.80), (4.02, 0.79), (4.18, 0.775)):
        m.torus("copper", (x, y, z + t), ALONG_Z, R * k, 0.055, 30, 6)
    m.lathe("plasma", at, ALONG_Z, [(4.52, 0.29 * k), (4.52, 0)], 24)
    # magnetic nozzle
    coils = ((4.98, 0.56), (5.5, 0.69), (6.05, 0.82), (6.62, 0.95))
    for t, R in coils:
        m.torus("frame2", (x, y, z + t), ALONG_Z, R * k, 0.085, 32, 8)
        m.torus("copper", (x, y, z + t), ALONG_Z, (R - 0.075) * k, 0.035, 28, 5)
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        c, s = math.cos(a), math.sin(a)
        pts = [(x + c * q * k, y + s * q * k, z + t) for t, q in ((4.15, 0.80), (4.98, 0.66), (6.72, 1.06))]
        for p, q in zip(pts, pts[1:]):
            m.beam("frame", p, q, 0.07, 0.11, up=(c, s, 0), c=0.012)
        m.tube("steel", [(x + math.cos(a + 0.12) * q * k, y + math.sin(a + 0.12) * q * k, z + t) for t, q in ((4.2, 0.80), (4.98, 0.66), (6.6, 1.03))], 0.02, 6)


def radiator(m, z0, z1, rake, span=5.0, fold=0.35):
    """One standing radiator sail in a local frame: X outward along the sail, Y its normal, Z aft. The leading edge is raked."""
    def lead(x): return z0 + rake * max(0.0, (x - fold) / (span - fold))
    for s in (-1, 1):
        q = [(fold, s * 0.028, z0 + 0.06), (fold, s * 0.028, z1 - 0.06), (span - 0.08, s * 0.028, z1 - 0.06), (span - 0.08, s * 0.028, lead(span) + 0.06)]
        if normal(tuple(q))[1] * s < 0:
            q = q[::-1]
        m.face("radiator", q)
        n = round((z1 - z0) / 0.2)
        for i in range(n):      # heat pipes: along the sail, starting behind the raked edge
            z = z0 + 0.12 + (z1 - z0 - 0.24) * i / (n - 1)
            end = span - 0.12 if z > lead(span) + 0.05 else fold + (z - z0 - 0.05) / max(rake, 1e-6) * (span - fold)
            if end > fold + 0.3:
                m.tube("copper" if i % 4 == 0 else "bell", [(fold - 0.05, s * 0.045, z), (end, s * 0.045, z)], 0.026, 5, caps=False)
        for i in range(1, 6):   # cross ribs
            x = fold + (span - fold) * i / 6
            m.box("frame2", (x - 0.025, s * 0.03, lead(x) + 0.03), (x + 0.025, s * 0.085, z1 - 0.03), 0.008)
    m.beam("frame", (fold, 0, z0), (span, 0, lead(span)), 0.13, 0.15, up=(0, 1, 0))
    m.beam("frame", (fold - 0.05, 0, z1), (span + 0.05, 0, z1), 0.13, 0.15, up=(0, 1, 0))
    m.beam("ochre2", (span, 0, lead(span) - 0.07), (span, 0, z1 + 0.07), 0.18, 0.19, up=(0, 1, 0), c=0.05)
    m.drum("steel", (fold - 0.08, 0, z0 - 0.02), (fold - 0.08, 0, z1 + 0.02), 0.11, 16)                # coolant header
    for z in (z0 + 0.35, (z0 + z1) / 2, z1 - 0.35):                                                      # hinge and actuator
        m.box("frame", (-0.12, -0.13, z - 0.1), (fold - 0.02, 0.13, z + 0.1), 0.02)
        m.drum("steel", (0.02, -0.17, z), (0.02, 0.17, z), 0.06, 12)
    m.rod("steel", (0.0, -0.32, z0 + 0.6), (1.5, -0.09, z0 + 0.75), 0.035)
    m.drum("frame2", (0.0, -0.32, z0 + 0.6), (0.8, -0.20, z0 + 0.68), 0.06, 12)


def thruster_block(m, p, out, fore):
    """An RCS cluster: armoured block, nozzles outward, up, down and along the ship (fore: -1 or +1 in Z)."""
    x, y, z = p
    m.box("frame2", (x - 0.16, y - 0.24, z - 0.3), (x + 0.16, y + 0.24, z + 0.3), 0.05)
    m.box("ochre2", (x + out * 0.14, y - 0.17, z - 0.24), (x + out * 0.19, y + 0.17, z + 0.24), 0.02)
    cone = [(0, 0.05), (0.13, 0.095), (0.13, 0.08), (0.02, 0.035), (0.02, 0)]
    for at, axis in (((x + out * 0.19, y, z - 0.1), (out, 0, 0)), ((x + out * 0.19, y, z + 0.12), (out, 0, 0)), ((x, y + 0.24, z), (0, 1, 0)), ((x, y - 0.24, z), (0, -1, 0)), ((x, y, z + fore * 0.3), (0, 0, fore))):
        m.lathe("bell", at, axis, cone, 14)


def emblem(m, at, x, y, s, mat="white"):
    """The Tarnholt mark as flat paint, s tall: see EMBLEM."""
    with m.at(at, x, y, cross(x, y)):
        for poly in EMBLEM:
            m.face(mat, [(u * s, v * s, 0) for u, v in poly])


# The mark in a 1 x 1 field centred on 0 (logo.svg has the same points), five stencil plates: beam, post and two knee
# braces carry the load down to one footing. It reads as a T, a braced load frame and an ore chute.
EMBLEM = (
    [(-0.46, 0.25), (0.46, 0.25), (0.46, 0.37), (0.39, 0.44), (-0.39, 0.44), (-0.46, 0.37)],
    [(-0.085, -0.25), (0.085, -0.25), (0.085, 0.19), (-0.085, 0.19)],
    [(0.145, -0.25), (0.30, -0.25), (0.46, 0.19), (0.305, 0.19)],
    [(-0.305, 0.19), (-0.46, 0.19), (-0.30, -0.25), (-0.145, -0.25)],
    [(-0.28, -0.31), (-0.215, -0.44), (0.215, -0.44), (0.28, -0.31)],
)


# ------------------------------------------------------------------------------------------------ interior kit (Model `m`, Scene `s`)
def wall_dress(m, X, inward, z0, z1, ceil=1.8, deck=-0.5, pitch=1.0, rail=True, skip=()):
    """A side wall at x = X facing `inward`: kick plate, padded dado, upper panels, cable tray with a light strip.
    skip: (z0, z1, y0, y1) windows and doorways to stay clear of."""
    def clear(a, b, y0, y1): return not any(a < q[1] and b > q[0] and y0 < q[3] and y1 > q[2] for q in skip)
    n = max(1, round((z1 - z0) / pitch))
    for i in range(n):
        a, b = z0 + (z1 - z0) * i / n + 0.025, z0 + (z1 - z0) * (i + 1) / n - 0.025
        for mat, y0, y1, d, c in (("frame2", deck, deck + 0.12, 0.035, 0.008), ("liner2", deck + 0.15, 0.36, 0.045, 0.02), ("liner", 0.50, 1.40, 0.03, 0.012)):
            if clear(a, b, y0, y1):
                m.box(mat, (X, y0, a), (X + inward * d, y1, b), c)
                if mat == "liner":
                    m.bolts("steel", [(X + inward * d, y, z) for y in (0.55, 1.35) for z in (a + 0.05, b - 0.05)], (inward, 0, 0), 0.012, 0.008)
        if rail and clear(a, b, 0.4, 0.46):
            m.tube("hazard", [(X + inward * 0.075, 0.43, a - 0.02), (X + inward * 0.075, 0.43, b + 0.02)], 0.016, 8)
            m.box("frame2", (X, 0.415, (a + b) / 2 - 0.02), (X + inward * 0.07, 0.445, (a + b) / 2 + 0.02), 0.004)
    m.box("frame2", (X, ceil - 0.24, z0), (X + inward * 0.16, ceil - 0.2, z1), 0.008)
    m.box("frame2", (X + inward * 0.135, ceil - 0.24, z0), (X + inward * 0.16, ceil - 0.13, z1), 0.006)
    m.box("strip", (X + inward * 0.03, ceil - 0.262, z0 + 0.06), (X + inward * 0.11, ceil - 0.24, z1 - 0.06), 0)
    for k, (mat, r) in enumerate((("copper", 0.022), ("dark", 0.028), ("steel", 0.018))):
        m.tube(mat, [(X + inward * (0.03 + 0.045 * k), ceil - 0.165, z0), (X + inward * (0.03 + 0.045 * k), ceil - 0.165, z1)], r, 7)


def rib(m, half_w, z, ceil=1.8, deck=-0.5, d=0.09, w=0.12, mat="ochre2", sides=(-1, 1)):
    """A frame showing inside: posts, haunches and a ceiling beam."""
    for s in sides:
        m.box(mat, (s * half_w, deck, z - w / 2), (s * (half_w - d), ceil - 0.28, z + w / 2), 0.012)
        m.beam(mat, (s * (half_w - d / 2), ceil - 0.32, z), (s * (half_w - 0.36), ceil - d / 2, z), w, d, up=(s, 1, 0))
    m.box(mat, (-half_w + 0.34, ceil - d, z - w / 2), (half_w - 0.34, ceil, z + w / 2), 0.012)


def doorway(m, s, z, label=("", ""), half_w=0.45, top=1.5, thick=0.1, deck=-0.5):
    """Trim on both faces of a door in a cross bulkhead: posts, cut corners, striped lintel, lamp and sign (forward face, aft face)."""
    for f, name in ((-1, label[0]), (1, label[1])):
        a, b = z + f * thick, z + f * (thick + 0.05)
        for q in (-1, 1):
            m.box("frame", (q * half_w, deck, a), (q * (half_w + 0.13), top + 0.13, b), 0.012)
            m.convex("frame", [[(q * half_w, top, w), (q * (half_w - 0.13), top, w), (q * half_w, top - 0.13, w)] for w in (a, b)]
                     + [[(q * u[0], u[1], a), (q * v[0], v[1], a), (q * v[0], v[1], b), (q * u[0], u[1], b)]
                        for u, v in (((half_w, top), (half_w - 0.13, top)), ((half_w - 0.13, top), (half_w, top - 0.13)), ((half_w, top - 0.13), (half_w, top)))])
        m.box("frame", (-half_w, top, a), (half_w, top + 0.13, b), 0.012)
        m.stripes((-f * half_w, top + 0.02, b), (f, 0, 0), (0, 1, 0), 2 * half_w, 0.05, 8, 0.003)
        m.box("amber", (-0.09, top + 0.085, b), (0.09, top + 0.11, b + 0.015), 0.004)
        if name:
            s.text(name, (0, top + 0.2, z + f * (thick + 0.006)), (0, 0, f), 0.075)


def crew_seat(m, s, name, x, z, deck=-0.5, facing=1):
    """A shock-mounted seat (origin 0.75 m over the deck) with side stick and throttle; the collider is one box."""
    y = deck + 0.75
    with m.at((x, y, z)):
        m.box("frame2", (-0.24, -0.75, -0.3), (0.24, -0.71, 0.3), 0.01)
        m.drum("steel", (0, -0.72, 0), (0, -0.38, 0), 0.055, 16)
        m.drum("frame", (0, -0.72, 0), (0, -0.52, 0), 0.09, 16)
        for q in (-1, 1):
            m.beam("frame", (q * 0.18, -0.7, 0.2), (q * 0.18, -0.36, -0.1), 0.04, 0.06)
        m.box("frame2", (-0.29, -0.38, -0.32), (0.29, -0.3, 0.32), 0.02)
        m.box("leather", (-0.24, -0.3, -0.32), (0.24, -0.15, 0.26), 0.05)
        for q in (-1, 1):       # bolsters
            m.box("fabric", (q * 0.22, -0.3, -0.28), (q * 0.31, -0.1, 0.26), 0.035)
        with m.at((0, -0.14, 0.27), (1, 0, 0), (0, 0.985, 0.17), (0, -0.17, 0.985)):
            m.box("frame2", (-0.27, -0.12, 0.08), (0.27, 0.92, 0.13), 0.02)
            m.box("leather", (-0.2, 0.0, -0.03), (0.2, 0.36, 0.09), 0.045)
            m.box("leather", (-0.2, 0.38, -0.02), (0.2, 0.8, 0.09), 0.045)
            for q in (-1, 1):
                m.box("fabric", (q * 0.19, 0.02, -0.06), (q * 0.29, 0.78, 0.09), 0.035)
                m.box("dark", (q * 0.07, 0.05, -0.045), (q * 0.12, 0.86, -0.028), 0.004)     # harness
            m.box("leather", (-0.14, 0.86, -0.01), (0.14, 1.08, 0.09), 0.04)
            m.box("steel", (-0.05, 0.3, -0.06), (0.05, 0.38, -0.028), 0.01)
        for q in (-1, 1):
            m.beam("frame", (q * 0.35, -0.34, 0.12), (q * 0.35, 0.02, 0.12), 0.05, 0.07)
            m.box("rubber", (q * 0.30, 0.02, -0.3), (q * 0.40, 0.07, 0.22), 0.02)
        m.tube("dark", [(0.3, 0.05, -0.4), (0.3, 0.14, -0.4)], 0.022, 10)                    # side stick
        m.box("rubber", (0.272, 0.13, -0.435), (0.328, 0.26, -0.37), 0.018)
        m.box("frame2", (0.24, -0.01, -0.47), (0.36, 0.05, -0.30), 0.015)
        m.box("frame2", (-0.40, -0.01, -0.5), (-0.27, 0.05, -0.30), 0.015)                   # throttle
        m.beam("steel", (-0.33, 0.04, -0.4), (-0.33, 0.15, -0.35), 0.02, 0.03)
        m.box("rubber", (-0.385, 0.14, -0.38), (-0.275, 0.19, -0.32), 0.015)
        m.box("red", (-0.375, 0.155, -0.387), (-0.355, 0.175, -0.378), 0.002)
    s.solid(f"{name}Body", (x - 0.3, deck, z - 0.3), (x + 0.3, y + 0.0, z + 0.45))


def switches(m, at, x, y, cols, rows, dx=0.045, dy=0.05, seed=0):
    """A panel of toggles, buttons and lamps on a surface with axes x, y."""
    n = cross(x, y)
    with m.at(at, x, y, n):
        m.box("dark", (-dx * 0.7, -dy * 0.7, 0), (dx * (cols - 0.3), dy * (rows - 0.3), 0.008), 0.003)
        for i in range(cols):
            for j in range(rows):
                k, u, v = (i * 7 + j * 5 + seed) % 6, i * dx, j * dy
                if k in (0, 3):
                    m.box("steel", (u - 0.004, v - 0.004, 0.008), (u + 0.004, v + 0.012, 0.03), 0)
                elif k == 1:
                    m.box("amber" if (i + j + seed) % 3 else "green", (u - 0.012, v - 0.008, 0.008), (u + 0.012, v + 0.008, 0.014), 0)
                elif k == 4:
                    m.lathe("frame2", (u, v, 0.008), ALONG_Z, [(0, 0.014), (0.016, 0.011), (0.016, 0)], 10)
                else:
                    m.box("liner2", (u - 0.013, v - 0.013, 0.008), (u + 0.013, v + 0.013, 0.016), 0.003)


def cabinet(m, s, name, lo, hi, front, doors=1, mat="liner", handle=True, solid=True):
    """A closed unit: carcass, doors with shadow gaps, handles, vents. front: 'x+', 'x-', 'z+' or 'z-'."""
    axis, sgn = (0 if front[0] == "x" else 2), (1 if front[1] == "+" else -1)
    m.box("liner2", lo, hi, 0.012)
    face = max(lo[axis], hi[axis]) if sgn > 0 else min(lo[axis], hi[axis])
    o = 2 - axis
    a, b = min(lo[o], hi[o]), max(lo[o], hi[o])
    for i in range(doors):
        u0, u1 = a + (b - a) * i / doors + 0.015, a + (b - a) * (i + 1) / doors - 0.015
        def p(u, y, d): return (face + sgn * d, y, u) if axis == 0 else (u, y, face + sgn * d)
        m.box(mat, p(u0, lo[1] + 0.05, 0), p(u1, hi[1] - 0.02, 0.022), 0.008)
        if handle:
            h = min(0.9, (lo[1] + hi[1]) / 2 + 0.12)
            m.tube("steel", [p(u1 - 0.07, h - 0.09, 0.02), p(u1 - 0.07, h - 0.09, 0.055), p(u1 - 0.07, h + 0.09, 0.055), p(u1 - 0.07, h + 0.09, 0.02)], 0.009, 7)
        for k in range(4):
            y = hi[1] - 0.1 - 0.03 * k
            m.box("black", p((u0 + u1) / 2 - 0.12, y, 0.021), p((u0 + u1) / 2 + 0.12, y + 0.012, 0.0235), 0)
    if solid:
        s.solid(name, lo, hi)


# ------------------------------------------------------------------------------------------------ the scene file
SCRIPTS = {
    "ctrl": "Gameplay/Ships/ShipController.cs", "interior": "Gameplay/Ships/ShipInterior.cs", "seat": "Gameplay/Interaction/PilotSeat.cs",
    "mfd": "Presentation/Cockpit/CockpitMfd.cs", "repair": "Gameplay/Interaction/RepairPanel.cs", "breaches": "Gameplay/Ships/CabinBreaches.cs",
    "light": "Presentation/Cockpit/CabinLighting.cs", "airlock": "Gameplay/Interaction/Airlock.cs", "door": "Gameplay/Interaction/Door.cs",
    "extinguisher": "Gameplay/Interaction/ExtinguisherStation.cs", "fires": "Gameplay/Ships/CabinFires.cs",
    "hud": "Presentation/Diegetic/CanopyHud.cs", "gauges": "Gameplay/Ships/Brands/Tarnholt/BinGauges.cs", "cutter": "Gameplay/Ships/Brands/Tarnholt/CutterRig.cs",
    "airlock_panel": "Gameplay/Interaction/AirlockPanel.cs", "cargo": "Gameplay/Interaction/CargoAccess.cs",
}


def vec(v): return "Vector{}({})".format(len(v), ", ".join(f"{x:.5g}" for x in v))


DISPLAY = "Color(0.9, 0.92, 0.84, 1)"       # bone-white figures; amber and red are left to warnings
BEZEL = "Color(0.04, 0.042, 0.046, 1)"
CABIN = "Color(1, 0.94, 0.86, 1)"           # plain work light


class Scene:
    def __init__(self, name, model_dir, ship_json):
        self.name, self.dir, self.json = name, model_dir, ship_json
        self.subs, self.ids, self.hull, self.fit, self.tail, self.shapes, self.names = [], {}, [], [], [], [], set()
        self.used = set()
        self.lamps = []              # bin gauge lamps: centre, size, share of the hold that lights them
        self.offset = (0, 0, 0)      # where placed() puts the module being built

    def on(self, p): return add(p, self.offset)

    def res(self, kind, props):
        key = (kind, tuple(props.items()))
        if key not in self.ids:
            self.ids[key] = f"s{len(self.ids)}"
            self.subs.append(f'[sub_resource type="{kind}" id="{self.ids[key]}"]\n' + "\n".join(f"{k} = {v}" for k, v in props.items()) + "\n")
        return f'SubResource("{self.ids[key]}")'

    def material(self, m, free_form=False):
        if m == "strip":
            return 'SubResource("strip_mat")'
        if m == "deck":
            return 'ExtResource("m_deck")'
        if m in SURFACES:
            return self.res("ShaderMaterial", surfaces.params(**SURFACES[m], free_form=free_form))
        s = PLAIN[m]
        p = {"albedo_color": "Color({}, {}, {}, {})".format(*s["rgb"], s.get("alpha", 1)), "metallic": s.get("metallic", 0.0), "roughness": s["rough"]}
        if "alpha" in s:
            p["transparency"] = 1
        if "emit" in s:
            p |= {"emission_enabled": "true", "emission": "Color({}, {}, {}, 1)".format(*s["emit"]), "emission_energy_multiplier": s["energy"]}
        return self.res("StandardMaterial3D", p)

    def uniq(self, name):
        n, i = name, 1
        while n in self.names:
            i += 1
            n = f"{name}{i}"
        self.names.add(n)
        return n

    def solid(self, name, lo, hi, m=None):
        """A walkable box under Hull: floor, wall or furniture. Without a material it only collides (its look is in Fittings)."""
        c, s = mul(add(lo, hi), 0.5), tuple(abs(b - a) for a, b in zip(lo, hi))
        mesh = self.res("BoxMesh", ({"material": self.material(m)} if m else {}) | {"size": vec(s)})
        self.hull.append(f'[node name="{self.uniq(name)}" type="MeshInstance3D" parent="Hull"]\n' + ("" if m else "visible = false\n") + f"position = {vec(self.on(c))}\nmesh = {mesh}\n")

    def text(self, text, at, facing, height, m=(0.78, 0.76, 0.70), up=(0, 1, 0)):
        """Painted lettering on a surface facing `facing`."""
        x, y, z = basis(facing, up)
        self.fit.append(f'[node name="{self.uniq("Mark")}" type="Label3D" parent="Fittings"]\n'
                        f"transform = Transform3D({', '.join(f'{v:.5g}' for v in (x[0], y[0], z[0], x[1], y[1], z[1], x[2], y[2], z[2], *self.on(at)))})\n"
                        f"pixel_size = {height / 96:.5g}\nshaded = true\ndouble_sided = false\nalpha_cut = 1\ntexture_filter = 5\n"
                        f"modulate = Color({m[0]}, {m[1]}, {m[2]}, 1)\ntext = {json.dumps(text, ensure_ascii=False)}\nfont = SubResource(\"paint_font\")\nfont_size = 128\noutline_size = 0\nline_spacing = -20.0\n")

    def node(self, name, script, pos, props, rot=None, paths=("Ship",), extra=""):
        lines = [f'[node name="{name}" type="Node3D" parent="." node_paths=PackedStringArray({", ".join(json.dumps(p) for p in paths)})]', f"position = {vec(self.on(pos))}"]
        if rot:
            lines.append(f"rotation = {vec(rot)}")
        lines.append(f'script = ExtResource("{script}")')
        if "Ship" in paths:
            lines.append('Ship = NodePath("..")')
        self.used.add(script)
        self.tail.append("\n".join(lines + [f"{k} = {v}" for k, v in props.items()]) + "\n" + extra)

    def seat(self, name, pos, role, prompt=None, exit=(0.0, -0.75, 0.75), rot=None):
        self.node(name, "seat", pos, {"EyeOffset": "Vector3(0, 0.85, 0.15)", "ExitOffset": vec(exit), "Role": role} | ({"Prompt": f'"{prompt}"'} if prompt else {}), rot)

    def mfd(self, name, pos, rot, page, wh=(0.42, 0.32)):
        self.node(name, "mfd", pos, {"Page": page, "SizeM": vec(wh), "Tint": DISPLAY, "Background": "Color(0.018, 0.02, 0.022, 1)", "Bezel": BEZEL}, rot)

    def hud(self, pos):
        self.node("CanopyHud", "hud", pos, {"Tint": DISPLAY, "Bezel": BEZEL}, (0.12, 0, 0))

    def gauge(self, lo, hi, level):
        """One fill lamp, lit from this share of the whole hold on."""
        self.lamps.append((self.on(mul(add(lo, hi), 0.5)), tuple(abs(v) for v in sub(hi, lo)), level))

    def panel(self, name, pos, yaw, title, slots):
        self.node(name, "repair", pos, {"Title": f'"{title}"', "Slots": f"PackedStringArray({', '.join(json.dumps(s) for s in slots)})"}, (0, yaw, 0))

    def door(self, name, pos, door_id, width=0.9, yaw=0.0, height=1.95):
        self.node(name, "door", pos, {"Grid": 'NodePath("../Hull")', "Size": vec((width, height, 0.05)), "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": f'"{door_id}"', "PanelMaterial": self.material("ochre2")},
                  (0, yaw, 0) if yaw else None, ("Grid", "Ship"))

    def cabin_light(self, name, pos, rng, energy=0.7):
        self.used.add("light")
        self.tail.append(f'[node name="{name}" type="OmniLight3D" parent="." node_paths=PackedStringArray("Ship")]\nposition = {vec(self.on(pos))}\nlight_color = {CABIN}\nNormal = {CABIN}\n'
                         f'light_energy = {energy}\nomni_range = {rng}\nscript = ExtResource("light")\nShip = NodePath("..")\nStrips = SubResource("strip_mat")\n')

    def lamp(self, name, pos, rng, energy, rgb=(1, 0.93, 0.8)):
        """A work light outside (no shadow)."""
        self.fit.append(f'[node name="{name}" type="OmniLight3D" parent="Fittings"]\nposition = {vec(self.on(pos))}\nlight_color = Color({rgb[0]}, {rgb[1]}, {rgb[2]}, 1)\nlight_energy = {energy}\nomni_range = {rng}\n')

    def probe(self, name, lo, hi, ambient=0.7):
        c, s = mul(add(lo, hi), 0.5), sub(hi, lo)
        self.fit.append(f'[node name="{name}" type="ReflectionProbe" parent="Fittings"]\nposition = {vec(self.on(c))}\nsize = {vec(s)}\nbox_projection = true\ninterior = true\n'
                        f"ambient_mode = 2\nambient_color = Color(1, 0.93, 0.84, 1)\nambient_color_energy = {ambient}\n")

    def hull_shape(self, name, lo, hi):
        self.shapes.append(f'[node name="{name}" type="CollisionShape3D" parent="."]\nposition = {vec(self.on(mul(add(lo, hi), 0.5)))}\nshape = {self.res("BoxShape3D", {"size": vec(sub(hi, lo))})}\n')

    def cabin_systems(self, extinguisher):
        """Breach patches, fires and the hand extinguisher."""
        self.used |= {"breaches", "extinguisher", "fires"}
        self.tail.append('[node name="CabinBreaches" type="Node3D" parent="." node_paths=PackedStringArray("Ship")]\nscript = ExtResource("breaches")\nShip = NodePath("..")\n')
        self.fit.append(f'[node name="Extinguisher" type="Node3D" parent="Fittings"]\nposition = {vec(self.on(extinguisher))}\n')
        for n, h, y, r, m in (("Bottle", 0.42, 0, 0.07, "red"), ("Neck", 0.08, 0.24, 0.025, "steel"), ("Grip", 0.03, 0.29, 0.045, "black")):
            self.fit.append(f'[node name="{n}" type="MeshInstance3D" parent="Fittings/Extinguisher"]\nposition = Vector3(0, {y}, 0)\nmesh = '
                            + self.res("CylinderMesh", {"material": self.material(m, True), "top_radius": r * (0.85 if n == "Bottle" else 1), "bottom_radius": r, "height": h, "radial_segments": 14}) + "\n")
        self.node("ExtinguisherStation", "extinguisher", extinguisher, {"Mesh": 'NodePath("../Fittings/Extinguisher")'}, paths=("Ship", "Mesh"))
        self.tail.append('[node name="CabinFires" type="Node3D" parent="." node_paths=PackedStringArray("Ship", "Extinguisher")]\nscript = ExtResource("fires")\nShip = NodePath("..")\nExtinguisher = NodePath("../ExtinguisherStation")\n')

    def group(self, name, pos, rot=(0, 0, 0), parent="Fittings"):
        """An empty node for moving parts; returns its path."""
        self.fit.append(f'[node name="{name}" type="Node3D" parent="{parent}"]\nposition = {vec(pos)}\nrotation = {vec(rot)}\n')
        return f"{parent}/{name}"

    def write(self, models, spawn, moving={}):
        """models: {prefix: Model}; moving: {prefix: (Model in its own frame, [groups that carry a copy])}. Writes the .obj files and the scene; stops if exterior parts reach into the cabin."""
        data = json.load(open(self.json))
        bad = [b for p, m in models.items() if p == "ext_" for b in m.intruders(data["cabin"]["zones"])]
        if bad:
            raise SystemExit("exterior parts inside the walkable space:\n  " + "\n  ".join(bad))
        low = min(p[1] for m in models.values() for fs in m.faces.values() for pts, _ in fs for p in pts)
        assert low > -1.665, f"below the pad: {low}"     # the pad holds the ship frame 1.66 m above its deck
        folder = f"Assets/Models/{self.dir}"
        tris, ext = 0, []
        for prefix, model in models.items():
            tris += model.write(folder, prefix)
            for m in model.faces:
                rid = f"o_{prefix}{m}"
                ext.append(f'[ext_resource type="ArrayMesh" path="res://{folder}/{prefix}{m}.obj" id="{rid}"]\n')
                shadow = "" if prefix == "ext_" and m not in ("glass", "lamp", "plasma") else "cast_shadow = 0\n"
                self.fit.append(f'[node name="{prefix}{m}" type="MeshInstance3D" parent="Fittings"]\n{shadow}material_override = {self.material(m, True)}\nmesh = ExtResource("{rid}")\n')
        for prefix, (model, parents) in moving.items():
            tris += model.write(folder, prefix) * len(parents)
            for m in model.faces:
                ext.append(f'[ext_resource type="ArrayMesh" path="res://{folder}/{prefix}{m}.obj" id="o_{prefix}{m}"]\n')
                self.fit += [f'[node name="{prefix}{m}" type="MeshInstance3D" parent="{p}"]\nmaterial_override = {self.material(m, True)}\nmesh = ExtResource("o_{prefix}{m}")\n' for p in parents]
        if self.lamps:
            pack = lambda i: "PackedVector3Array(" + ", ".join(f"{v:.4g}" for l in self.lamps for v in l[i]) + ")"
            self.used.add("gauges")
            self.tail.append('[node name="BinGauges" type="Node3D" parent="." node_paths=PackedStringArray("Ship")]\nscript = ExtResource("gauges")\nShip = NodePath("..")\n'
                             f'At = {pack(0)}\nSize = {pack(1)}\nLevel = PackedFloat32Array({", ".join(f"{l[2]:.4g}" for l in self.lamps)})\nLit = {DISPLAY}\n')
        self.used |= {"ctrl", "interior"}
        scripts = "".join(f'[ext_resource type="Script" path="res://{SCRIPTS[s]}" id="{s}"]\n' for s in SCRIPTS if s in self.used)
        head = scripts + surfaces.ext_resources() + '[ext_resource type="Material" path="res://Assets/Materials/deck_plate.tres" id="m_deck"]\n' + "".join(ext)
        strip = ('[sub_resource type="StandardMaterial3D" id="strip_mat"]\nresource_local_to_scene = true\nalbedo_color = Color(0.9, 0.85, 0.7, 1)\nemission_enabled = true\n'
                 "emission = Color(1, 0.9, 0.75, 1)\nemission_energy_multiplier = 1.5\n")
        strip += '\n[sub_resource type="FontVariation" id="paint_font"]\nvariation_embolden = 0.9\nspacing_glyph = 5\n'
        root = (f'[node name="{self.name}" type="RigidBody3D"]\ncan_sleep = false\ngravity_scale = 0.0\ncenter_of_mass_mode = 1\nlinear_damp_mode = 1\nangular_damp_mode = 1\n'
                f'script = ExtResource("ctrl")\nDefinitionPath = "res://{self.json}"\n')
        hull = ('[node name="Hull" type="Node3D" parent="." node_paths=PackedStringArray("SpawnPoint")]\nscript = ExtResource("interior")\nSpawnPoint = NodePath("SpawnPoint")\n\n'
                f'[node name="SpawnPoint" type="Marker3D" parent="Hull"]\nposition = {vec(spawn)}\n')
        out = f"Scenes/Ships/{self.name}.tscn"
        with open(out, "w", encoding="utf-8") as f:
            f.write("\n".join([f"[gd_scene load_steps={head.count('[ext_resource') + len(self.subs) + 2} format=3]\n", head, strip, *self.subs, root, *self.shapes, hull, *self.hull,
                               '[node name="Fittings" type="Node3D" parent="."]\n', *self.fit, *self.tail]))
        heavy = sorted(((sum(len(p) - 2 for p, _ in fs), k + m) for k, mo in models.items() for m, fs in mo.faces.items()), reverse=True)
        print("  " + ", ".join(f"{m} {n}" for n, m in heavy[:9]))
        print(f"{out}: {len(self.hull)} hull boxes, {sum(len(m.faces) for m in models.values())} detail meshes, {tris} triangles, lowest point {low:.2f} m")


if __name__ == "__main__":   # self-check: solids face outward, clipping finds a face inside a zone
    m = Model()
    with m.mirrored():
        m.box("x", (1, 1, 1), (2, 3, 4), 0.1)
        m.drum("x", (5, 0, 0), (5, 0, 2), 1)
        m.tube("x", [(9, 0, 0), (9, 0, 2)], 0.5)
    for (lo, hi), mid in (((0, 26), (-1.5, 2, 2.5)), ((26, 26 + 24 * 5), (-5, 0, 1)), ((26 + 24 * 5, None), (-9, 0, 1))):
        for pts, nrm in m.faces["x"][lo:hi]:
            n = normal(tuple(pts))
            assert dot(n, sub(centroid(pts), mid)) > 0, (pts, mid)
            assert nrm is None or dot(n, nrm[0]) > 0.5, "smooth normals agree with the winding"
    assert m.intruders([{"id": "z", "min": (-1.8, 1.5, 0), "max": (-1.2, 2, 9)}])
    assert not m.intruders([{"id": "z", "min": (-1.8, 1.5, 2), "max": (-1.2, 2, 3)}])
    print("ok")
