#!/usr/bin/env python3
"""Averline Coachworks toolkit, shared by the brand's ship generators: curved panelled shells, furniture shapes, scene writer.

All visible geometry of one material goes into one .obj (few draw calls); the walkable shape is separate, invisible boxes under Hull.
Run it alone for the self-check: python3 Tools/averline_common.py ; with "walnut" it redraws the veneer texture.
"""
import math
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import surfaces  # noqa: E402

PI, TAU = math.pi, 2 * math.pi


# ------------------------------------------------------------------------------------------------------------- maths
def add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def subv(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def mul(a, s): return (a[0] * s, a[1] * s, a[2] * s)
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def length(a): return math.sqrt(dot(a, a))
def lerp(a, b, k): return a + (b - a) * k


def unit(a):
    n = length(a)
    return mul(a, 1 / n) if n > 1e-12 else (0.0, 1.0, 0.0)


def curve(*pts):
    """A smooth line through (x, y) points without overshoot (monotone cubic); flat beyond the ends."""
    xs, ys = [p[0] for p in pts], [p[1] for p in pts]
    d = [(ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]) for i in range(len(pts) - 1)]
    m = [d[0]] + [0 if a * b <= 0 else 2 * a * b / (a + b) for a, b in zip(d, d[1:])] + [d[-1]]

    def f(x):
        if x <= xs[0]:
            return ys[0]
        if x >= xs[-1]:
            return ys[-1]
        i = max(k for k in range(len(xs) - 1) if xs[k] <= x)
        h = xs[i + 1] - xs[i]
        t = (x - xs[i]) / h
        return ((1 + 2 * t) * (1 - t) ** 2 * ys[i] + t * (1 - t) ** 2 * h * m[i]
                + t * t * (3 - 2 * t) * ys[i + 1] + t * t * (t - 1) * h * m[i + 1])
    return f


def frame(pos=(0, 0, 0), rot=(0, 0, 0)):
    """A placement for solids: Godot's Euler order (Y, X, Z), radians."""
    (cx, sx), (cy, sy), (cz, sz) = ((math.cos(a), math.sin(a)) for a in rot)
    m = ((cy * cz + sy * sx * sz, -cy * sz + sy * sx * cz, sy * cx), (cx * sz, cx * cz, -sx),
         (-sy * cz + cy * sx * sz, sy * sz + cy * sx * cz, cy * cx))
    return lambda p, point=True: tuple(dot(r, p) + (pos[i] if point else 0) for i, r in enumerate(m))


class Body:
    """A tube-like shell along Z: each section is a rounded box (superellipse) with its own waist, crown and keel.
    t is the angle seen from aft: 0 starboard, pi/2 up, pi port."""

    def __init__(self, half_w, top, bottom, waist, n):
        self.half_w, self.top, self.bottom, self.waist = half_w, top, bottom, waist
        self.n = n if callable(n) else (lambda z: n)

    def at(self, z, t):
        c, s = math.cos(t), math.sin(t)
        w, y0, n = self.half_w(z), self.waist(z), self.n(z)
        h = self.top(z) - y0 if s >= 0 else y0 - self.bottom(z)
        r = (abs(c / w) ** n + abs(s / h) ** n) ** (-1 / n)
        return (r * c, y0 + r * s, z)

    def x_at(self, z, y):
        """Half width at height y."""
        y0, n = self.waist(z), self.n(z)
        h = self.top(z) - y0 if y >= y0 else y0 - self.bottom(z)
        return self.half_w(z) * max(0.0, 1 - abs((y - y0) / h) ** n) ** (1 / n)

    def t_at(self, z, y, side=1):
        """The angle where the shell passes height y (side 1 starboard, -1 port)."""
        return math.atan2(y - self.waist(z), side * self.x_at(z, y)) % TAU

    def t_line(self, height, side=1):
        h = height if callable(height) else (lambda z: height)
        return lambda z: self.t_at(z, h(z), side)

    def side(self, z, y, side):
        return (side * self.x_at(z, y), y, z)

    def contains(self, p, margin=0.0):
        y0 = self.waist(p[2])
        h = (self.top(p[2]) - y0 if p[1] >= y0 else y0 - self.bottom(p[2])) - margin
        w = self.half_w(p[2]) - margin
        n = self.n(p[2])
        return h > 0 and w > 0 and abs(p[0] / w) ** n + abs((p[1] - y0) / h) ** n < 1


