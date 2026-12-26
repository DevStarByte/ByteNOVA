#!/usr/bin/env python3
"""Isenmark Arsenal's shared kit for its ship generators: palette, faceted armour, merged fittings, scene writer.

Visible detail is merged into one .obj per material (group), so a ship stays far below its draw-call budget; what crew
walk against are plain boxes under Hull. Ship frame: +X starboard, +Y up, -Z forward.
"""
import json
import math
import os
import random
import re

from meshes import normal, write_obj
from surfaces import ext_resources, params

LOGO = "Assets/Branding/Manufacturers/isenmark/logo.svg"
ISENMARK = {   # brand palette: basalt under-armour, field-grey plates, oxide-red markings; graphite-green interior
    "under": params((0.075, 0.08, 0.085), 0.5, 0.55, wear=0.3, grime=0.5, free_form=True),
    "plate": params((0.31, 0.335, 0.30), 0.2, 0.5, wear=0.45, grime=0.55, free_form=True),
    "plate2": params((0.19, 0.21, 0.20), 0.2, 0.55, wear=0.5, grime=0.55, free_form=True),
    "red": params((0.42, 0.07, 0.035), 0.15, 0.5, wear=0.5, grime=0.5, free_form=True),
    "steel": params((0.33, 0.34, 0.35), 0.85, 0.4, wear=0.3, grime=0.5, free_form=True),
    "gun": params((0.05, 0.052, 0.056), 0.85, 0.36, wear=0.4, grime=0.3, free_form=True),
    "copper": params((0.36, 0.19, 0.11), 0.85, 0.42, wear=0.2, grime=0.5, free_form=True),
    "in_panel": params((0.36, 0.39, 0.365), 0.05, 0.6, wear=0.25, grime=0.3, free_form=True),
    "in_dark": params((0.085, 0.092, 0.095), 0.1, 0.7, wear=0.2, grime=0.25, free_form=True),
    "in_light": params((0.55, 0.56, 0.52), 0.05, 0.6, wear=0.25, grime=0.35, free_form=True),
    "seat": params((0.34, 0.27, 0.20), 0.0, 0.9, wear=0.1, grime=0.3, tile="leather", free_form=True),
    "fabric": params((0.55, 0.57, 0.46), 0.0, 1.0, wear=0.0, grime=0.3, tile="fabric", free_form=True),
    "rubber": params((0.10, 0.10, 0.10), 0.0, 0.9, wear=0.0, grime=0.3, tile="rubber", free_form=True),
    # boxes under Hull: the shader rounds their edges itself
    "wall": params((0.36, 0.39, 0.365), 0.05, 0.6, plate=(0.9, 0.7), seam=0.004, fasteners=True, wear=0.25, grime=0.35),
    "wall_dark": params((0.12, 0.13, 0.13), 0.1, 0.65, wear=0.06, grime=0.3),
    "hatch": params((0.31, 0.335, 0.30), 0.2, 0.5, plate=(0.5, 0.7), seam=0.008, fasteners=True, wear=0.5, grime=0.5),
    "deck": params((0.75, 0.77, 0.77), 0.3, 0.85, plate=(1.2, 1.2), wear=0.25, grime=0.6, tile="tread"),
}
for _name in ("wall", "wall_dark", "deck"):
    ISENMARK[_name + "_fit"] = ISENMARK[_name] | {"shader_parameter/free_form": "true"}   # the same surfaces for merged boxes


def add(a, b, k=1.0):
    return tuple(x + y * k for x, y in zip(a, b))


def diff(a, b):
    return tuple(x - y for x, y in zip(a, b))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def unit(a):
    n = math.sqrt(dot(a, a))
    return tuple(x / n for x in a)


def mix(a, b, t):
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def centre(pts):
    return tuple(sum(p[i] for p in pts) / len(pts) for i in range(3))


def convex(faces):
    """Turns every face of a convex solid outward."""
    mid = centre([p for f in faces for p in f])
    out = []
    for f in faces:
        n = normal(tuple(f))
        if n is not None:
            out.append(tuple(f) if dot(n, diff(centre(f), mid)) > 0 else tuple(reversed(f)))
    return out


def prism(a, b):
    """Solid between two polygons with matching corners."""
    n = len(a)
    return convex([tuple(a), tuple(b)] + [(a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]) for i in range(n)])


