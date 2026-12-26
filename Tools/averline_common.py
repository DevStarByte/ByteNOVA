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

TAU = 2 * math.pi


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

    def pillow(self, mat, centre, size, n=3.2, f=None, seg=(10, 20)):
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
    "airlock_panel": "Gameplay/Interaction/AirlockPanel.cs",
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

    def probe(self, name, lo, hi):
        self.node(name, "ReflectionProbe", ".", position=tuple((a + b) / 2 for a, b in zip(lo, hi)),
                  size=tuple(b - a for a, b in zip(lo, hi)), interior=True, box_projection=True, ambient_mode=2,
                  ambient_color="Color(1, 0.86, 0.7, 1)", ambient_color_energy=0.16)

    def write(self, path, meshes, folder, spawn):
        made = meshes.write(folder)
        used = {m for _, m, _ in made}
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