# ------------------------------------------------------------------------------------------------------------- shapes
class Meshes:
    """Collects faces by group and material; every face carries its own vertex normals."""

    def __init__(self):
        self.faces = {}
        self.group = "exterior"

    def face(self, mat, pts, nrms=None):
        if nrms is None:
            n = (0.0, 0.0, 0.0)
            for p, q in zip(pts, pts[1:] + pts[:1]):
                n = add(n, cross(p, q))
            n = add(n, (0, 0, 0))
            if length(n) < 1e-10:
                return
            nrms = [unit(n)] * len(pts)
        self.faces.setdefault((self.group, mat), []).append((pts, nrms))

    def grid(self, mat, pts, flip=False, wrap=False):
        """A smooth sheet over pts[i][j]; its front is di x dj (flip: the back). wrap closes j."""
        ni, nj = len(pts), len(pts[0])
        nr = [[None] * nj for _ in range(ni)]
        for i in range(ni):
            for j in range(nj):
                a = subv(pts[min(i + 1, ni - 1)][j], pts[max(i - 1, 0)][j])
                b = (subv(pts[i][(j + 1) % nj], pts[i][(j - 1) % nj]) if wrap
                     else subv(pts[i][min(j + 1, nj - 1)], pts[i][max(j - 1, 0)]))
                n = cross(a, b)
                if length(n) < 1e-9:   # a pole: take the neighbour ring's middle
                    k = 1 if i == 0 else ni - 2
                    c = mul(tuple(sum(p[q] for p in pts[k]) for q in range(3)), 1 / nj)
                    n = subv(pts[i][j], c)
                nr[i][j] = mul(unit(n), -1 if flip and length(cross(a, b)) >= 1e-9 else 1)
        for i in range(ni - 1):
            for j in range(nj if wrap else nj - 1):
                k = (j + 1) % nj
                q = [(i, j), (i + 1, j), (i + 1, k), (i, k)]
                if flip:
                    q.reverse()
                self.face(mat, [pts[a][b] for a, b in q], [nr[a][b] for a, b in q])

    def panel(self, mat, P, a0, a1, b0, b1, na, nb, gap=0.004, depth=0.012, lift=0.0, out=1):
        """A fitted panel on the surface P(a, b): inset by gap on every side, with edges depth deep, so joints are real
        grooves. b0/b1 may be functions of a. out=-1 faces the other way (a lining seen from inside)."""
        f0, f1 = (b if callable(b) else (lambda _, v=b: v) for b in (b0, b1))

        def normal(a, b):
            e = 1e-3
            return unit(cross(subv(P(a, b + e), P(a, b - e)), subv(P(a + e, b), P(a - e, b))))
        am, bm = (a0 + a1) / 2, (f0((a0 + a1) / 2) + f1((a0 + a1) / 2)) / 2
        ga = gap / max(1e-6, length(subv(P(am + 1e-3, bm), P(am - 1e-3, bm))) / 2e-3)
        rows, nrm = [], []
        for i in range(na + 1):
            a = lerp(a0 + ga, a1 - ga, i / na)
            lo, hi = f0(a), f1(a)
            gb = gap / max(1e-6, length(subv(P(a, (lo + hi) / 2 + 1e-3), P(a, (lo + hi) / 2 - 1e-3))) / 2e-3)
            row, nr = [], []
            for j in range(nb + 1):
                b = lerp(lo + gb, hi - gb, j / nb)
                n = mul(normal(a, b), out)
                row.append(add(P(a, b), mul(n, lift)))
                nr.append(n)
            rows.append(row)
            nrm.append(nr)
        order = (lambda q: q) if out > 0 else (lambda q: q[::-1])
        for i in range(na):
            for j in range(nb):
                q = order([(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)])
                self.face(mat, [rows[x][y] for x, y in q], [nrm[x][y] for x, y in q])
        if depth:
            rim = ([(0, j) for j in range(nb + 1)] + [(i, nb) for i in range(1, na + 1)]
                   + [(na, j) for j in range(nb - 1, -1, -1)] + [(i, 0) for i in range(na - 1, 0, -1)])
            low = {k: add(rows[k[0]][k[1]], mul(nrm[k[0]][k[1]], -depth)) for k in rim}
            for p, q in zip(rim, rim[1:] + rim[:1]):
                self.face(mat, order([rows[q[0]][q[1]], rows[p[0]][p[1]], low[p], low[q]]))

    def box(self, mat, lo, hi, b=0.006, f=None):
        """A box between two corners with rounded-off edges; f places it (corners are then in f's frame)."""
        lo, hi = [min(p) for p in zip(lo, hi)], [max(p) for p in zip(lo, hi)]
        c = [(p + q) / 2 for p, q in zip(lo, hi)]
        h = [(q - p) / 2 for p, q in zip(lo, hi)]
        b = min(b, min(h) * 0.45)
        put = f or (lambda p, point=True: p)

        def emit(pts):
            n = (0.0, 0.0, 0.0)
            for p, q in zip(pts, pts[1:] + pts[:1]):
                n = add(n, cross(subv(p, c), subv(q, c)))
            if dot(n, subv(pts[0], c)) < 0:
                pts = pts[::-1]
            self.face(mat, [put(p) for p in pts])
        for ax in range(3):
            u, v = (ax + 1) % 3, (ax + 2) % 3
            for s in (-1, 1):
                def pt(su, sv, inset_u=b, inset_v=b, x=h[ax]):
                    p = [0, 0, 0]
                    p[ax], p[u], p[v] = c[ax] + s * x, c[u] + su * (h[u] - inset_u), c[v] + sv * (h[v] - inset_v)
                    return tuple(p)
                emit([pt(-1, -1), pt(1, -1), pt(1, 1), pt(-1, 1)])
                if b > 1e-5:
                    for su in (-1, 1):   # edges between the ax and u faces, each once
                        emit([pt(su, -1), pt(su, 1), pt(su, 1, 0, b, h[ax] - b), pt(su, -1, 0, b, h[ax] - b)])
        if b > 1e-5:
            for sx in (-1, 1):
                for sy in (-1, 1):
                    for sz in (-1, 1):
                        k = (sx, sy, sz)
                        emit([tuple(c[i] + k[i] * (h[i] - (0 if i == a else b)) for i in range(3)) for a in range(3)])

    def pillow(self, mat, centre, size, n=3.2, f=None, seg=(9, 18)):
        """A soft block (superellipsoid): cushions, seat pads, fairings."""
        g = frame(centre)
        rows = []
        for i in range(seg[0] + 1):
            v = -math.pi / 2 + math.pi * i / seg[0]
            row = []
            for j in range(seg[1]):
                u = TAU * j / seg[1]
                d = (math.cos(v) * math.cos(u), math.sin(v), math.cos(v) * math.sin(u))
                r = sum(abs(q) ** n for q in d) ** (-1 / n)
                p = g(tuple(q * r * s / 2 for q, s in zip(d, size)))
                row.append(f(p) if f else p)
            rows.append(row)
        self.grid(mat, rows, wrap=True)

    def tube(self, mat, pts, r, seg=8, caps=True):
        """A round bar through points; r a radius or one per point."""
        rs = r if isinstance(r, (list, tuple)) else [r] * len(pts)
        rows, up = [], None
        for i, p in enumerate(pts):
            d = unit(subv(pts[min(i + 1, len(pts) - 1)], pts[max(i - 1, 0)]))
            ref = up or ((0, 1, 0) if abs(d[1]) < 0.9 else (1, 0, 0))
            x = unit(cross(ref, d))
            up = cross(d, x)
            rows.append([add(p, add(mul(x, rs[i] * math.cos(TAU * k / seg)), mul(up, rs[i] * math.sin(TAU * k / seg)))) for k in range(seg)])
        self.grid(mat, rows, flip=True, wrap=True)
        if caps:
            self.face(mat, rows[0][::-1])
            self.face(mat, rows[-1])

    def lathe(self, mat, centre, profile, axis="z", seg=32, squash=1.0):
        """Revolves [(along, radius), ...] about an axis, one crisp band per step; run along + for an outside, - for an inside."""
        def pt(a, r, k):
            c, s = r * math.cos(TAU * k / seg), r * math.sin(TAU * k / seg) * squash
            return add(centre, {"z": (c, s, a), "y": (s, a, c), "x": (a, c, s)}[axis])
        for (a0, r0), (a1, r1) in zip(profile, profile[1:]):
            da, dr = a1 - a0, r1 - r0
            size = math.hypot(da, dr)
            if size < 1e-9:
                continue

            def nr(k):
                c, s = math.cos(TAU * k / seg) * da / size, math.sin(TAU * k / seg) * da / size
                e = -dr / size
                return {"z": (c, s, e), "y": (s, e, c), "x": (e, c, s)}[axis]
            for k in range(seg):
                pts = [pt(a0, r0, k), pt(a0, r0, k + 1), pt(a1, r1, k + 1), pt(a1, r1, k)]
                ns = [nr(k), nr(k + 1), nr(k + 1), nr(k)]
                if r0 < 1e-6:
                    pts, ns = pts[1:], ns[1:]
                elif r1 < 1e-6:
                    pts, ns = pts[:3], ns[:3]
                self.face(mat, pts, ns)

    def rim(self, mat, S, a0, a1, b0, b1, n=6.0, lift=0.006, inner=None, back=None, seg=64, gap=0.0, out=1):
        """The surround of a rounded opening in a rectangle of the surface S(a, b): a flat ring from the rectangle to the
        rounded edge, then (back: a function of the edge point) a reveal going in from that edge."""
        ca, cb, ha, hb = (a0 + a1) / 2, (b0 + b1) / 2, (a1 - a0) / 2 - gap, (b1 - b0) / 2 - gap
        ia, ib = (ha, hb) if inner is None else (ha - inner, hb - inner)
        rect, edge = [], []
        def turn(k):       # sample the rounded edge evenly through its corners
            c, s = math.cos(TAU * k / seg), math.sin(TAU * k / seg)
            return math.atan2(ib * math.copysign(abs(s) ** (2 / n), s), ia * math.copysign(abs(c) ** (2 / n), c)) % TAU
        angles = sorted([turn(k) for k in range(seg)] + [math.atan2(j * hb, i * ha) % TAU for i in (-1, 1) for j in (-1, 1)])
        for t in angles:
            c, s = math.cos(t), math.sin(t)
            k = 1 / max(abs(c) / ha, abs(s) / hb)
            r = (abs(c / ia) ** n + abs(s / ib) ** n) ** (-1 / n)
            rect.append((ca + c * k, cb + s * k))
            edge.append((ca + c * r, cb + s * r))

        def lifted(a, b):
            e = 1e-3
            nrm = mul(unit(cross(subv(S(a, b + e), S(a, b - e)), subv(S(a + e, b), S(a - e, b)))), out)
            return add(S(a, b), mul(nrm, lift)), nrm
        A, B = [lifted(*p) for p in rect], [lifted(*p) for p in edge]
        for i in range(len(A)):
            j = (i + 1) % len(A)
            pts, ns = [A[i][0], B[i][0], B[j][0], A[j][0]], [A[i][1], B[i][1], B[j][1], A[j][1]]
            flat = cross(subv(pts[1], pts[0]), subv(pts[2], pts[0]))
            if dot(flat, ns[0]) < 0:
                pts, ns = pts[::-1], ns[::-1]
            self.face(mat, pts, ns)
            if back:
                p, q = B[i][0], B[j][0]
                quad = [p, q, back(q), back(p)]
                mid = mul(add(p, q), 0.5)
                n0 = cross(subv(quad[1], quad[0]), subv(quad[2], quad[0]))
                if dot(n0, subv(S(ca, cb), mid)) < 0:
                    quad.reverse()
                self.face(mat, quad)
        return edge

    # ---- output
    def triangles(self):
        return sum(len(p) - 2 for fs in self.faces.values() for p, _ in fs)

    def write(self, folder):
        """One .obj per group and material; returns [(group, material, path)]."""
        os.makedirs(folder, exist_ok=True)
        made = []
        for (group, mat), fs in sorted(self.faces.items()):
            path = f"{folder}/{group}_{mat}.obj"
            vs, ns, out = {}, {}, []
            for pts, nrms in fs:
                out.append("f " + " ".join(f"{vs.setdefault('{:.4f} {:.4f} {:.4f}'.format(*p), len(vs) + 1)}//"
                                           f"{ns.setdefault('{:.3f} {:.3f} {:.3f}'.format(*n), len(ns) + 1)}" for p, n in zip(pts, nrms)))
            with open(path, "w") as f:
                f.write("\n".join([f"v {v}" for v in vs] + [f"vn {n}" for n in ns] + out) + "\n")
            made.append((group, mat, path))
        for old in os.listdir(folder):
            if old.endswith(".obj") and f"{folder}/{old}" not in [m[2] for m in made]:
                os.remove(f"{folder}/{old}")
                if os.path.exists(f"{folder}/{old}.import"):
                    os.remove(f"{folder}/{old}.import")
        return made