def section(z, w, c, s, t, b, bot, edge=0.08):
    """Isenmark hull section: a sharp chine (half width w at height c) between sloped plates. Counter-clockwise from +Z.
    Edges: 0 chine R, 1 upper R, 2 roof, 3 upper L, 4 chine L, 5 lower L, 6 belly, 7 lower R."""
    return [(w, c - edge, z), (w, c + edge, z), (s, t, z), (-s, t, z), (-w, c + edge, z), (-w, c - edge, z), (-b, bot, z), (b, bot, z)]


def block(z, cx, cy, hw, hh, ch):
    """Chamfered rectangle. Edges: 0 right, 1 upper right, 2 top, 3 upper left, 4 left, 5 lower left, 6 bottom, 7 lower right."""
    return [(cx + x, cy + y, z) for x, y in ((hw, -hh + ch), (hw, hh - ch), (hw - ch, hh), (-hw + ch, hh), (-hw, hh - ch), (-hw, -hh + ch), (-hw + ch, -hh), (hw - ch, -hh))]


def num(v):
    return f"{v:.5g}"


def vec(v):
    return "Vector3(" + ", ".join(num(x) for x in v) + ")"


def strings(items):
    return "PackedStringArray(" + ", ".join(f'"{s}"' for s in items) + ")"


SCRIPTS = {
    "ctrl": "Gameplay/Ships/ShipController", "interior": "Gameplay/Ships/ShipInterior", "seat": "Gameplay/Interaction/PilotSeat",
    "mfd": "Presentation/Cockpit/CockpitMfd", "repair": "Gameplay/Interaction/RepairPanel", "breaches": "Gameplay/Ships/CabinBreaches",
    "light": "Presentation/Cockpit/CabinLighting", "airlock": "Gameplay/Interaction/Airlock", "door": "Gameplay/Interaction/Door",
    "extinguisher": "Gameplay/Interaction/ExtinguisherStation", "fires": "Gameplay/Ships/CabinFires", "cargo": "Gameplay/Interaction/CargoAccess",
    "airlock_panel": "Gameplay/Interaction/AirlockPanel", "locker": "Gameplay/Interaction/SuitLocker", "hud": "Presentation/Diegetic/CanopyHud",
    "caution": "Presentation/Cockpit/MasterCaution", "fleet": "Gameplay/Interaction/FleetConsole",
    "ladder": "Gameplay/Interaction/Ladder", "turret_seat": "Gameplay/Interaction/TurretSeat", "turret_view": "Gameplay/Ships/TurretView",
}


