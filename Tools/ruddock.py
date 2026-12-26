#!/usr/bin/env python3
"""Ruddock Yard's kit for its ship generators (ruddock_*.py): shaped geometry, the brand's materials, the scene file.

Geometry is collected per group and material and written as one .obj each, so a ship full of small parts stays cheap
to draw. Groups: "ext" (outside, checked against the walkable zones) and "int" (inside). Neither gets colliders; what
crew walk on or bump into are boxes under Hull (Ship.wall), as in petrel_scene.py.
"""
import json
import math
import os
from contextlib import contextmanager

import surfaces
from meshes import normal

# --------------------------------------------------------------------------------------------- vectors


def add3(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def sub3(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def mul3(a, k): return (a[0] * k, a[1] * k, a[2] * k)
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def length(a): return math.sqrt(dot(a, a))
def unit(a): return mul3(a, 1 / length(a))
def lerp(a, b, t): return tuple(p + (q - p) * t for p, q in zip(a, b))


def frame(axis):
    """Two unit vectors square to the axis."""
    w = unit(axis)
    u = unit(cross((0, 1, 0) if abs(w[1]) < 0.9 else (1, 0, 0), w))
    return u, cross(w, u), w


def euler(rx, ry, rz):
    """Godot's rotation order (YXZ), as a function on points."""
    cx, sx, cy, sy, cz, sz = math.cos(rx), math.sin(rx), math.cos(ry), math.sin(ry), math.cos(rz), math.sin(rz)

    def turn(p):
        x, y, z = p
        x, y = x * cz - y * sz, x * sz + y * cz
        y, z = y * cx - z * sx, y * sx + z * cx
        return (x * cy + z * sy, y, -x * sy + z * cy)
    return turn


# --------------------------------------------------------------------------------------------- geometry
class Shapes:
    def __init__(self):
        self.faces = {}          # (group, material) -> [[(point, normal), ...], ...]
        self.group = "ext"
        self._moves = []

    @contextmanager
    def at(self, pos=(0, 0, 0), rot=(0, 0, 0), scale=1.0):
        """Everything added inside is scaled, turned, then moved."""
        turn = euler(*rot)
        self._moves.append(lambda p: add3(turn(mul3(p, scale)), pos))
        yield
        self._moves.pop()

    @contextmanager
    def inside(self):
        self.group = "int"
        yield
        self.group = "ext"

    def add(self, m, faces, smooth=0.0, outward=True):
        """Convex faces; outward: turn them all to face away from their middle; smooth: shade across edges flatter than this (degrees)."""
        clean = []
        for f in faces:
            pts = [tuple(p) for p in f]
            for move in reversed(self._moves):
                pts = [move(p) for p in pts]
            pts = [p for i, p in enumerate(pts) if length(sub3(p, pts[i - 1])) > 1e-5]
            if len(pts) > 2 and (n := normal(tuple(pts))):
                clean.append((pts, tuple(n)))
        if not clean:
            return
        area = [max(length(cross(sub3(p[1], p[0]), sub3(p[2], p[0]))), 1e-9) for p, _ in clean]
        if outward:
            mids = [mul3([sum(q[i] for q in p) for i in range(3)], 1 / len(p)) for p, _ in clean]
            mid = mul3([sum(c[i] for c in mids) for i in range(3)], 1 / len(mids))
            if sum(a * dot(n, sub3(c, mid)) for (_, n), c, a in zip(clean, mids, area)) < 0:
                clean = [(p[::-1], mul3(n, -1)) for p, n in clean]
        out = self.faces.setdefault((self.group, m), [])
        if smooth <= 0:
            out += [[(p, n) for p in pts] for pts, n in clean]
            return
        limit = math.cos(math.radians(smooth))
        near = {}
        for (pts, n), a in zip(clean, area):
            for p in pts:
                near.setdefault(tuple(round(v, 4) for v in p), []).append((n, a))
        for pts, n in clean:
            face = []
            for p in pts:
                s = (0, 0, 0)
                for o, a in near[tuple(round(v, 4) for v in p)]:
                    if dot(o, n) >= limit:
                        s = add3(s, mul3(o, a))
                face.append((p, unit(s)))
            out.append(face)

    def loft(self, m, rings, caps=(True, True), closed=True, skip=(), smooth=0.0):
        """Skin through rings of equal length; skip: {(ring, side)} left open."""
        faces = []
        for k, (a, b) in enumerate(zip(rings, rings[1:])):
            n = len(a)
            faces += [(a[i], b[i], b[(i + 1) % n], a[(i + 1) % n]) for i in range(n if closed else n - 1) if (k, i) not in skip]
        if caps[0]:
            faces.append(tuple(rings[0]))
        if caps[1]:
            faces.append(tuple(rings[-1][::-1]))
        # faces of one loft agree with each other, so the vote in add() turns them together
        self.add(m, [f[::-1] for f in faces], smooth)

    def box(self, m, lo, hi, c=0.012):
        """A box with real chamfered edges (c = 0: sharp)."""
        lo, hi = [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]
        c = min(c, *[(b - a) * 0.3 for a, b in zip(lo, hi)])
        (x0, y0, z0), (x1, y1, z1) = lo, hi

        def ring(y, i):
            return [(x1 - i, y, z0 + c), (x1 - i, y, z1 - c), (x1 - c, y, z1 - i), (x0 + c, y, z1 - i),
                    (x0 + i, y, z1 - c), (x0 + i, y, z0 + c), (x0 + c, y, z0 + i), (x1 - c, y, z0 + i)]
        if c < 1e-4:
            b = lambda y: [(x1, y, z0), (x1, y, z1), (x0, y, z1), (x0, y, z0)]
            self.loft(m, [b(y0), b(y1)])
        else:
            self.loft(m, [ring(y0, c), ring(y0 + c, 0), ring(y1 - c, 0), ring(y1, c)])

    def cbox(self, m, center, size, c=0.012, rot=None):
        h = mul3(size, 0.5)
        if rot:
            with self.at(center, rot):
                self.box(m, mul3(h, -1), h, c)
        else:
            self.box(m, sub3(center, h), add3(center, h), c)

    def turned(self, m, p0, p1, profile, n=20, smooth=40.0):
        """A lathed part along p0 -> p1; profile: (distance from p0 in metres, radius)."""
        u, v, w = frame(sub3(p1, p0))
        rings = []
        for t, r in profile:
            c = add3(p0, mul3(w, t))
            rings.append([add3(c, add3(mul3(u, r * math.cos(k * math.tau / n)), mul3(v, r * math.sin(k * math.tau / n)))) for k in range(n)])
        self.loft(m, rings, (profile[0][1] > 1e-6, profile[-1][1] > 1e-6), smooth=smooth)

    def cyl(self, m, p0, p1, r, r1=None, n=14, c=0.0):
        """Cylinder or cone between two points; c: chamfered rims."""
        d, r1 = length(sub3(p1, p0)), r if r1 is None else r1
        c = min(c, d * 0.3)
        self.turned(m, p0, p1, [(0, r - c), (c, r), (d - c, r1), (d, r1 - c)] if c else [(0, r), (d, r1)], n)

    def tank(self, m, p0, p1, r, n=24, dome=0.6):
        """A pressure tank with domed ends between two points (overall length)."""
        d, h = length(sub3(p1, p0)), r * dome
        arc = [(h * (1 - math.cos(a * math.pi / 12)), r * math.sin(a * math.pi / 12)) for a in range(7)]
        self.turned(m, p0, p1, arc + [(d - t, q) for t, q in reversed(arc)], n)

    def ball(self, m, c, r, n=20):
        self.tank(m, sub3(c, (0, r, 0)), add3(c, (0, r, 0)), r, n, 1.0)

    def tube(self, m, pts, r, bend=0.08, n=8, caps=True):
        """A pipe through points, with rounded bends."""
        path = [pts[0]]
        for a, b, c in zip(pts, pts[1:], pts[2:]):
            d = min(bend, length(sub3(a, b)) * 0.45, length(sub3(c, b)) * 0.45)
            s, e = add3(b, mul3(unit(sub3(a, b)), d)), add3(b, mul3(unit(sub3(c, b)), d))
            path += [lerp(lerp(s, b, t), lerp(b, e, t), t) for t in (0, 0.25, 0.5, 0.75, 1)]
        path.append(pts[-1])
        path = [p for i, p in enumerate(path) if i == 0 or length(sub3(p, path[i - 1])) > 1e-4]
        u, _, w = frame(sub3(path[1], path[0]))
        rings = []
        for i, p in enumerate(path):
            t = unit(sub3(path[min(i + 1, len(path) - 1)], path[max(i - 1, 0)]))
            u = unit(sub3(u, mul3(t, dot(u, t))))
            v = cross(t, u)
            rings.append([add3(p, add3(mul3(u, r * math.cos(k * math.tau / n)), mul3(v, r * math.sin(k * math.tau / n)))) for k in range(n)])
        # the vote in add() needs a rough middle; a bent pipe has none, so orient by construction
        faces = [(a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]) for a, b in zip(rings, rings[1:]) for i in range(n)]
        if caps:
            faces += [tuple(rings[0][::-1]), tuple(rings[-1])]
        self.add(m, faces, 50.0, outward=False)

    def bars(self, m, lines, r=0.03, n=6):
        """Straight struts of a frame."""
        for a, b in lines:
            self.cyl(m, a, b, r, n=n)

    def ring(self, m, center, axis, radius, r, n=24, k=8):
        """A torus (coil, hoop, wheel)."""
        u, v, w = frame(axis)
        rings = []
        for i in range(n + 1):
            a = i * math.tau / n
            out = add3(mul3(u, math.cos(a)), mul3(v, math.sin(a)))
            rings.append([add3(center, add3(mul3(out, radius + r * math.cos(j * math.tau / k)), mul3(w, r * math.sin(j * math.tau / k)))) for j in range(k)])
        self.add(m, [(b[j], b[(j + 1) % k], a[(j + 1) % k], a[j]) for a, b in zip(rings, rings[1:]) for j in range(k)], 60.0, outward=False)

    def plate(self, m, quad, t=0.02, bolts=None, bolt_step=0.22):
        """A plate laid on a surface: quad counter-clockwise seen from outside; bolts: material of its fasteners."""
        nrm = tuple(normal(tuple(quad)))
        mid = mul3([sum(p[i] for p in quad) for i in range(3)], 1 / len(quad))
        size = min(length(sub3(p, mid)) for p in quad)
        c = min(0.012, t * 0.6)
        lift = lambda ring, h: [add3(p, mul3(nrm, h)) for p in ring]
        inner = [lerp(p, mid, c / size * 1.4) for p in quad]
        self.loft(m, [lift(quad, -0.01), lift(quad, t - c), lift(inner, t)], (False, True))
        if bolts:
            rim = [lerp(p, mid, 0.05 / size) for p in quad]
            for a, b in zip(rim, rim[1:] + rim[:1]):
                k = max(1, round(length(sub3(b, a)) / bolt_step))
                for i in range(k):
                    p = lerp(a, b, i / k)
                    self.cyl(bolts, add3(p, mul3(nrm, t - 0.004)), add3(p, mul3(nrm, t + 0.007)), 0.011, n=6)

    def hose(self, m, a, b, sag, r=0.02, n=6):
        """A slack hose or cable."""
        self.tube(m, [add3(lerp(a, b, t), (0, -4 * sag * t * (1 - t), 0)) for t in [i / 8 for i in range(9)]], r, 0.02, n)

    def triangles(self):
        return sum(len(f) - 2 for fs in self.faces.values() for f in fs)


def octagon(x0, x1, y0, y1, c, z, low=None):
    """A hull section at depth z with cut corners (low: the cut of the lower pair), from lower starboard round over the top."""
    b = c if low is None else low
    return [(x1, y0 + b, z), (x1, y1 - c, z), (x1 - c, y1, z), (x0 + c, y1, z), (x0, y1 - c, z), (x0, y0 + b, z), (x0 + b, y0, z), (x1 - b, y0, z)]


def cut(face, lo, hi):
    """Does a convex face reach inside the box?"""
    pts = face
    for i in range(3):
        for bound, sign in ((lo[i], 1), (hi[i], -1)):
            out = []
            for p, q in zip(pts, pts[1:] + pts[:1]):
                dp, dq = sign * (p[i] - bound), sign * (q[i] - bound)
                if dp > 0:
                    out.append(p)
                if dp * dq < 0:
                    out.append(lerp(p, q, dp / (dp - dq)))
            pts = out
            if len(pts) < 3:
                return False
    return True


# --------------------------------------------------------------------------------------------- the brand's materials
PAINT = {   # surfaces.params(): Ruddock Yard's putty hull, robin-red breast, mismatched repairs, pale green cabins
    "putty": dict(rgb=(0.55, 0.49, 0.38), rough=0.6, plate=(1.25, 0.8), fasteners=True, wear=0.6, grime=0.75),
    "robin": dict(rgb=(0.62, 0.17, 0.045), rough=0.55, plate=(1.25, 0.8), wear=0.65, grime=0.6),
    "umber": dict(rgb=(0.17, 0.15, 0.13), metallic=0.3, rough=0.55, wear=0.7, grime=0.6),
    "primer": dict(rgb=(0.30, 0.31, 0.31), rough=0.8, wear=0.4, grime=0.5),
    "teal": dict(rgb=(0.13, 0.27, 0.27), rough=0.6, wear=0.7, grime=0.6),
    "bare": dict(rgb=(0.52, 0.52, 0.51), metallic=0.85, rough=0.42, wear=0.5, grime=0.6),
    "tank": dict(rgb=(0.66, 0.65, 0.60), rough=0.45, wear=0.45, grime=0.8),
    "steel": dict(rgb=(0.36, 0.36, 0.37), metallic=0.8, rough=0.42, wear=0.5, grime=0.6),
    "dark": dict(rgb=(0.045, 0.045, 0.05), metallic=0.2, rough=0.6, wear=0.35, grime=0.4),
    "copper": dict(rgb=(0.55, 0.27, 0.13), metallic=0.9, rough=0.4, wear=0.2, grime=0.7),
    "burnt": dict(rgb=(0.20, 0.16, 0.14), metallic=0.9, rough=0.45, wear=0.3, grime=0.8),
    "fin": dict(rgb=(0.10, 0.10, 0.11), metallic=0.4, rough=0.7, plate=(0.12, 3.0), seam=0.01, wear=0.25, grime=0.4),
    "hazard": dict(rgb=(0.72, 0.42, 0.04), rough=0.6, wear=0.7, grime=0.6),
    "foil": dict(rgb=(0.80, 0.62, 0.32), metallic=0.8, rough=0.7, wear=0.0, grime=0.3, tile="foil"),
    "rubber": dict(rgb=(0.035, 0.035, 0.035), rough=1.0, wear=0.0, grime=0.3, tile="rubber"),
    "tread": dict(rgb=(0.85, 0.80, 0.72), metallic=0.5, rough=0.9, plate=(1.2, 1.2), wear=0.4, grime=0.8, tile="tread"),
    "grating": dict(rgb=(1.0, 0.95, 0.88), metallic=0.6, rough=0.9, wear=0.3, grime=0.6, tile="grating"),
    "sage": dict(rgb=(0.36, 0.42, 0.33), rough=0.6, plate=(0.95, 0.7), fasteners=True, seam=0.004, wear=0.4, grime=0.5),
    "cream": dict(rgb=(0.60, 0.55, 0.43), rough=0.6, plate=(1.1, 0.7), seam=0.004, fasteners=True, wear=0.3, grime=0.45),
    "ply": dict(rgb=(0.40, 0.24, 0.115), rough=0.65, wear=0.0, grime=0.5),
    "leather": dict(rgb=(0.26, 0.115, 0.05), rough=0.6, wear=0.0, grime=0.4, tile="leather"),
    "quilt": dict(rgb=(0.42, 0.11, 0.055), rough=1.0, wear=0.0, grime=0.2, tile="fabric"),
    "wool": dict(rgb=(0.56, 0.51, 0.40), rough=1.0, wear=0.0, grime=0.25, tile="fabric"),
    "canvas": dict(rgb=(0.20, 0.21, 0.12), rough=1.0, wear=0.0, grime=0.5, tile="fabric"),
}
PLAIN = {   # StandardMaterial3D: glass, glows, prints
    "glass": dict(rgb=(0.55, 0.65, 0.62), metallic=0.6, rough=0.04, alpha=0.07),
    "print": dict(rgb=(0.09, 0.075, 0.06), rough=0.8),
    "chalk": dict(rgb=(0.72, 0.68, 0.58), rough=0.8),
    "enamel": dict(rgb=(0.10, 0.20, 0.34), rough=0.25),
    "leaf": dict(rgb=(0.10, 0.26, 0.05), rough=0.7),
    "paper": dict(rgb=(0.70, 0.64, 0.50), rough=0.95),
    "lamp": dict(rgb=(0.9, 0.85, 0.75), emit=(1, 0.86, 0.64), energy=3.0),
    "flood": dict(rgb=(0.9, 0.9, 0.9), emit=(1, 0.96, 0.88), energy=5.0),
    "red_lamp": dict(rgb=(0.6, 0.05, 0.04), emit=(1, 0.10, 0.06), energy=3.0),
    "green_lamp": dict(rgb=(0.05, 0.5, 0.15), emit=(0.15, 1, 0.35), energy=3.0),
    "amber_lamp": dict(rgb=(0.7, 0.4, 0.05), emit=(1, 0.55, 0.1), energy=2.0),
    "dial": dict(rgb=(0.7, 0.66, 0.52), rough=0.4, emit=(1, 0.8, 0.45), energy=0.35),
    "plume": dict(rgb=(0.05, 0.05, 0.05), emit=(0.45, 0.72, 1), energy=5.0),
}

LOGO = '[ext_resource type="Texture2D" path="res://Assets/Branding/Manufacturers/ruddock/logo.png" id="logo"]\n'
SCRIPTS = {
    "ctrl": "Gameplay/Ships/ShipController", "interior": "Gameplay/Ships/ShipInterior", "seat": "Gameplay/Interaction/PilotSeat",
    "mfd": "Presentation/Cockpit/CockpitMfd", "caution": "Presentation/Cockpit/MasterCaution", "repair": "Gameplay/Interaction/RepairPanel",
    "breaches": "Gameplay/Ships/CabinBreaches", "light": "Presentation/Cockpit/CabinLighting", "airlock": "Gameplay/Interaction/Airlock",
    "door": "Gameplay/Interaction/Door", "extinguisher": "Gameplay/Interaction/ExtinguisherStation", "fires": "Gameplay/Ships/CabinFires",
    "airlock_panel": "Gameplay/Interaction/AirlockPanel", "cargo": "Gameplay/Interaction/CargoAccess", "locker": "Gameplay/Interaction/SuitLocker",
    "fleet": "Gameplay/Interaction/FleetConsole", "gauge": "Gameplay/Ships/Brands/Ruddock/NeedleGauge",
}
# Screens: cream print on warm black in an umber frame, like the dials beside them. Cabin light: old warm lamps.
SCREEN = {"Tint": "Color(0.9, 0.87, 0.74, 1)", "Background": "Color(0.035, 0.03, 0.022, 1)", "Bezel": "Color(0.17, 0.15, 0.13, 1)"}
CABIN = "Color(1, 0.88, 0.72, 1)"


def vec(v): return f"Vector3({v[0]:.5g}, {v[1]:.5g}, {v[2]:.5g})"


class Ship(Shapes):
    """One ship scene: call wall/node/... to fill it, then write()."""

    def __init__(self, name, data):
        super().__init__()
        self.name, self.data = name, data
        self.definition = json.load(open(f"Data/Ships/{data}.json"))
        self.subs, self.ids, self.nodes, self.tail, self.names, self.scripts = [], {}, [], [], {}, {"ctrl", "interior"}
        self.walls = []

    def sub(self, kind, props):
        key = (kind, tuple(props.items()))
        if key not in self.ids:
            self.ids[key] = f"s{len(self.subs)}"
            self.subs.append(f'[sub_resource type="{kind}" id="{self.ids[key]}"]\n' + "".join(f"{k} = {v}\n" for k, v in props.items()))
        return f'SubResource("{self.ids[key]}")'

    def material(self, m, form="free_form"):
        if m == "strip":
            return 'SubResource("strip_mat")'
        if m in PAINT:
            p = surfaces.params(**PAINT[m], **({form: True} if form else {}))
            if PAINT[m].get("tile") in ("leather", "fabric", "rubber"):
                del p["shader_parameter/map_color"]      # nearly black photographs: keep their relief, take our colour
            return self.sub("ShaderMaterial", p)
        p = PLAIN[m]
        props = {"albedo_color": "Color({}, {}, {}, {})".format(*p["rgb"], p.get("alpha", 1)), "metallic": p.get("metallic", 0.0), "roughness": p.get("rough", 0.5)}
        if "alpha" in p:
            props["transparency"] = 1
        if "emit" in p:
            props |= {"emission_enabled": "true", "emission": "Color({}, {}, {}, 1)".format(*p["emit"]), "emission_energy_multiplier": p["energy"]}
        return self.sub("StandardMaterial3D", props)

    def uniq(self, name):
        self.names[name] = self.names.get(name, 0) + 1
        return name if self.names[name] == 1 else f"{name}{self.names[name]}"

    def wall(self, name, lo, hi, m, hidden=False):
        """A box crew walk on or bump into, seen and solid (hidden: solid only, where shaped geometry shows the surface)."""
        lo, hi = [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]
        self.walls.append((name, lo, hi))
        mesh = self.sub("BoxMesh", {"material": self.material(m, None), "size": vec(sub3(hi, lo))})
        self.nodes.append(f'[node name="{self.uniq(name)}" type="MeshInstance3D" parent="Hull"]\nposition = {vec(mul3(add3(lo, hi), 0.5))}\ncast_shadow = 0\n'      # the skin outside already shades it
                          + ("visible = false\n" if hidden else "") + f"mesh = {mesh}\n")

    def text(self, text, pos, height, rot=(0, 0, 0), m="print"):
        """Painted lettering facing local +Z."""
        mesh = self.sub("TextMesh", {"material": self.material(m), "text": json.dumps(text), "font_size": 48, "pixel_size": f"{height / 34:.5g}", "depth": 0.002, "curve_step": 4.0})
        self.nodes.append(f'[node name="{self.uniq("Marking")}" type="MeshInstance3D" parent="Fittings"]\nposition = {vec(pos)}\nrotation = {vec(rot)}\ncast_shadow = 0\nmesh = {mesh}\n')

    def logo(self, pos, size, rot=(0, 0, 0)):
        """The robin, stencilled on a surface facing local +Z."""
        paint = self.sub("StandardMaterial3D", {"transparency": 1, "albedo_texture": 'ExtResource("logo")', "roughness": 0.8})
        mesh = self.sub("QuadMesh", {"material": paint, "size": f"Vector2({size}, {size})"})
        self.nodes.append(f'[node name="{self.uniq("Logo")}" type="MeshInstance3D" parent="Fittings"]\nposition = {vec(pos)}\nrotation = {vec(rot)}\ncast_shadow = 0\nmesh = {mesh}\n')

    def node(self, name, script, pos=None, rot=None, links=None, **props):
        """A scripted node on the ship root; links: exported node references."""
        self.scripts.add(script)
        props = SCREEN | props if script == "mfd" else props
        links = {"Ship": ".."} if links is None else links
        head = f' node_paths=PackedStringArray({", ".join(json.dumps(k) for k in links)})' if links else ""
        kind = "OmniLight3D" if script == "light" else "Node3D"
        body = [f'[node name="{name}" type="{kind}" parent="."{head}]']
        body += [f"position = {vec(pos)}"] if pos else []
        body += [f"rotation = {vec(rot)}"] if rot else []
        body += [f"{k} = {v}" for k, v in props.items() if k.islower()]
        body += [f'script = ExtResource("{script}")'] + [f'{k} = NodePath("{v}")' for k, v in links.items()]
        body += [f"{k} = {v}" for k, v in props.items() if not k.islower()]
        self.tail.append("\n".join(body) + "\n")

    def lamp(self, name, pos, reach, energy=0.6):
        """A cabin light that follows the ship's condition."""
        self.node(name, "light", pos, light_color=CABIN, light_energy=energy, omni_range=reach, Normal=CABIN, Strips='SubResource("strip_mat")')

    def glow(self, name, pos, reach, energy, rgb=(1, 0.75, 0.45)):
        """A small fixed light."""
        self.tail.append(f'[node name="{name}" type="OmniLight3D" parent="."]\nposition = {vec(pos)}\nlight_color = Color({rgb[0]}, {rgb[1]}, {rgb[2]}, 1)\n'
                         f'light_energy = {energy}\nomni_range = {reach}\n')

    def work_light(self, name, pos, rot, reach, energy, angle=45):
        """A lamp outside, shining along its local -Z."""
        self.tail.append(f'[node name="{name}" type="SpotLight3D" parent="."]\nposition = {vec(pos)}\nrotation = {vec(rot)}\nlight_color = Color(1, 0.94, 0.84, 1)\n'
                         f'light_energy = {energy}\nspot_range = {reach}\nspot_angle = {angle}\n')

    def probe(self, name, lo, hi):
        self.tail.append(f'[node name="{name}" type="ReflectionProbe" parent="."]\nposition = {vec(mul3(add3(lo, hi), 0.5))}\nsize = {vec(sub3(hi, lo))}\n'
                         f'box_projection = true\ninterior = true\nambient_mode = 0\n')

    def check(self):
        """No outside part may cut into a walkable compartment (zones shrunk by 5 cm)."""
        bad = set()
        for z in self.definition["cabin"]["zones"]:
            lo, hi = [v + 0.05 for v in z["min"]], [v - 0.05 for v in z["max"]]
            for (group, m), faces in self.faces.items():
                if group == "ext":
                    bad |= {f"{m} at {tuple(round(v, 2) for v in f[0][0])} cuts into {z['id']}" for f in faces if cut([p for p, _ in f], lo, hi)}
        if bad:
            raise SystemExit("exterior parts inside the walkable space:\n  " + "\n  ".join(sorted(bad)))

    def walkable(self, spawn, goals, deck):
        """Crew (0.6 m wide, 1.8 m tall) can walk from the spawn point to each (x, z) on this deck, all doors open."""
        step, r = 0.05, 0.3
        low = [(lo, hi) for _, lo, hi in self.walls if lo[1] < deck + 1.8 and hi[1] > deck + 0.3]
        free = lambda i, k: all(math.hypot(max(lo[0] - i * step, 0, i * step - hi[0]), max(lo[2] - k * step, 0, k * step - hi[2])) >= r - 1e-6 for lo, hi in low)
        cell = lambda x, z: (round(x / step), round(z / step))
        seen, queue = {cell(spawn[0], spawn[2])}, [cell(spawn[0], spawn[2])]
        for i, k in queue:
            for n in ((i + 1, k), (i - 1, k), (i, k + 1), (i, k - 1)):
                if n not in seen and max(map(abs, n)) < 25 / step and free(*n):
                    seen.add(n)
                    queue.append(n)
        if missing := [g for g in goals if cell(*g) not in seen]:
            raise SystemExit(f"crew can't walk from the spawn point to {missing}")

    def write(self, spawn, solids):
        """solids: (name, lo, hi) boxes the ship collides with in space."""
        self.check()
        folder = f"Assets/Models/{self.name.lower()}"
        os.makedirs(folder, exist_ok=True)
        ext = f'[ext_resource type="Script" path="res://{{}}.cs" id="{{}}"]\n'
        head = "".join(ext.format(SCRIPTS[s], s) for s in sorted(self.scripts)) + surfaces.ext_resources() + LOGO
        for (group, m), faces in sorted(self.faces.items()):
            part = f"{group}_{m}"
            write_obj(f"{folder}/{part}.obj", faces)
            head += f'[ext_resource type="ArrayMesh" path="res://{folder}/{part}.obj" id="o_{part}"]\n'
            shadow = "cast_shadow = 0\n" if m == "glass" or m.endswith("lamp") or m in ("strip", "flood", "plume") else ""
            self.nodes.append(f'[node name="{part.title().replace("_", "")}" type="MeshInstance3D" parent="Fittings"]\n{shadow}material_override = {self.material(m)}\nmesh = ExtResource("o_{part}")\n')
        root = (f'[node name="{self.name}" type="RigidBody3D"]\ncan_sleep = false\ngravity_scale = 0.0\ncenter_of_mass_mode = 1\nlinear_damp_mode = 1\nangular_damp_mode = 1\n'
                f'script = ExtResource("ctrl")\nDefinitionPath = "res://Data/Ships/{self.data}.json"\n')
        for name, lo, hi in solids:
            root += f'\n[node name="{name}" type="CollisionShape3D" parent="."]\nposition = {vec(mul3(add3(lo, hi), 0.5))}\nshape = {self.sub("BoxShape3D", {"size": vec(sub3(hi, lo))})}\n'
        root += ('\n[node name="Hull" type="Node3D" parent="." node_paths=PackedStringArray("SpawnPoint")]\nscript = ExtResource("interior")\nSpawnPoint = NodePath("SpawnPoint")\n'
                 '\n[node name="Fittings" type="Node3D" parent="."]\n'
                 f'\n[node name="SpawnPoint" type="Marker3D" parent="Hull"]\nposition = {vec(spawn)}\n')
        strip = ('[sub_resource type="StandardMaterial3D" id="strip_mat"]\nresource_local_to_scene = true\nalbedo_color = Color(0.9, 0.85, 0.7, 1)\nemission_enabled = true\n'
                 'emission = Color(1, 0.9, 0.75, 1)\nemission_energy_multiplier = 1.5\n')
        path = f"Scenes/Ships/{self.name}.tscn"
        with open(path, "w") as f:
            f.write(f'[gd_scene load_steps={head.count("[ext_resource") + len(self.subs) + 2} format=3]\n\n' + "\n".join([head, strip, *self.subs, root, *self.nodes, *self.tail]))
        print(f"{path}: {len(self.walls)} walls, {len(self.faces)} merged meshes, {self.triangles()} triangles")


def write_obj(path, faces):
    """Faces with a normal per corner; shared points and normals are written once."""
    v, vn, out = {}, {}, []
    for f in faces:
        ids = [(v.setdefault("{:.4f} {:.4f} {:.4f}".format(*p), len(v) + 1), vn.setdefault("{:.3f} {:.3f} {:.3f}".format(*n), len(vn) + 1)) for p, n in f]
        out.append("f " + " ".join(f"{a}//{b}" for a, b in ids))
    with open(path, "w") as file:
        file.write("\n".join(["v " + p for p in v] + ["vn " + n for n in vn] + out) + "\n")


if __name__ == "__main__":
    # Self-check: closed parts face outward, bent pipes too, and the cut test tells inside from outside.
    for expected, make in ((24, lambda s: s.box("dark", (-1, -1, -1), (1, 2, 3))), (2.1, lambda s: s.tank("dark", (0, 0, 0), (0, 0, 3), 0.5)),
                           (2.4, lambda s: s.cyl("dark", (0, 0, 0), (0, 0, 3), 0.5, c=0.01)),
                           (0.115, lambda s: s.tube("dark", [(0, 0, 0), (1, 0, 0), (1, 1, 0), (1, 1, 2)], 0.1)), (0.74, lambda s: s.ring("dark", (0, 0, 0), (0, 1, 0), 1, 0.2))):
        s = Shapes()
        make(s)
        volume = sum(dot(f[0][0], cross(f[i][0], f[i + 1][0])) / 6 for f in s.faces["ext", "dark"] for i in range(1, len(f) - 1))
        assert abs(volume / expected - 1) < 0.1, (volume, expected)
    assert cut([(-5, 0, -5), (5, 0, -5), (0, 0, 9)], (-1, -1, -1), (1, 1, 1))
    assert not cut([(-5, 2, -5), (5, 2, -5), (0, 2, 9)], (-1, -1, -1), (1, 1, 1))
    print("ok")