# ------------------------------------------------------------------------------------------------------- house materials
def std(rgb, metallic=0.0, rough=0.5, emit=None, energy=1.0, alpha=None, tex=None, tile=0.5, color_map=False, depth=0.6, **more):
    p = {"albedo_color": "Color({}, {}, {}, {})".format(*rgb, 1 if alpha is None else alpha), "metallic": metallic, "roughness": rough}
    if alpha is not None:
        p |= {"transparency": 1}
    if emit:
        p |= {"emission_enabled": "true", "emission": "Color({}, {}, {}, 1)".format(*emit), "emission_energy_multiplier": energy}
    if tex:
        p |= {"uv1_triplanar": "true", "uv1_scale": "Vector3({0}, {0}, {0})".format(round(1 / tile, 3))}
        if color_map:
            p["albedo_texture"] = f'ExtResource("{tex}_c")'
        else:
            p |= {"normal_enabled": "true", "normal_scale": depth, "normal_texture": f'ExtResource("{tex}_n")'}
    return ("StandardMaterial3D", p | more)


def paint(rgb, **kw):
    return ("ShaderMaterial", surfaces.params(rgb, free_form=True, bevel=0.0, **kw))


TEXTURES = {"leather_n": "Textures/Leather026/Leather026_NormalGL.jpg", "fabric_n": "Textures/Fabric030/Fabric030_NormalGL.jpg",
            "walnut_c": "Textures/AverlineWalnut/AverlineWalnut_Color.png",
            "logo": "Branding/Manufacturers/averline/logo.png", "wordmark": "Branding/Manufacturers/averline/wordmark.png"}
PALETTE = {
    # outside: pearl over night teal, parted by one line of copper
    "pearl": paint((0.74, 0.715, 0.655), metallic=0.05, rough=0.27, wear=0.04, grime=0.14),
    "teal": paint((0.018, 0.085, 0.10), metallic=0.35, rough=0.24, wear=0.06, grime=0.16),
    "copper": std((0.788, 0.482, 0.31), 0.82, 0.30),
    "gunmetal": paint((0.09, 0.095, 0.10), metallic=0.6, rough=0.42, wear=0.2, grime=0.3),
    "void": std((0.012, 0.012, 0.014), 0.0, 0.9),
    "steel": paint((0.42, 0.42, 0.42), metallic=0.85, rough=0.35, wear=0.2, grime=0.3),
    "bell": paint((0.20, 0.165, 0.15), metallic=0.9, rough=0.36, wear=0.1, grime=0.5),
    "radiator": paint((0.085, 0.06, 0.05), metallic=0.5, rough=0.4, wear=0.1, grime=0.2),
    "glow": std((0.05, 0.05, 0.05), 0, 0.4, (0.45, 0.75, 1), 6.0),
    "glass": std((0.62, 0.78, 0.80), 0.35, 0.03, alpha=0.10),
    "lens": std((0.02, 0.03, 0.04), 0.4, 0.06),
    "white_light": std((0.9, 0.9, 0.9), 0, 0.5, (1, 0.95, 0.86), 2.5),
    "red_light": std((0.8, 0.1, 0.1), 0, 0.5, (1, 0.12, 0.08), 3.0),
    "green_light": std((0.1, 0.8, 0.3), 0, 0.5, (0.2, 1, 0.4), 3.0),
    # inside: cream hide, walnut, wool, brushed copper
    "cream": std((0.78, 0.72, 0.62), 0, 0.55, tex="leather", tile=0.45),
    "tan": std((0.36, 0.195, 0.115), 0, 0.48, tex="leather", tile=0.45),
    "linen": std((0.70, 0.66, 0.58), 0, 0.9, tex="fabric", tile=0.3),
    "wool": std((0.045, 0.125, 0.135), 0, 0.95, tex="fabric", tile=0.22),
    "carpet": std((0.36, 0.33, 0.29), 0, 1.0, tex="fabric", tile=0.12, depth=1.0),
    "walnut": std((1, 1, 1), 0, 0.32, tex="walnut", tile=1.1, color_map=True),
    "stone": std((0.60, 0.58, 0.54), 0, 0.22),
    "white": std((0.72, 0.71, 0.68), 0, 0.42),
    "black": std((0.022, 0.024, 0.027), 0.1, 0.38),
    "rubber": std((0.03, 0.03, 0.032), 0, 0.85),
    "teal_light": std((0.05, 0.2, 0.22), 0, 0.5, (0.25, 0.8, 0.85), 1.2),
    "leaf": std((0.10, 0.22, 0.07), 0, 0.7),
    "array": paint((0.95, 0.62, 0.34), metallic=0.5, rough=0.45, tile="solar", wear=0.05, grime=0.1),
    "red": std((0.62, 0.045, 0.035), 0.1, 0.4),
    "amber": std((0.7, 0.45, 0.2), 0, 0.5, (1, 0.62, 0.28), 1.6),
    "screen": std((0.01, 0.02, 0.03), 0.1, 0.15, (0.12, 0.34, 0.42), 0.35),
}
STRIP = std((0.9, 0.85, 0.7), 0, 0.5, (1, 0.86, 0.68), 1.6)


def draw_walnut(path="Assets/Textures/AverlineWalnut/AverlineWalnut_Color.png"):
    """Our own tileable veneer (grain along U): warped annual rings, pores, slow colour drift."""
    import numpy as np
    from PIL import Image
    n, rng = 1024, np.random.default_rng(7)
    v, u = np.mgrid[0:n, 0:n] / n

    def noise(fu, fv, count):
        out = np.zeros((n, n))
        for _ in range(count):
            a, b = rng.integers(-fu, fu + 1), rng.integers(1, fv + 1)
            out += np.sin(TAU * (a * u + b * v) + rng.uniform(0, TAU)) / count ** 0.5
        return out
    warp = noise(1, 2, 10) * 0.010
    ring = 0.5 + 0.5 * np.sin(TAU * (17 * (v + warp) + 0.35 * noise(1, 9, 8)))
    fine = 0.5 + 0.5 * np.sin(TAU * (67 * (v + warp) + noise(2, 9, 8)))
    dots = np.fft.fft2(rng.normal(size=(n, n)))
    ky, kx = np.meshgrid(np.fft.fftfreq(n) * n, np.fft.fftfreq(n) * n, indexing="ij")
    pores = np.real(np.fft.ifft2(dots * np.exp(-(kx / 14) ** 2 - (ky / 260) ** 2)))
    pores = np.clip(pores / pores.std() - 1.1, 0, 2) / 2
    tone = np.clip(0.46 + 0.16 * ring ** 2 + 0.10 * fine + 0.09 * noise(1, 4, 6) - 0.45 * pores, 0, 1)[..., None]
    rgb = np.array([52, 34, 23]) * (1 - tone) + np.array([134, 92, 62]) * tone
    os.makedirs(os.path.dirname(path), exist_ok=True)
    Image.fromarray(rgb.astype("uint8")).save(path)


# ------------------------------------------------------------------------------------------------------------ the scene
SCRIPTS = {
    "ctrl": "Gameplay/Ships/ShipController.cs", "interior": "Gameplay/Ships/ShipInterior.cs", "seat": "Gameplay/Interaction/PilotSeat.cs",
    "mfd": "Presentation/Cockpit/CockpitMfd.cs", "repair": "Gameplay/Interaction/RepairPanel.cs", "breaches": "Gameplay/Ships/CabinBreaches.cs",
    "light": "Presentation/Cockpit/CabinLighting.cs", "airlock": "Gameplay/Interaction/Airlock.cs", "door": "Gameplay/Interaction/Door.cs",
    "extinguisher": "Gameplay/Interaction/ExtinguisherStation.cs", "fires": "Gameplay/Ships/CabinFires.cs",
    "airlock_panel": "Gameplay/Interaction/AirlockPanel.cs", "fleet": "Gameplay/Interaction/FleetConsole.cs", "cargo": "Gameplay/Interaction/CargoAccess.cs",
}


def vec(v):
    return "Vector{}({})".format(len(v), ", ".join(f"{c:.4g}" for c in v))