class Ship:
    def __init__(self, node, ship_id, seed=7):
        self.node, self.id = node, ship_id
        self.data = json.load(open(f"Data/Ships/{ship_id}.json"))
        self.models = f"Assets/Models/{node.lower()}"
        self.rng = random.Random(seed)
        self.parts = {}          # (group, material) -> faces
        self.walls, self.tail, self.shapes, self.glass = [], [], [], []
        self.subs, self.sub_ids, self.names, self.used = [], {}, set(), set()
        self.group = "Exterior"
        self.mats = {k: ("ShaderMaterial", v) for k, v in ISENMARK.items()}

    # ---- merged detail (group = Exterior, Interior or a moving part)
    def faces(self, mat, faces):
        self.parts.setdefault((self.group, mat), []).extend(tuple(f) for f in faces)

    def solid(self, mat, a, b):
        self.faces(mat, prism(a, b))

    def box(self, mat, at, size, ch=0.012, axes=None):
        """Chamfered box; axes = its three unit vectors (default: the ship's)."""
        axes = axes or ((1, 0, 0), (0, 1, 0), (0, 0, 1))
        h = [s / 2 for s in size]
        c = min(ch, 0.45 * min(size))

        def p(x, y, z):
            return tuple(at[i] + axes[0][i] * x + axes[1][i] * y + axes[2][i] * z for i in range(3))
        out = []
        for i in range(3):
            j, k = (i + 1) % 3, (i + 2) % 3
            for s in (-1, 1):
                def q(u, v, du=0.0, dv=0.0, d=0.0):
                    r = [0, 0, 0]
                    r[i], r[j], r[k] = s * (h[i] - d), u * (h[j] - du), v * (h[k] - dv)
                    return p(*r)
                out.append((q(-1, -1, c, c), q(1, -1, c, c), q(1, 1, c, c), q(-1, 1, c, c)))
                for v in (-1, 1):
                    out.append((q(-1, v, c, c), q(1, v, c, c), q(1, v, c, 0, c), q(-1, v, c, 0, c)))
                if i == 0:
                    for u in (-1, 1):
                        for v in (-1, 1):
                            out.append((q(u, v, c, c), q(u, v, 0, c, c), q(u, v, c, 0, c)))
        self.faces(mat, convex(out))

    def span(self, mat, lo, hi, ch=0.012):
        self.box(mat, centre((lo, hi)), [abs(b - a) for a, b in zip(lo, hi)], ch)

    def strut(self, mat, a, b, w, h, up=(0, 1, 0), ch=0.01):
        """Beam from a to b, w wide and h high (h along up)."""
        z = unit(diff(b, a))
        x = unit(cross(up, z)) if abs(dot(unit(up), z)) < 0.99 else (1, 0, 0)
        y = cross(z, x)
        self.box(mat, centre((a, b)), (w, h, math.dist(a, b)), ch, (x, y, z))

    def cyl(self, mat, a, b, r0, r1=None, n=16, caps=True):
        z = unit(diff(b, a))
        x = unit(cross((0, 1, 0) if abs(z[1]) < 0.9 else (1, 0, 0), z))
        y = cross(z, x)
        r1 = r0 if r1 is None else r1

        def ring(c, r):
            return [add(add(c, x, r * math.cos(2 * math.pi * k / n)), y, r * math.sin(2 * math.pi * k / n)) for k in range(n)]
        p, q = ring(a, r0), ring(b, r1)
        side = prism(p, q)
        self.faces(mat, side if caps else [f for f in side if len(f) == 4])

    def bore(self, mat, a, b, r0, r1=None, n=16):
        """The inside of an open tube."""
        keep = self.parts.get((self.group, mat), [])
        self.parts[(self.group, mat)] = []
        self.cyl(mat, a, b, r0, r1, n, caps=False)
        self.parts[(self.group, mat)] = keep + [tuple(reversed(f)) for f in self.parts[(self.group, mat)]]

    def bolts(self, mat, pts, n, r=0.012, h=0.008):
        for p in pts:
            self.cyl(mat, p, add(p, n, h), r, n=6)

    # ---- armour: a dark shell with raised, bevelled plates, so the joints are real gaps
    def armour(self, quad, cell=(1.1, 0.9), mats=("plate", "plate", "plate", "plate2"), gap=0.018, lift=0.022, under="under"):
        a, b, c, d = quad
        nu = max(1, round((math.dist(a, b) + math.dist(d, c)) / 2 / cell[0]))
        nv = max(1, round((math.dist(a, d) + math.dist(b, c)) / 2 / cell[1]))

        def at(u, v):
            return mix(mix(a, b, u), mix(d, c, u), v)
        for i in range(nu):
            for j in range(nv):
                q = [at(i / nu, j / nv), at((i + 1) / nu, j / nv), at((i + 1) / nu, (j + 1) / nv), at(i / nu, (j + 1) / nv)]
                self.faces(under, [q])
                self.tile(q, self.rng.choice(mats), gap, lift)

    def tile(self, q, mat, gap=0.018, lift=0.022, bevel=0.012):
        n = normal(tuple(q))
        if n is None or min(math.dist(q[k], q[(k + 1) % len(q)]) for k in range(len(q))) < 2.5 * (gap + bevel):
            return
        c = len(q)

        def inset(pts, by):
            out = []
            for k in range(c):
                e0, e1 = unit(diff(pts[(k + 1) % c], pts[k])), unit(diff(pts[k - 1], pts[k]))
                s = math.sqrt(max(0.05, 1 - dot(e0, e1) ** 2))
                out.append(add(pts[k], add(e0, e1), by / s))
            return out
        low = inset(q, gap)
        mid = [add(p, n, lift - bevel * 0.6) for p in low]
        top = [add(p, n, lift) for p in inset(low, bevel)]
        self.faces(mat, [tuple(top)] + [(low[k], low[(k + 1) % c], mid[(k + 1) % c], mid[k]) for k in range(c)]
                   + [(mid[k], mid[(k + 1) % c], top[(k + 1) % c], top[k]) for k in range(c)])

    def hull(self, sections, skip=(), caps=(True, True), **kw):
        """Armoured loft; sections from +Z to -Z. skip: edges left open."""
        for a, b in zip(sections, sections[1:]):
            n = len(a)
            for i in range(n):
                if i not in skip:
                    self.armour((a[i], b[i], b[(i + 1) % n], a[(i + 1) % n]), **kw)
        if caps[0]:
            self.faces("under", [tuple(sections[0])])
        if caps[1]:
            self.faces("under", [tuple(reversed(sections[-1]))])

    def collar(self, outline, lo, hi, forward=True):
        """Closes a hull section around a rectangular opening (x, y from lo to hi)."""
        n = len(outline)
        inner = [(min(max(x, lo[0]), hi[0]), min(max(y, lo[1]), hi[1]), z) for x, y, z in outline]
        fs = [(outline[i], outline[(i + 1) % n], inner[(i + 1) % n], inner[i]) for i in range(n)]
        self.faces("under", [tuple(reversed(f)) for f in fs] if forward else fs)

    def blade(self, root, tip, t_root, t_tip, mat="plate", tipmat="red", split=0.86):
        """Wing or fin: root and tip are (leading, trailing) edge points; a flat hexagonal profile, tip in the marking colour."""
        n = unit(cross(diff(root[1], root[0]), diff(tip[0], root[0])))

        def ring(k):
            le, te, t = mix(root[0], tip[0], k), mix(root[1], tip[1], k), t_root + (t_tip - t_root) * k
            f, r = mix(le, te, 0.22), mix(le, te, 0.72)
            return [le, add(f, n, t / 2), add(r, n, t / 2), te, add(r, n, -t / 2), add(f, n, -t / 2)]
        self.solid(mat, ring(0), ring(split))
        self.solid(tipmat, ring(split + 0.006), ring(1))

        def at(k, c, side):
            t = t_root + (t_tip - t_root) * k
            return add(mix(mix(root[0], tip[0], k), mix(root[1], tip[1], k), c), n, side * t / 2)
        return at, n

    # ---- parts every Isenmark ship shares
    def rotary_cannon(self, x, y, z, length, k=1.0):
        """Five barrels out of a shrouded breech; z = the breech face, muzzle at z - length."""
        end = z - length
        self.cyl("steel", (x, y, z), (x, y, z - 0.13), 0.25 * k, 0.22 * k, 8)
        self.cyl("gun", (x, y, z - 0.11), (x, y, z - 0.66), 0.16 * k, 0.15 * k, 12)
        for i in range(5):
            a = 2 * math.pi * i / 5
            p = (x + 0.075 * k * math.cos(a), y + 0.075 * k * math.sin(a))
            self.cyl("gun", (*p, z - 0.61), (*p, end), 0.03 * k, n=8)
            self.cyl("under", (*p, end - 0.001), (*p, end - 0.005), 0.016 * k, n=8)
        for t in (0.28, 0.64, 0.93):
            c = z - 0.61 + t * (end - z + 0.61)
            self.cyl("steel", (x, y, c), (x, y, c - 0.05), 0.125 * k, n=12)

    def drive(self, outer, inner, core, at):
        """Armoured square throat: outer and inner = [forward, aft] sections, core = the lit face, at = the vanes' centre."""
        (o0, o1), (i0, i1) = outer, inner
        for i in range(8):
            j = (i + 1) % 8
            self.armour((o1[i], o0[i], o0[j], o1[j]), (2, 0.5), ("steel",), 0.012, 0.018)
            self.faces("copper", [(i1[j], i0[j], i0[i], i1[i])])
            self.faces("steel", [(o1[j], i1[j], i1[i], o1[i])])
        self.faces("glow", [tuple(core)])
        self.faces("copper", [tuple(i0)])
        w = 2 * (max(p[0] for p in i0) - at[0])
        for k in (-0.25, 0, 0.25):
            self.box("gun", (at[0], at[1] + k * w, at[2]), (w, 0.035, 0.12), 0.01)
            self.box("gun", (at[0] + k * w, at[1], at[2] + 0.05), (0.035, w, 0.12), 0.01)

    def rcs(self, sx, x, y, z, up):
        self.box("plate2", (x, y, z), (0.3, 0.2, 0.5), 0.04)
        for d, o in (((sx, 0, 0), 0.14), ((0, up, 0), 0.09)):
            for dz in (-0.11, 0.11):
                a = add((x, y, z + dz), d, o)
                self.cyl("steel", a, add(a, d, 0.045), 0.045, 0.06, 10)
                self.cyl("under", add(a, d, 0.046), add(a, d, 0.05), 0.045, n=10)

    def seat(self, x, deck, z, grips=()):
        """Ejection-style crew seat over the seat boxes (z = the PilotSeat node's), with stick and throttle grips at x + grips."""
        y = deck + 0.8

        def at(dx, dy, dz):
            return (x + dx, y + dy, z + dz)
        for g in grips:
            self.cyl("rubber", at(g, 0.0, -0.02), at(g, 0.09, -0.02), 0.055, 0.03, 12)
            self.strut("rubber", at(g, 0.07, -0.02), at(g, 0.2, -0.04), 0.045, 0.055, (0, 0, 1), 0.015)
            self.box("red", at(g, 0.205, -0.055), (0.02, 0.012, 0.02), 0.003)
        for sx in (-1, 1):
            self.box("seat", at(sx * 0.23, -0.31, -0.02), (0.11, 0.12, 0.48), 0.035)
            self.box("seat", at(sx * 0.23, 0.05, 0.16), (0.11, 0.7, 0.12), 0.035)
            self.strut("fabric", at(sx * 0.1, 0.5, 0.16), at(sx * 0.12, -0.2, 0.13), 0.05, 0.012, (0, 0, 1), 0.003)
            self.box("steel", at(sx * 0.1, 0.02, 0.125), (0.06, 0.05, 0.012), 0.004)
            self.box("steel", at(sx * 0.2, -0.77, 0.1), (0.06, 0.05, 1.1), 0.012)
            self.cyl("steel", at(sx * 0.2, -0.8, -0.15), at(sx * 0.2, -0.48, 0.15), 0.028, n=10)
        self.box("seat", at(0, -0.31, -0.02), (0.36, 0.1, 0.48), 0.035)
        for k in range(4):
            self.box("seat", at(0, -0.17 + 0.17 * k, 0.16), (0.36, 0.155, 0.1), 0.03)
        self.box("seat", at(0, 0.62, 0.23), (0.27, 0.2, 0.14), 0.04)
        self.box("in_dark", at(0, 0.62, 0.32), (0.34, 0.26, 0.05), 0.02)

    def logo(self, mat, at, right, up, size):
        """The iron mark as flat geometry, cut from the path in logo.svg (y down, 100 units): one trapezoid per filled run between corner heights."""
        path = re.search(r' d="([^"]+)"', open(LOGO).read())[1]
        loops = [[tuple(map(float, p.split())) for p in re.split("[ML]", loop)[1:]] for loop in path.split("Z") if loop.strip()]
        edges = [(a, b) for loop in loops for a, b in zip(loop, loop[1:] + loop[:1])]
        levels = sorted({p[1] for loop in loops for p in loop})
        k = size / 100

        def put(x, y):
            return add(add(at, right, (x - 50) * k), up, (50 - y) * k)
        for y0, y1 in zip(levels, levels[1:]):
            runs = sorted([[a[0] + (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) for y in (y0, y1)]
                           for a, b in edges if min(a[1], b[1]) <= y0 and max(a[1], b[1]) >= y1], key=sum)
            for (l0, l1), (r0, r1) in zip(runs[::2], runs[1::2]):
                self.faces(mat, [(put(l1, y1), put(r1, y1), put(r0, y0), put(l0, y0))])

    # ---- walkable parts and glass
    def wall(self, name, lo, hi, mat="wall", merge=True):
        """A box crew walk on or against. It stays hidden as a collider (ShipInterior reads hidden meshes too, and a wreck shows
        them); what you see is the same box in the merged cabin mesh, one draw for all of them. merge=False: a visible part of its own."""
        size = [b - a for a, b in zip(lo, hi)]
        assert min(size) > 0, name
        sid = self.sub("BoxMesh", {"material": self.mat(mat), "size": vec(size)})
        self.walls.append(f'[node name="{self.uniq(name)}" type="MeshInstance3D" parent="Hull/Interior"]\n{"visible = false" if merge else "cast_shadow = 0"}\nposition = {vec(centre((lo, hi)))}\nmesh = SubResource("{sid}")\n')
        if merge:
            group, self.group = self.group, "Interior"
            self.box(mat + "_fit", centre((lo, hi)), size)
            self.group = group

    def pane(self, name, pts, inward, t=0.018):
        """A glass pane that also stops crew: its own convex mesh under Hull."""
        n = unit(cross(diff(pts[1], pts[0]), diff(pts[2], pts[0])))
        if dot(n, diff(inward, pts[0])) < 0:
            n = tuple(-v for v in n)
        self.glass.append((name, prism(pts, [add(p, n, t) for p in pts])))

    # ---- scene text
    def uniq(self, name):
        n, i = name, 1
        while n in self.names:
            i += 1
            n = f"{name}{i}"
        self.names.add(n)
        return n

    def sub(self, kind, props, sid=None):
        key = (kind, tuple(sorted(props.items())))
        if key not in self.sub_ids:
            self.sub_ids[key] = sid or f"s{len(self.subs)}"
            self.subs.append(f'[sub_resource type="{kind}" id="{self.sub_ids[key]}"]\n' + "\n".join(f"{k} = {v}" for k, v in props.items()) + "\n")
        return self.sub_ids[key]

    def standard(self, name, rgb, metallic=0.0, rough=0.5, emit=None, energy=1.0, alpha=None, sid=None):
        p = {"albedo_color": "Color({}, {}, {}, {})".format(*rgb, 1 if alpha is None else alpha), "metallic": metallic, "roughness": rough}
        if alpha is not None:
            p["transparency"] = 1
        if emit:
            p |= {"emission_enabled": "true", "emission": "Color({}, {}, {}, 1)".format(*emit), "emission_energy_multiplier": energy}
        self.mats[name] = ("StandardMaterial3D", p)
        if sid:
            p["resource_local_to_scene"] = "true"   # each ship dims its own strips
            self.sub("StandardMaterial3D", p, sid)

    def mat(self, name):
        return f'SubResource("{self.sub(*self.mats[name])}")'

    def script(self, name, script, pos, props=None, rot=None, paths=("Ship",), parent="."):
        self.used.add(script)
        props = dict(props or {})
        if script == "mfd":
            props.setdefault("ActiveDistanceM", 5.0)   # every live screen redraws dozens of 2D calls: only those in the same room
        if script in ("door", "airlock"):
            props["PanelMaterial"] = self.mat("hatch" if script == "airlock" else "wall")
        for p in paths:
            props.setdefault(p, 'NodePath("..")' if p == "Ship" else 'NodePath("../Hull")')
        head = f'[node name="{name}" type="Node3D" parent="{parent}"' + (f" node_paths={strings(paths)}" if paths else "") + "]"
        self.tail.append("\n".join([head, f"position = {vec(pos)}"] + ([f"rotation = {vec(rot)}"] if rot else []) + [f'script = ExtResource("{script}")']
                                   + [f"{k} = {v}" for k, v in props.items()]) + "\n")

    def lamp(self, name, pos, reach, energy=0.6):
        self.used.add("light")
        self.tail.append(f'[node name="{name}" type="OmniLight3D" parent="." node_paths=PackedStringArray("Ship")]\nposition = {vec(pos)}\nlight_color = Color(1, 0.9, 0.78, 1)\n'
                         f'light_energy = {energy}\nlight_specular = 0.0\nomni_range = {reach}\nscript = ExtResource("light")\nShip = NodePath("..")\nStrips = SubResource("strip_mat")\n')

    def probe(self, name, lo, hi):
        self.tail.append(f'[node name="{name}" type="ReflectionProbe" parent="."]\nposition = {vec(centre((lo, hi)))}\nsize = {vec([b - a for a, b in zip(lo, hi)])}\nbox_projection = true\ninterior = true\n')

    def text(self, name, text, pos, rot, height, rgb=(0.62, 0.63, 0.58), alpha=0.9):
        self.tail.append(f'[node name="{name}" type="Label3D" parent="."]\nposition = {vec(pos)}\nrotation = {vec(rot)}\npixel_size = {num(height / 96)}\ndouble_sided = false\ncast_shadow = 0\nshaded = true\n'
                         f'modulate = Color({rgb[0]}, {rgb[1]}, {rgb[2]}, {alpha})\noutline_size = 0\nfont_size = 128\ntext = "{text}"\n')

    def collider(self, name, lo, hi):
        sid = self.sub("BoxShape3D", {"size": vec([b - a for a, b in zip(lo, hi)])})
        self.shapes.append(f'[node name="{name}" type="CollisionShape3D" parent="."]\nposition = {vec(centre((lo, hi)))}\nshape = SubResource("{sid}")\n')

    def check(self, open_zones=()):
        """No exterior face may cut into a walkable compartment (zones shrunk by 5 cm); open_zones: roofed by their own canopy above sill height."""
        bad = set()
        for (group, mat), faces in self.parts.items():
            if group != "Exterior":
                continue
            for f in faces:
                for p in list(f) + [centre(f)] + [mix(centre(f), q, 0.5) for q in f]:
                    for z in self.data["cabin"]["zones"]:
                        top = dict(open_zones).get(z["id"], z["max"][1])
                        if all(z["min"][i] + 0.05 < p[i] < (top if i == 1 else z["max"][i]) - 0.05 for i in range(3)):
                            bad.add(f"{mat} cuts into {z['id']} near ({p[0]:.1f}, {p[1]:.1f}, {p[2]:.1f})")
        if bad:
            raise SystemExit("exterior parts inside the walkable space:\n  " + "\n  ".join(sorted(bad)[:20]))

    def write(self, spawn, moving=None):
        """moving: {group: (parent node, pivot)} for parts that turn; their faces are written relative to the pivot."""
        os.makedirs(self.models, exist_ok=True)
        ext, nodes, tris = [], [], 0
        for (group, mat), faces in sorted(self.parts.items()):
            parent, pivot = (moving or {}).get(group, (f"Fittings/{group}", (0, 0, 0)))
            file = f"{group.lower()}_{mat}"
            write_obj(f"{self.models}/{file}.obj", [tuple(diff(p, pivot) for p in f) for f in faces])
            tris += sum(len(f) - 2 for f in faces)
            ext.append(f'[ext_resource type="ArrayMesh" path="res://{self.models}/{file}.obj" id="o_{file}"]')
            shadow = "cast_shadow = 0\n" if group == "Interior" or self.mats[mat][0] == "StandardMaterial3D" else ""   # cabin detail sits in the hull's shade; lamps and paint cast none
            nodes.append(f'[node name="{self.uniq(group + "_" + mat)}" type="MeshInstance3D" parent="{parent}"]\n{shadow}material_override = {self.mat(mat)}\nmesh = ExtResource("o_{file}")\n')
        for name, faces in self.glass:
            write_obj(f"{self.models}/{name}.obj", faces)
            ext.append(f'[ext_resource type="ArrayMesh" path="res://{self.models}/{name}.obj" id="o_{name}"]')
            self.walls.append(f'[node name="{self.uniq(name)}" type="MeshInstance3D" parent="Hull/Exterior"]\ncast_shadow = 0\nmaterial_override = {self.mat("glass")}\nmesh = ExtResource("o_{name}")\n')
        self.used |= {"ctrl", "interior"}
        scripts = "".join(f'[ext_resource type="Script" path="res://{SCRIPTS[s]}.cs" id="{s}"]\n' for s in sorted(self.used))
        root = (f'[node name="{self.node}" type="RigidBody3D"]\ncan_sleep = false\ngravity_scale = 0.0\ncenter_of_mass_mode = 1\nlinear_damp_mode = 1\nangular_damp_mode = 1\n'
                f'script = ExtResource("ctrl")\nDefinitionPath = "res://Data/Ships/{self.id}.json"\n')
        groups = "".join(f'[node name="{n}" type="Node3D" parent="{p}"]\n\n' for n, p in (("Exterior", "Hull"), ("Interior", "Hull"), ("Fittings", "."), ("Exterior", "Fittings"), ("Interior", "Fittings")))
        hull = '[node name="Hull" type="Node3D" parent="." node_paths=PackedStringArray("SpawnPoint")]\nscript = ExtResource("interior")\nSpawnPoint = NodePath("SpawnPoint")\n'
        marker = f'[node name="SpawnPoint" type="Marker3D" parent="Hull"]\nposition = {vec(spawn)}\n'
        out = f"Scenes/Ships/{self.node}.tscn"
        with open(out, "w") as f:
            f.write("[gd_scene format=3]\n\n" + scripts + ext_resources() + "\n".join(ext) + "\n\n" + "\n".join(self.subs) + "\n"
                    + "\n".join([root] + self.shapes + [hull]) + "\n" + groups + "\n".join(self.walls + [marker] + self.tail + nodes))
        print(f"{out}: {len(self.walls)} walkable parts, {len(nodes)} merged meshes, {tris} triangles in them")