class Scene:
    def __init__(self, name, ship_id):
        self.name, self.ship_id = name, ship_id
        self.subs, self.nodes, self.colliders = [], [], []
        self.sizes = {}

    def sub(self, kind, props):
        key = (kind, tuple(props.items()))
        if key not in self.sizes:
            self.sizes[key] = f"s{len(self.sizes)}"
            self.subs.append(f'[sub_resource type="{kind}" id="{self.sizes[key]}"]\n' + "\n".join(f"{k} = {v}" for k, v in props.items()) + "\n")
        return self.sizes[key]

    def node(self, name, kind, parent=".", script=None, paths=(), **props):
        """A node; paths names the properties that hold node paths (Ship defaults to the root)."""
        head = f'[node name="{name}" type="{kind}" parent="{parent}"'
        if paths:
            head += " node_paths=PackedStringArray({})".format(", ".join(f'"{p}"' for p in paths))
        lines = [head + "]"]
        if script:
            lines.append(f'script = ExtResource("x_{script}")')
        if "Ship" in paths:
            props.setdefault("Ship", 'NodePath("..")')
        for k, v in props.items():
            lines.append(f"{k} = {vec(v) if isinstance(v, tuple) else str(v).lower() if isinstance(v, bool) else v}")
        self.nodes.append("\n".join(lines) + "\n")

    def solid(self, name, lo, hi):
        """An invisible walking collider: ShipInterior builds one from every MeshInstance3D under Hull."""
        lo, hi = [min(p) for p in zip(lo, hi)], [max(p) for p in zip(lo, hi)]
        n = sum(c[0].rstrip("0123456789") == name for c in self.colliders)
        self.colliders.append((name + (str(n + 1) if n else ""), lo, hi))

    def hull_shape(self, name, lo, hi):
        """Part of the ship's collision with the outside world."""
        s = self.sub("BoxShape3D", {"size": vec(tuple(b - a for a, b in zip(lo, hi)))})
        self.node(name, "CollisionShape3D", position=tuple((a + b) / 2 for a, b in zip(lo, hi)), shape=f'SubResource("{s}")')

    def label(self, name, text, pos, rot, size, color="Color(0.75, 0.42, 0.26, 1)", px=64):
        """Painted lettering, size = letter height in metres."""
        self.node(name, "Label3D", "Fittings", position=pos, rotation=rot, pixel_size=round(size / px, 6), text=f'"{text}"', font_size=px,
                  outline_size=0, modulate=color, shaded=True, double_sided=False, texture_filter=5)

    def light(self, name, pos, reach, energy):
        self.node(name, "OmniLight3D", ".", "light", ("Ship",), position=pos, light_color="Color(1, 0.88, 0.74, 1)", light_energy=energy,
                  light_specular=0.35, omni_range=reach, Strips='SubResource("strip_mat")')

    def lamp(self, name, pos, reach, energy):
        """A small fixed lamp (reading light, floor glow), not tied to the alert lighting."""
        self.node(name, "OmniLight3D", "Fittings", position=pos, light_color="Color(1, 0.74, 0.48, 1)", light_energy=energy, light_specular=0.2, omni_range=reach)

    def door(self, name, pos, size, slide, rot=(0.0, 0.0, 0.0), pressure=None, mat="walnut"):
        extra = {"PressureDoorId": f'"{pressure}"'} if pressure else {}
        self.node(name, "Node3D", ".", "door", ("Grid", "Ship") if pressure else ("Grid",), position=pos, rotation=rot, Grid='NodePath("../Hull")',
                  Size=size, SlideAxis=slide, PanelMaterial=f'SubResource("m_{mat}")', **extra)

    def hatch(self, centre, size, airlock):
        """The port outer hatch: its panel is pearl, like the hull round it."""
        x, y, z = centre
        self.node("Airlock", "Node3D", ".", "airlock", ("Ship",), position=(x + 0.13, y + 0.1, z + size[0] / 2 + 0.06), OuterOffset=(x - 1.67, y - 0.05, z),
                  InnerStandPoint=(x + 0.73, y - size[1] / 2, z), AirlockId=f'"{airlock}"', Prompt='"Open the outer hatch"', OpeningCenter=centre,
                  OpeningNormal=(-1.0, 0.0, 0.0), OpeningSize=size, PanelMaterial='SubResource("m_pearl")')

    def access(self, name, pos, rot, title, slots):
        self.node(name, "Node3D", ".", "repair", ("Ship",), position=pos, rotation=rot, Title=f'"{title}"',
                  Slots="PackedStringArray({})".format(", ".join(f'"{q}"' for q in slots)))

    def extinguisher(self, pos):
        """The bottle is its own mesh: the crew take it off the wall."""
        red = self.sub("StandardMaterial3D", {"albedo_color": "Color(0.62, 0.045, 0.035, 1)", "roughness": 0.4})
        can = self.sub("CylinderMesh", {"material": f'SubResource("{red}")', "top_radius": 0.055, "bottom_radius": 0.06, "height": 0.42, "radial_segments": 20})
        self.node("Extinguisher", "MeshInstance3D", "Fittings", position=pos, mesh=f'SubResource("{can}")')
        self.node("ExtinguisherStation", "Node3D", ".", "extinguisher", ("Ship", "Mesh"), position=pos, Mesh='NodePath("../Fittings/Extinguisher")')

    def probe(self, name, lo, hi):
        self.node(name, "ReflectionProbe", ".", position=tuple((a + b) / 2 for a, b in zip(lo, hi)),
                  size=tuple(b - a for a, b in zip(lo, hi)), interior=True, box_projection=True, ambient_mode=2,
                  ambient_color="Color(1, 0.86, 0.7, 1)", ambient_color_energy=0.16)

    def write(self, path, meshes, folder, spawn):
        made = meshes.write(folder)
        used = {m for _, m, _ in made} | set(re.findall(r'SubResource\("m_(\w+)"\)', "".join(self.nodes)))
        body = [f'[node name="{self.name}" type="RigidBody3D"]\ncan_sleep = false\ngravity_scale = 0.0\ncenter_of_mass_mode = 1\n'
                f'linear_damp_mode = 1\nangular_damp_mode = 1\nscript = ExtResource("x_ctrl")\nDefinitionPath = "res://Data/Ships/{self.ship_id}.json"\n',
                '[node name="Hull" type="Node3D" parent="." node_paths=PackedStringArray("SpawnPoint")]\nscript = ExtResource("x_interior")\nSpawnPoint = NodePath("SpawnPoint")\n',
                '[node name="Interior" type="Node3D" parent="Hull"]\n',
                f'[node name="SpawnPoint" type="Marker3D" parent="Hull"]\nposition = {vec(spawn)}\n']
        own, self.nodes = self.nodes, []
        for name, lo, hi in self.colliders:
            m = self.sub("BoxMesh", {"size": vec(tuple(b - a for a, b in zip(lo, hi)))})
            self.node(name, "MeshInstance3D", "Hull/Interior", visible=False, position=tuple((a + b) / 2 for a, b in zip(lo, hi)), mesh=f'SubResource("{m}")')
        self.nodes.append('[node name="Fittings" type="Node3D" parent="."]\n')
        for group, mat, obj in made:
            extra = {"cast_shadow": 0} if mat == "glass" else {}
            self.node(f"{group}_{mat}".title().replace("_", ""), "MeshInstance3D", "Fittings", mesh=f'ExtResource("o_{group}_{mat}")',
                      surface_material_override__0=f'SubResource("m_{mat}")', **extra)
        nodes = [n.replace("surface_material_override__0", "surface_material_override/0") for n in self.nodes] + own
        ext = "".join(f'[ext_resource type="Script" path="res://{p}" id="x_{k}"]\n' for k, p in SCRIPTS.items())
        ext += surfaces.ext_resources()
        ext += "".join(f'[ext_resource type="Texture2D" path="res://Assets/{p}" id="{k}"]\n' for k, p in TEXTURES.items())
        ext += "".join(f'[ext_resource type="ArrayMesh" path="res://{p}" id="o_{g}_{m}"]\n' for g, m, p in made)

        def material(sid, spec):
            return f'[sub_resource type="{spec[0]}" id="{sid}"]\n' + "\n".join(f"{k} = {v}" for k, v in spec[1].items()) + "\n"
        # The strips are local to the scene: each ship has its own alarm light
        mats = [material("strip_mat", (STRIP[0], {"resource_local_to_scene": "true"} | STRIP[1]))] + [material(f"m_{m}", STRIP if m == "strip" else PALETTE[m]) for m in sorted(used) if m != "strip"]
        text = "\n".join(mats + self.subs + body + nodes).replace('SubResource("m_strip")', 'SubResource("strip_mat")')
        for kind in ("Sub", "Ext"):   # the engine only says "failed loading": name a dangling reference here
            missing = set(re.findall(kind + r'Resource\("([^"]+)"\)', text)) - set(re.findall(r'id="([^"]+)"', ext + text))
            assert not missing, f"undefined {kind}Resource: {missing}"
        with open(path, "w") as f:
            f.write(f"[gd_scene load_steps={ext.count('[ext_') + text.count('[sub_') + 1} format=3]\n\n{ext}\n{text}")
        print(f"{path}: {len(made)} meshes, {meshes.triangles()} triangles, {len(self.colliders)} colliders")


class Coach:
    """One Averline hull and how the house builds it: panelled shell, brightwork, hoop, linings, joinery, livery.
    windows = {side: [(z0, z1), ...]} at the common heights WY; door = the port hatch cut-out (z0, z1, y0, y1)."""

    def __init__(self, M, S, hull, liner, sheer, arc, nose, tail, canopy, windows, wy, door, floor=-0.5):
        self.M, self.S, self.HULL, self.LINER, self.SHEER, self.ARC = M, S, hull, liner, sheer, arc
        self.NOSE, self.TAIL, self.CANOPY, self.windows, self.WY, self.door, self.FLOOR = nose, tail, canopy, windows, wy, door, floor

    # ---- the shell
    def low(self, z):
        """Sheer line, starboard, as an angle just below 0."""
        return self.HULL.t_at(z, self.SHEER(z), 1) - TAU

    def low_port(self, z):
        return self.HULL.t_at(z, self.SHEER(z), -1)

    def at_y(self, y, side, body=None):
        line = (body or self.HULL).t_line(y, side)
        return lambda z: line(z) if line(z) < PI * 1.5 or side < 0 else line(z) - TAU

    def skin(self, mat, z0, z1, t0, t1, nz=None, nt=6):
        """A hull panel with its dark backing behind the joints."""
        nz = nz or max(2, round((z1 - z0) / 0.28))
        self.M.panel(mat, self.HULL.at, z0, z1, t0, t1, nz, nt, depth=0.03)
        self.M.panel("void", self.HULL.at, z0, z1, t0, t1, nz, nt, gap=0, depth=0, lift=-0.027)

    def shell(self, Z, aft):
        """Panels between the stations Z; forward of aft they are cut in rows around the windows and the hatch."""
        for a, b in zip(Z, Z[1:]):
            for side in (1, -1):
                def pair(lo, hi):   # panels are laid out on the starboard side and mirrored
                    return (lo, hi) if side > 0 else (hi, lo)
                sheer = self.low if side > 0 else self.low_port
                arc = (lambda z: PI / 2 - self.ARC(z)) if side > 0 else (lambda z: PI / 2 + self.ARC(z))
                if a >= self.CANOPY[1] and b <= aft:
                    y1, y2 = self.at_y(self.WY[0], side), self.at_y(self.WY[1], side)
                    if side < 0 and a == self.door[0]:
                        self.skin("pearl", a, b, self.at_y(self.door[2], side), sheer, nt=1)
                        self.skin("pearl", a, b, arc, self.at_y(self.door[3], side), nt=5)
                    else:
                        self.skin("pearl", a, b, *pair(sheer, y1), nt=6)
                        if (a, b) in self.windows[side]:
                            self.M.panel("glass", self.HULL.at, a + 0.05, b - 0.05, *pair(y1, y2), 8, 4, gap=0.03, depth=0.0, lift=-0.02)
                        else:
                            self.skin("pearl", a, b, *pair(y1, y2), nt=4)
                        self.skin("pearl", a, b, *pair(y2, arc), nt=6)
                else:
                    self.skin("pearl", a, b, *pair(sheer, arc), nt=10)
                # the lower body, night teal
                keel = -PI / 2 + 0.62 if side > 0 else 1.5 * PI - 0.62
                self.skin("teal", a, b, *pair(keel, sheer), nt=7)
            self.skin("teal", a, b, 1.5 * PI - 0.62, 1.5 * PI + 0.62, nt=8)
            if a >= self.CANOPY[1]:
                self.skin("teal", a, b, lambda z: PI / 2 - self.ARC(z), lambda z: PI / 2 + self.ARC(z), nt=6)
        self.skin("teal", self.NOSE, self.CANOPY[0], lambda z: PI / 2 - self.ARC(z), lambda z: PI / 2 + self.ARC(z), nt=6)

    def canopy(self, split):
        """Two great panes and their hoop frames."""
        for a, b in ((self.CANOPY[0], split), (split, self.CANOPY[1])):
            self.M.panel("glass", self.HULL.at, a, b, lambda z: PI / 2 - self.ARC(z), lambda z: PI / 2 + self.ARC(z), 16, 22, gap=0.02, depth=0.0)
        for z, w in ((self.CANOPY[0], 0.05), (split, 0.035), (self.CANOPY[1] - 0.02, 0.07)):
            self.M.panel("gunmetal", self.HULL.at, z - w, z + w, lambda q: PI / 2 - self.ARC(q) - 0.02, lambda q: PI / 2 + self.ARC(q) + 0.02, 2, 26, gap=0, depth=0.05, lift=0.008)

    def brightwork(self):
        """Copper along the sheer line and the edge of the dark arc, nose to tail."""
        for side in (1, -1):
            line = self.low if side > 0 else self.low_port
            self.M.panel("copper", self.HULL.at, self.NOSE, self.TAIL, lambda z: line(z) - 0.022 / self.HULL.half_w(z), lambda z: line(z) + 0.022 / self.HULL.half_w(z), 90, 1, gap=0, depth=0.015, lift=0.009)
            edge = lambda z: PI / 2 - side * self.ARC(z)
            self.M.panel("copper", self.HULL.at, self.NOSE, self.TAIL, lambda z: edge(z) - 0.012 / self.HULL.half_w(z), lambda z: edge(z) + 0.012 / self.HULL.half_w(z), 90, 1, gap=0, depth=0.012, lift=0.010)
            self.M.panel("gunmetal", self.HULL.at, *self.CANOPY, lambda z: edge(z) - side * 0.012 - 0.034 / self.HULL.half_w(z), lambda z: edge(z) - side * 0.012 + 0.034 / self.HULL.half_w(z), 40, 2, gap=0, depth=0.03, lift=0.005)

    def headlamps(self, z0, z1, y=0.0):
        for side in (1, -1):
            self.M.panel("lens", self.HULL.at, z0, z1, *sorted((self.at_y(y - 0.03, side)((z0 + z1) / 2 + 0.035), self.at_y(y + 0.09, side)((z0 + z1) / 2 + 0.035))), 10, 2, gap=0.0, depth=0.01, lift=0.008)
            self.M.panel("white_light", self.HULL.at, z0 + 0.07, z1 - 0.10, *sorted((self.at_y(y + 0.02, side)((z0 + z1) / 2 + 0.035), self.at_y(y + 0.045, side)((z0 + z1) / 2 + 0.035))), 10, 1, gap=0.0, depth=0.0, lift=0.012)

    def grille(self, z0, count, y0, y1):
        """Louvres in the flanks."""
        for side in (1, -1):
            for k in range(count):
                z = z0 + 0.17 * k
                self.M.panel("gunmetal", self.HULL.at, z, z + 0.09, *sorted((self.at_y(y0, side)(z), self.at_y(y1, side)(z))), 1, 4, gap=0, depth=0.03, lift=0.03)

    def service_hatches(self, places):
        for side in (1, -1):
            for z0, z1, y0, y1 in places:
                self.M.panel("pearl", self.HULL.at, z0, z1, *sorted((self.at_y(y0, side)(z0), self.at_y(y1, side)(z0))), 3, 3, gap=0, depth=0.01, lift=0.006)
                p = self.HULL.at(z1 - 0.08, (self.at_y(y0, side)(z0) + self.at_y(y1, side)(z0)) / 2)
                self.M.box("copper", (p[0] - 0.012, p[1] - 0.03, p[2] - 0.012), (p[0] + 0.012, p[1] + 0.03, p[2] + 0.012), 0.004)

    def nose_lens(self):
        """The nose is one dark sensor lens."""
        self.M.pillow("lens", (0, (self.HULL.top(self.NOSE) + self.HULL.bottom(self.NOSE)) / 2, self.NOSE), (2 * self.HULL.half_w(self.NOSE) - 0.02, self.HULL.top(self.NOSE) - self.HULL.bottom(self.NOSE) - 0.02, 0.62), 2.1, seg=(14, 28))

    def surrounds(self, door_x):
        """Rounded edges round the hatch and windows, with reveals through to the lining."""
        for side in (1, -1):
            def flank(z, y, s=side): return self.HULL.side(z, y, s)
            if side < 0:
                self.M.rim("copper", flank, *self.door, n=14, inner=0.045, lift=0.008, back=lambda p: (door_x, p[1], p[2]), out=side)
            for w in self.windows[side]:
                self.M.rim("gunmetal", flank, *w, *self.WY, n=4, inner=0.03, lift=0.008, back=lambda p, s=side: (s * self.LINER.x_at(p[2], p[1]), p[1], p[2]), out=side)

    def nozzle(self, c, z, r):
        """A drive bell at the end of a body of radius r about the axis c."""
        self.M.lathe("copper", c, [(z - 0.01, r - 0.02), (z + 0.02, r + 0.012), (z + 0.07, r + 0.012), (z + 0.09, r - 0.01)], seg=48)
        self.M.lathe("bell", c, [(z + 0.08, r - 0.015), (z + 0.30, r - 0.06), (z + 0.55, r - 0.13), (z + 0.57, r - 0.16), (z + 0.50, r - 0.18), (z - 0.1, r - 0.28), (z - 0.5, r - 0.40)], seg=48)
        self.M.lathe("glow", c, [(z - 0.45, r - 0.38), (z - 0.45, 0.0)], seg=32)
        for k in range(24):
            a = TAU * k / 24
            self.M.box("gunmetal", (-0.012, r - 0.135, z + 0.1), (0.012, r - 0.10, z + 0.48), 0.004, frame(c, (0, 0, a)))
        for k in range(8):
            a = TAU * k / 8
            self.M.tube("steel", [(c[0] + (r - 0.34) * math.cos(a), c[1] + (r - 0.34) * math.sin(a), z - 0.4), (c[0] + (r - 0.24) * math.cos(a), c[1] + (r - 0.24) * math.sin(a), z + 0.3)], 0.018, 6)

    def paint_hoop(self, hoop):
        """The annular tail wing: pearl outside, radiators with fins inside its flanks, a copper leading edge."""
        LEAD = 0.42
        self.M.panel("void", hoop, 0, TAU, 0.05, TAU - 0.05, 96, 24, gap=0, depth=0, lift=-0.02)      # dark behind the joints
        for k in range(16):
            u0, u1 = TAU * (k - 0.5) / 16, TAU * (k + 0.5) / 16
            hot = (k + 1) % 8 < 3
            self.M.panel("pearl", hoop, u0, u1, 0.30, PI - LEAD, 6, 8, gap=0.004)
            self.M.panel("teal", hoop, u0, u1, -0.30, 0.30, 6, 4, gap=0.004)
            self.M.panel("teal" if not hot else "radiator", hoop, u0, u1, PI + LEAD, TAU - 0.30, 6, 8, gap=0.004)
            self.M.panel("copper", hoop, u0, u1, PI - LEAD, PI + LEAD, 6, 8, gap=0.0, depth=0)
            if hot:
                for j in range(1, 12):
                    u = lerp(u0, u1, j / 12)
                    def cooling_fin(a, b):
                        h = hoop(u, a)
                        return (h[0] - 0.05 * b * math.cos(u), h[1] - 0.05 * b * math.sin(u), h[2])
                    for out in (1, -1):
                        self.M.panel("radiator", cooling_fin, PI + 0.75, TAU - 0.75, 0, 1, 8, 1, gap=0, depth=0, lift=0.002, out=out)

    @staticmethod
    def hoop(rx, ry, rc, z, sweep, chords, thick):
        """The ring wing's surface (u round the ring, v round the section). sweep: how far crown and foot trail the flanks;
        chords: flank, crown, foot; thick: flank, crown."""
        def P(u, v):
            s2, up = math.sin(u) ** 2, math.sin(u) > 0
            mid = z + sweep[0 if up else 1] * s2
            chord = lerp(chords[0], chords[1 if up else 2], s2)
            x, y = rx * math.cos(u), rc + ry * math.sin(u)
            nx, ny = unit((math.cos(u) / rx, math.sin(u) / ry, 0))[:2]
            d = lerp(*thick, s2) / 2 * math.sin(v) * (1 - 0.55 * math.cos(v)) * 0.9     # round leading edge, fine trailing edge
            return (x + nx * d, y + ny * d, mid + chord / 2 * math.cos(v))
        return P

    def blade(self, root, tip, th0, th1, normal, bow=0.0):
        """A swept fin between two chords ((x, y, z_lead, z_trail)); normal is its thickness direction. Every fin starts
        just under the hull's skin all along its root; bow > 0 marks a side fin and arches it."""
        def P(k, v):
            e = k * k * (3 - 2 * k)
            chord = lerp(root[3] - root[2], tip[3] - tip[2], k)
            z = lerp((root[3] + root[2]) / 2, (tip[3] + tip[2]) / 2, k) + chord / 2 * math.cos(v)
            d = lerp(th0, th1, k) / 2 * math.sin(v) * (1 - 0.5 * math.cos(v)) * (1 + 1.2 * (max(0, 0.18 - k) / 0.18) ** 2)
            y0 = root[1] if bow else self.HULL.top(z) - 0.06 if tip[1] > root[1] else self.HULL.bottom(z) + 0.06
            y = lerp(y0, tip[1], e if bow else k) + bow * math.sin(PI * k) + normal[1] * d
            x0 = math.copysign(self.HULL.x_at(z, y) - 0.05, root[0]) if bow else root[0]
            return (lerp(x0, tip[0], k) + normal[0] * d, y, z)
        return P

    def paint_fin(self, P, out, under):
        def core(k, v):         # dark behind the joints: a sheet at mid thickness, so it cannot come through a thin or twisted fin
            return tuple((p + q) / 2 for p, q in zip(P(k, v), P(k, -v)))
        for k0, k1 in ((0.0, 0.42), (0.42, 1.0)):
            for o in (1, -1):       # the skin's own divisions, so the facets cannot cross on a curved fin
                self.M.panel("void", core, k0, k1, 0.35, PI - 0.4, 10, 10, gap=0, depth=0, out=o)
            self.M.panel("pearl", P, k0, k1, 0.35, PI - 0.4, 10, 10, out=out)
            self.M.panel(under, P, k0, k1, PI + 0.4, TAU - 0.35, 10, 10, out=out)
            self.M.panel("teal", P, k0, k1, -0.35, 0.35, 10, 4, out=out)
        self.M.panel("copper", P, 0, 1, PI - 0.4, PI + 0.4, 18, 6, gap=0, depth=0, out=out)

    def thruster(self, p, axis, sign):
        """A flush attitude-thruster port: a plate, a throat, a dark core."""
        prof = [(0.0, 0.125), (0.018, 0.115), (0.018, 0.072), (-0.06, 0.045)]
        if sign < 0:
            g = Meshes()
            g.lathe("gunmetal", (0, 0, 0), prof, axis, 20)
            i = "xyz".index(axis)
            flip = lambda q: tuple(-c if k == i else c for k, c in enumerate(q))
            for pts, ns in g.faces[("exterior", "gunmetal")]:
                self.M.face("gunmetal", [tuple(a + b for a, b in zip(flip(q), p)) for q in pts][::-1], [flip(q) for q in ns][::-1])
        else:
            self.M.lathe("gunmetal", p, prof, axis, 20)
        core = tuple(c + (sign * 0.004 if "xyz"[i] == axis else 0) for i, c in enumerate(p))
        self.M.pillow("void", core, tuple(0.02 if "xyz"[i] == axis else 0.13 for i in range(3)), 2.0, seg=(4, 12))

    def spine_grips(self, places):
        for z in places:
            y = self.HULL.top(z)
            self.M.tube("copper", [(-0.22, y - 0.02, z), (-0.20, y + 0.05, z), (0.20, y + 0.05, z), (0.22, y - 0.02, z)], 0.012, 8)

    def hatch_rails(self, places):
        for z in places:
            x = -self.HULL.x_at(z, 0.5)
            self.M.tube("copper", [(x + 0.05, 0.02, z), (x - 0.07, 0.06, z), (-self.HULL.x_at(z, 0.55) - 0.07, 0.55, z), (-self.HULL.x_at(z, 1.1) - 0.07, 1.08, z), (-self.HULL.x_at(z, 1.14) + 0.05, 1.12, z)], 0.016, 8)

    def gear_doors(self, places, half=0.32, reach=1.55):
        for x, z0, z1 in places:
            t0, t1 = 1.5 * PI + (x - half) / reach, 1.5 * PI + (x + half) / reach
            self.M.panel("teal", self.HULL.at, z0, z1, t0, t1, 6, 4, gap=0, depth=0.012, lift=0.008)
            for q in (z0 + 0.2, z1 - 0.2):
                self.M.panel("copper", self.HULL.at, q - 0.03, q + 0.03, t0 + 0.02, t0 + 0.06, 1, 1, gap=0, depth=0.01, lift=0.016)

    # ---- the interior
    def inner(self, z, t):
        """The hull's own inside face, for the cockpit lining."""
        p = self.HULL.at(z, t)
        e = 1e-3
        n = unit(cross(subv(self.HULL.at(z, t + e), self.HULL.at(z, t - e)), subv(self.HULL.at(z + e, t), self.HULL.at(z - e, t))))
        return tuple(p[i] - 0.10 * n[i] for i in range(3))

    def line_y(self, y, side):
        return self.at_y(y, side, self.LINER)

    def lining(self, z0, z1, side, rows, nz):
        a, b = self.line_y(rows[0][1], side), self.line_y(rows[-1][2], side)
        if rows[-1][2] < self.WY[0] + 0.01 or not any(z0 >= w[0] and z1 <= w[1] for w in self.windows[side]):      # dark behind the joints
            self.M.panel("black", self.LINER.at, z0, z1, *((a, b) if side > 0 else (b, a)), nz, 10, gap=0, depth=0, out=-1, lift=-0.01)
        for mat, y0, y1, nt in rows:
            a, b = self.line_y(y0, side), self.line_y(y1, side)
            self.M.panel(mat, self.LINER.at, z0, z1, *((a, b) if side > 0 else (b, a)), nz, nt, gap=0.003, depth=0.012, out=-1, lift=0.014 if mat == "copper" else 0)

    def ceiling(self, z0, z1, x0, x1, nz, nt, mat="linen"):
        def P(z, x):
            return (x, self.LINER.waist(z) + (self.LINER.top(z) - self.LINER.waist(z)) * (1 - abs(x / self.LINER.half_w(z)) ** self.LINER.n(z)) ** (1 / self.LINER.n(z)), z)
        self.M.panel(mat, P, z0, z1, x0, x1, nz, nt, gap=0.003, depth=0.02, out=1)

    def floor(self, mat, z0, z1, x0, x1, nz=8):
        self.M.panel(mat, lambda z, x: (x, self.FLOOR, z), z0, z1, x0, x1, nz, 1, gap=0, depth=0, out=-1)

    def edge_x(self, z): return self.LINER.x_at(z, self.FLOOR) + 0.03

    def bulkhead(self, z0, z1, half_w, y0, y1, mat_fwd, mat_aft, trim="copper", inset=0.05):
        angles = [TAU * k / 72 for k in range(72)]
        waist = self.HULL.waist(z0)

        def outer(t, z):
            p = self.HULL.at(z, t)
            c = (0, waist, z)
            k = 1 - inset / math.hypot(p[0], p[1] - waist)
            return (p[0] * k, waist + (p[1] - waist) * k, z)

        def hole(t, grow=0.0, n=9):
            if half_w == 0:
                return (0, waist)
            cy, h, w = (y0 + y1) / 2, (y1 - y0) / 2 + grow, half_w + grow
            lo, hi = 0.0, 5.0
            for _ in range(40):
                r = (lo + hi) / 2
                inside = abs(r * math.cos(t) / w) ** n + abs((waist + r * math.sin(t) - cy) / h) ** n < 1
                lo, hi = (r, hi) if inside else (lo, r)
            return (lo * math.cos(t), waist + lo * math.sin(t))
        for t0, t1 in zip(angles, angles[1:] + [TAU]):
            a, b = outer(t0, z0), outer(t1, z0)
            p, q = hole(t0), hole(t1)
            for z, mat, fwd in ((z0, mat_fwd, True), (z1, mat_aft, False)):
                pts = [(p[0], p[1], z), (a[0], a[1], z), (b[0], b[1], z), (q[0], q[1], z)]
                pts = pts if half_w else pts[:3]
                self.M.face(mat, pts[::-1] if fwd else pts)
            if half_w:
                self.M.face(trim, [(p[0], p[1], z0), (p[0], p[1], z1), (q[0], q[1], z1), (q[0], q[1], z0)])
                g, h = hole(t0, 0.035), hole(t1, 0.035)
                for z, s in ((z0 - 0.008, -1), (z1 + 0.008, 1)):
                    ring = [(p[0], p[1], z), (g[0], g[1], z), (h[0], h[1], z), (q[0], q[1], z)]
                    self.M.face(trim, ring if s > 0 else ring[::-1])

    def cockpit_lining(self, stations):
        """Hide below the glass, a walnut rail along the sill."""
        for side in (1, -1):
            for a, b in zip(stations, stations[1:]):
                t_floor = (lambda z: self.HULL.t_at(z, max(self.FLOOR - 0.1, self.HULL.bottom(z) + 0.25), 1) - TAU) if side > 0 else (lambda z: self.HULL.t_at(z, max(self.FLOOR - 0.1, self.HULL.bottom(z) + 0.25), -1))
                sill = lambda z: PI / 2 - side * (self.ARC(z) + 0.02)
                rail = lambda z: PI / 2 - side * (self.ARC(z) + 0.10)
                lip = lambda z: PI / 2 - side * (self.ARC(z) - 0.035)
                mid = lambda z: (t_floor(z) * 0.52 + rail(z) * 0.48)
                for mat, lo, hi, nt in (("tan", t_floor, mid, 6), ("cream", mid, rail, 5), ("walnut", rail, sill, 2), ("black", sill, lip, 1)):
                    self.M.panel("black", self.inner, a, b, *((lo, hi) if side > 0 else (hi, lo)), 7, nt, gap=0, depth=0, lift=-0.01, out=-1)
                    self.M.panel(mat, self.inner, a, b, *((lo, hi) if side > 0 else (hi, lo)), 7, nt, gap=0.003, out=-1)

    def deck_y(self, z):
        """The cowl deck runs from the dash to the foot of the windscreen."""
        return min(0.58, self.HULL.at(z, PI / 2 - self.ARC(z))[1] - 0.05)

    def cockpit(self, dz=0.0, w=1.52):
        """The dash, consoles, two crew seats and their displays, with colliders; dz moves the set fore and aft, w is the
        dash's half width."""
        SX, SZ = 0.62, dz - 4.60
        self.M.panel("black", lambda z, k: (k * (self.HULL.x_at(z, self.deck_y(z)) - 0.06), self.deck_y(z), z), self.CANOPY[0] + 0.02, dz - 5.95, -1, 1, 16, 8, gap=0, depth=0, out=-1)

        def dash_line(k): return (w * k, dz - 5.90 + 0.42 * k * k)

        def dash(points, mat, n=28, flip=False):
            rows = []
            for i in range(n + 1):
                k = -1 + 2 * i / n
                x, z = dash_line(k)
                lean = unit((-0.84 * k, 0, w))
                row = []
                for d, y in points:
                    px, pz = x + lean[0] * d, z + lean[2] * d
                    room = max(0.05, self.HULL.x_at(pz, y) - 0.13)       # the cowl ends at the lining
                    row.append((max(-room, min(room, px)), y, pz))
                rows.append(row)
            self.M.grid(mat, rows, flip=flip)

        dash([(-1.25, 0.02), (-0.95, 0.30), (-0.55, 0.52), (-0.20, 0.625), (0.0, 0.645), (0.05, 0.63), (0.065, 0.60), (0.05, 0.575)], "black", flip=True)
        dash([(0.02, 0.575), (0.16, 0.18)], "walnut", flip=True)
        dash([(0.165, 0.182), (0.17, 0.168), (0.165, 0.155)], "copper", flip=True)
        dash([(0.16, 0.155), (0.10, 0.0), (-0.25, -0.12), (-0.8, -0.2)], "black", flip=True)
        for x in (-1.02, -0.52, 0.52, 1.02):      # bezels round the displays
            k = x / w
            f = frame((x, 0.385, dash_line(k)[1] + 0.105), (-0.34, 0.84 * k / w * -1, 0))
            self.M.box("black", (-0.215, -0.165, -0.03), (0.215, 0.165, 0.004), 0.01, f)
        self.M.tube("copper", [(0, 0.40, dz - 5.80), (0, 0.40, dz - 5.74)], 0.055, 24)        # the maker's clock
        self.M.tube("lens", [(0, 0.40, dz - 5.80), (0, 0.40, dz - 5.735)], 0.047, 24)
        for k in range(5):                                                        # a row of turned switches
            x = -0.16 + 0.08 * k
            self.M.tube("copper", [(x, 0.255, dz - 5.80), (x, 0.262, dz - 5.725)], 0.012, 10)
        for s in (-1, 1):
            self.seat(s * SX, SZ)
            x = s * SX
            self.S.solid("SeatBase", (x - 0.27, self.FLOOR, SZ - 0.30), (x + 0.27, 0.12, SZ + 0.30))
            self.S.solid("SeatBack", (x - 0.27, 0.12, SZ + 0.24), (x + 0.27, 1.05, SZ + 0.42))
            self.S.solid("SideConsole", (s * 1.24, self.FLOOR, dz - 5.5), (s * 1.62, 0.55, dz - 4.0))
            f = frame((x, -0.30, dz - 5.22), (0.28, 0, 0))
            self.M.box("black", (-0.30, -0.03, -0.30), (0.30, 0.03, 0.28), 0.01, f)     # sloping footrest
            for k in range(5):
                self.M.box("copper", (-0.26, 0.03, -0.2 + 0.1 * k), (0.26, 0.036, -0.19 + 0.1 * k), 0.002, f)
            # side console with the outboard grip
            self.M.pillow("tan", (s * 1.42, 0.03, dz - 4.72), (0.42, 1.02, 1.55), 6.0, seg=(12, 24))
            self.M.box("walnut", (s * 1.28, 0.535, dz - 5.35), (s * 1.55, 0.548, dz - 4.15), 0.004)
            for k in range(4):
                self.M.box("black", (s * 1.40 - 0.03, 0.548, dz - 5.2 + 0.09 * k), (s * 1.40 + 0.03, 0.558, dz - 5.15 + 0.09 * k), 0.003)
        # centre console: both inboard grips, trim wheel, switches
        self.M.pillow("tan", (0, 0.02, dz - 4.95), (0.62, 1.04, 1.95), 6.0, seg=(12, 28))
        self.M.box("walnut", (-0.25, 0.535, dz - 5.72), (0.25, 0.549, dz - 4.2), 0.004)
        for x, throttle in ((-SX - 0.85 + 0.0, True), (-SX + 0.85, False), (SX - 0.85, True), (SX + 0.85, False)):
            y0, z = 0.548, SZ + (0.0 if throttle else 0.03)
            self.M.lathe("copper", (x, y0, z), [(0, 0.045), (0.012, 0.043), (0.018, 0.02)], "y", 20)
            self.M.tube("black", [(x, y0, z), (x, y0 + 0.10, z)], 0.013, 10)
            if throttle:
                self.M.pillow("tan", (x, y0 + 0.13, z), (0.095, 0.06, 0.075), 3.0)
            else:
                self.M.pillow("tan", (x, y0 + 0.15, z), (0.05, 0.15, 0.06), 2.6)
        self.M.tube("copper", [(-0.05, 0.56, dz - 5.2), (0.05, 0.56, dz - 5.2)], 0.05, 20)
        for k in range(8):
            self.M.box("black", (-0.17 + (k % 4) * 0.095, 0.549, dz - 5.52 + (k // 4) * 0.09), (-0.12 + (k % 4) * 0.095, 0.56, dz - 5.47 + (k // 4) * 0.09), 0.003)
        self.S.solid("Dash", (-w - 0.08, self.FLOOR, dz - 6.2), (w + 0.08, 0.64, dz - 5.72))
        self.S.solid("CentreConsole", (-0.30, self.FLOOR, dz - 5.8), (0.30, 0.55, dz - 4.05))
        for name, x, role, prompt in (("PilotSeat", -SX, 0, "Sit in pilot seat"), ("CoPilotSeat", SX, 1, "Sit in co-pilot seat")):
            self.S.node(name, "Node3D", ".", "seat", ("Ship",), position=(x, 0.25, SZ), EyeOffset=(0.0, 0.85, 0.15), ExitOffset=(-x, -0.75, 0.98), Role=role, Prompt=f'"{prompt}"')
        for name, x, page in (("MfdRadar", -1.02, 1), ("MfdSystems", -0.52, 0), ("MfdNav", 0.52, 3), ("MfdPower", 1.02, 4)):
            self.S.node(name, "Node3D", ".", "mfd", ("Ship",), position=(x, 0.388, dash_line(x / w)[1] + 0.118), rotation=(-0.34, -0.84 * x / w / w, 0.0), Page=page, SizeM=(0.40, 0.30))
        self.S.lamp("DashGlow", (0, 0.25, dz - 5.35), 1.8, 0.25)

    def seat(self, x, z, yaw=0.0, hide="cream", bolster="tan"):
        f = frame((x, 0, z), (0, yaw, 0))
        b = frame((x, 0, z), (0, yaw, 0))
        tilt = frame((0, 0.10, 0.27), (0.20, 0, 0))
        back = lambda p, point=True: b(tilt(p, point), point)
        self.M.pillow(hide, (0, 0.045, -0.02), (0.46, 0.17, 0.56), 4.0, f)
        for s in (-1, 1):
            self.M.pillow(bolster, (s * 0.225, 0.075, -0.02), (0.10, 0.20, 0.56), 3.2, f)
            self.M.pillow(bolster, (s * 0.215, 0.36, -0.035), (0.11, 0.62, 0.17), 3.2, back)
        for k in range(4):
            self.M.pillow(hide, (0, 0.12 + 0.155 * k, 0.0), (0.38, 0.165, 0.12), 3.6, back)
        self.M.pillow(hide, (0, 0.82, -0.02), (0.27, 0.17, 0.11), 3.0, back)
        self.M.pillow("walnut", (0, 0.40, 0.065), (0.50, 0.86, 0.09), 4.0, back)
        for s in (-1, 1):
            self.M.tube("copper", [back((s * 0.07, 0.72, 0.03)), back((s * 0.07, 0.86, 0.0))], 0.009, 8)
            self.M.tube("black", [back((s * 0.10, 0.70, -0.06)), back((s * 0.09, 0.40, -0.075)), back((s * 0.10, 0.10, -0.075))], 0.014, 6)
        self.M.lathe("gunmetal", (x, 0, z), [(self.FLOOR, 0.22), (self.FLOOR + 0.03, 0.21), (self.FLOOR + 0.05, 0.08), (-0.10, 0.07), (-0.04, 0.17)], "y", 24)

    def check_inside(self, z0, z1):
        """Nothing from the cabin may come through the shell; the linings z0..z1 keep clear of it."""
        low = min(q[1] for (group, _), fs in self.M.faces.items() if group == "exterior" for pts, _ in fs for q in pts)
        assert low > -1.64, f"the belly touches the pad deck (1.66 below the origin): {low:.2f}"
        bad = {}
        for (group, mat), fs in self.M.faces.items():
            for pts, _ in fs if group == "interior" else ():
                for q in pts:
                    if not (self.HULL.contains(q, 0.005) or self.door[0] - 0.05 < q[2] < self.door[1] + 0.05):
                        bad.setdefault((mat, round(q[0]), round(q[2])), tuple(round(v, 2) for v in q))
        assert not bad, "interior parts through the shell:\n  " + "\n  ".join(f"{k[0]} at {q}" for k, q in bad.items())
        for i in range(int((z1 - z0) * 10) + 1):
            for k in range(0, 360, 5):
                p = self.LINER.at(z0 + i / 10, math.radians(k))
                assert self.HULL.contains(p, 0.06), f"lining through the hull at {[round(c, 2) for c in p]}"

    # ---- livery
    def decal(self, name, texture, centre, normal, right, size, depth=0.25):
        """Livery that follows the hull's curve. size = width, height; right = reading direction."""
        down = cross(right, normal)
        m = (right, normal, down)
        t = "Transform3D({}, {})".format(", ".join(f"{m[c][r]:.5g}" for r in range(3) for c in range(3)), ", ".join(f"{v:.4g}" for v in centre))
        self.S.node(name, "Decal", "Fittings", transform=t, size=(size[0], depth, size[1]), texture_albedo=f'ExtResource("{texture}")', modulate="Color(0.62, 0.5, 0.44, 1)", upper_fade=0.0001, lower_fade=0.0001, normal_fade=0.6)      # normal_fade: not on the lining behind the skin


def check_clear(meshes, zones, keep=("exterior",), margin=0.05):
    """No exterior vertex or face centre may lie inside a walkable compartment (the boxes in the ship data)."""
    bad = {}
    for (group, mat), fs in meshes.faces.items():
        if group not in keep:
            continue
        for pts, _ in fs:
            for p in list(pts) + [mul(tuple(sum(q[i] for q in pts) for i in range(3)), 1 / len(pts))]:
                for z in zones:
                    if all(z["min"][i] + margin < p[i] < z["max"][i] - margin for i in range(3)):
                        bad.setdefault(f"{group}_{mat} in {z['id']}", p)
    if bad:
        raise SystemExit("exterior parts inside the walkable space:\n  " + "\n  ".join(f"{k} at {tuple(round(c, 2) for c in p)}" for k, p in bad.items()))


if __name__ == "__main__":
    if "walnut" in sys.argv:
        draw_walnut()
    # Self-check: closed shapes face outward (positive enclosed volume), and a Body agrees with itself.
    for build in (lambda m: m.box("x", (-1, -2, -3), (1, 2, 3)), lambda m: m.pillow("x", (0, 0, 0), (1, 2, 3)),
                  lambda m: m.tube("x", [(0, 0, 0), (0, 0, 1), (0, 1, 2)], 0.1),
                  lambda m: [m.lathe("x", (0, 0, 0), [(-1, 0), (-1, 1), (1, 1), (1, 0)], a) for a in "xyz"]):
        m = Meshes()
        build(m)
        volume = sum(dot(p[0], cross(p[i], p[i + 1])) / 6 for p, _ in m.faces[("exterior", "x")] for i in range(1, len(p) - 1))
        assert volume > 0, volume
        assert all(dot(n[0], cross(subv(p[1], p[0]), subv(p[2], p[0]))) > -1e-9 for p, n in m.faces[("exterior", "x")])
    b = Body(lambda z: 2.0, lambda z: 2.0, lambda z: -1.0, lambda z: 0.3, 2.4)
    for y in (-0.6, 0.3, 1.4):
        p = b.at(0, b.t_at(0, y, -1))
        assert abs(p[1] - y) < 1e-6 and abs(p[0] + b.x_at(0, y)) < 1e-6
    m = Meshes()
    m.panel("x", b.at, 0, 1, 0.2, 0.8, 2, 2, depth=0)
    assert all(n[0][0] > 0 and dot(n[0], cross(subv(p[1], p[0]), subv(p[2], p[0]))) > 0 for p, n in m.faces[("exterior", "x")])
    print("ok")
