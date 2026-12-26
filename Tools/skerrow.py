#!/usr/bin/env python3
"""Skerrow Speedworks: the brand's shapes, colours and scene writer, shared by its ship generators (skerrow_squall.py, skerrow_courant.py).

Three things carry the look: a needle hull as one smooth loft whose livery, glass and openings are cut out of the same
surface (split), engines on wishbones well clear of it (nacelle, blade), and blades that all lean forward.
Self-check: python3 Tools/skerrow.py
"""
import math
import os

import surfaces
from kestrel_detail import arc_block, box, circle, cyl, mirrored, moved, ring, side, solid, tube, turned  # noqa: F401 (used by the ships)
from meshes import normal

BRAND = "res://Assets/Branding/Manufacturers/skerrow"
TEAL, WHITE, CITRON, GRAPHITE = (0.055, 0.40, 0.46), (0.91, 0.92, 0.90), (0.85, 0.88, 0.13), (0.25, 0.26, 0.27)   # sRGB
MATERIALS = {   # built surfaces, by name; the fittings use them free-form, the walked boxes as boxes
    "teal": dict(rgb=TEAL, metallic=0.25, rough=0.26, plate=(1.9, 1.1), seam=0.004, wear=0.18, grime=0.2),
    "white": dict(rgb=WHITE, metallic=0.0, rough=0.28, plate=(1.9, 1.1), seam=0.004, wear=0.2, grime=0.25),
    "citron": dict(rgb=CITRON, metallic=0.0, rough=0.32, wear=0.25, grime=0.2),
    "graphite": dict(rgb=GRAPHITE, metallic=0.35, rough=0.42, plate=(0.9, 0.5), seam=0.004, fasteners=True, wear=0.35, grime=0.3),
    "dark": dict(rgb=(0.07, 0.072, 0.076), metallic=0.2, rough=0.65, wear=0.1),
    "trim": dict(rgb=(0.33, 0.34, 0.35), metallic=0.6, rough=0.4),
    "metal": dict(rgb=(0.68, 0.67, 0.65), metallic=0.95, rough=0.3),
    "heat": dict(rgb=(0.56, 0.46, 0.40), metallic=0.95, rough=0.36, grime=0.5),      # tempered nozzle alloy
    "copper": dict(rgb=(0.78, 0.50, 0.33), metallic=0.95, rough=0.32, grime=0.3),
    "radiator": dict(rgb=(0.17, 0.175, 0.185), metallic=0.5, rough=0.5, plate=(0.3, 0.12), seam=0.003, wear=0.15),
    "foil": dict(rgb=(0.86, 0.72, 0.45), metallic=0.8, rough=0.5, wear=0.0, grime=0.2, tile="foil"),
    "pad": dict(rgb=(0.24, 0.56, 0.60), rough=0.9, wear=0.0, grime=0.2, tile="fabric"),
    "leather": dict(rgb=(0.40, 0.41, 0.42), rough=0.62, wear=0.0, grime=0.2),
    "rubber": dict(rgb=(0.30, 0.30, 0.31), rough=0.8, wear=0.0, tile="rubber"),
    "red": dict(rgb=(0.62, 0.05, 0.04), rough=0.45),
    "liner": dict(rgb=(0.62, 0.65, 0.65), metallic=0.0, rough=0.5, plate=(0.85, 0.66), seam=0.004, fasteners=True, wear=0.15, grime=0.25),
    "deck": dict(rgb=(0.8, 0.82, 0.84), metallic=0.35, rough=0.85, wear=0.2, grime=0.5, tile="tread"),
}


def _std(rgb, metallic=0.0, rough=0.5, emit=None, energy=1.0, alpha=None):
    p = {"albedo_color": "Color({}, {}, {}, {})".format(*rgb, 1 if alpha is None else alpha), "metallic": metallic, "roughness": rough}
    if alpha is not None:
        p["transparency"] = 1
    if emit:
        p |= {"emission_enabled": "true", "emission": "Color({}, {}, {}, 1)".format(*emit), "emission_energy_multiplier": energy}
    return p


PLAIN = {
    "glass": _std((0.05, 0.22, 0.25), 0.8, 0.05, alpha=0.62) | {"cull_mode": 0},         # seen from outside only: tinted
    "glass_in": _std((0.25, 0.45, 0.48), 0.2, 0.03, alpha=0.05) | {"cull_mode": 0},       # and from inside: nearly clear
    "plume": _std((0.05, 0.05, 0.05), 0.2, 0.4, (0.35, 0.85, 1.0), 7.0),
    "screen": _std((0.01, 0.03, 0.03), 0.2, 0.3, (0.2, 0.75, 0.7), 0.5),
    "lamp_white": _std((0.9, 0.9, 0.9), 0.0, 0.5, (1.0, 0.96, 0.88), 3.0),
    "lamp_red": _std((0.8, 0.1, 0.1), 0.0, 0.5, (1.0, 0.12, 0.08), 3.0),
    "lamp_green": _std((0.1, 0.8, 0.3), 0.0, 0.5, (0.2, 1.0, 0.4), 3.0),
    "lamp_citron": _std((0.6, 0.7, 0.1), 0.0, 0.5, (0.75, 0.9, 0.08), 1.6),
}


# --- surfaces: faces whose points carry their own normal, so curved hulls shade smoothly ------------------------------

def smooth(faces, crease=40.0):
    """Faces as [(point, normal), ...]: normals are averaged across edges flatter than the crease angle."""
    if faces and isinstance(faces[0][0][0], (tuple, list)):
        return faces
    limit = math.cos(math.radians(crease))
    known, at = [], {}
    for f in faces:
        n = normal(tuple(f))
        if n is None:
            continue
        k = len(known)
        known.append((f, n))
        for p in f:
            at.setdefault(tuple(round(v, 4) for v in p), []).append(k)
    out = []
    for f, n in known:
        g = []
        for p in f:
            s = [0.0, 0.0, 0.0]
            for k in at[tuple(round(v, 4) for v in p)]:
                m = known[k][1]
                if sum(a * b for a, b in zip(n, m)) >= limit:
                    s = [a + b for a, b in zip(s, m)]
            size = math.hypot(*s) or 1.0
            g.append((tuple(p), tuple(v / size for v in s)))
        out.append(g)
    return out


def split(faces, planes):
    """(inside, outside) of the convex region where a*x + b*y + c*z <= d for every plane (a, b, c, d)."""
    inside, outside = [], []
    for f in smooth(faces):
        rest = f
        for a, b, c, d in planes:
            dist = [a * p[0] + b * p[1] + c * p[2] - d for p, _ in rest]
            if max(dist) <= 1e-7:
                continue
            if min(dist) >= -1e-7:
                outside.append(rest)
                rest = None
                break
            keep, cut = [], []
            for i, (v, dv) in enumerate(zip(rest, dist)):
                w, dw = rest[(i + 1) % len(rest)], dist[(i + 1) % len(rest)]
                (keep if dv <= 0 else cut).append(v)
                if (dv <= 0) != (dw <= 0):
                    t = dv / (dv - dw)
                    m = tuple(tuple(x + t * (y - x) for x, y in zip(v[k], w[k])) for k in (0, 1))
                    keep.append(m)
                    cut.append(m)
            if len(cut) > 2:
                outside.append(cut)
            rest = keep
            if len(rest) < 3:
                rest = None
                break
        if rest:
            inside.append(rest)
    return inside, outside


def region(x0=-99, x1=99, y0=-99, y1=99, z0=-99, z1=99):
    return [(-1, 0, 0, -x0), (1, 0, 0, x1), (0, -1, 0, -y0), (0, 1, 0, y1), (0, 0, -1, -z0), (0, 0, 1, z1)]


def grown(faces, d):
    """The same surface moved out along its normals (negative: in)."""
    return [[(tuple(a + d * b for a, b in zip(p, n)), n) for p, n in f] for f in smooth(faces)]


def outlined(faces, planes, gap=0.012):
    """(gap line, plate, rest): a flush panel with its joint, cut out along the planes."""
    inside, rest = split(faces, planes)
    plate, line = split(inside, [(a, b, c, d - gap * math.hypot(a, b, c)) for a, b, c, d in planes])
    return line, plate, rest


def both_sides(faces):
    return smooth(faces) + flipped(faces)


def flipped(faces):
    return [[(p, tuple(-v for v in n)) for p, n in reversed(f)] for f in smooth(faces)]


def mirror(faces):
    if faces and isinstance(faces[0][0][0], (tuple, list)):
        return [[((-p[0], p[1], p[2]), (-n[0], n[1], n[2])) for p, n in reversed(f)] for f in faces]
    return mirrored(faces)


# --- shapes ---------------------------------------------------------------------------------------------------------

class Hull:
    """A smooth body through stations (z, widest y, half width, top y, bottom y, squareness), running from tail to nose."""

    def __init__(self, stations, rings=64, segments=56):
        self.stations = sorted(stations, key=lambda s: -s[0])
        self.segments = segments
        z0, z1 = self.stations[0][0], self.stations[-1][0]
        zs = sorted({z0 + (z1 - z0) * i / rings for i in range(rings + 1)} | {s[0] for s in self.stations}, reverse=True)
        self.faces = smooth(solid([self.section(z) for z in zs]))

    def at(self, z):
        """Station values at z: a monotone cubic through the given ones, so nothing bulges between them."""
        s = self.stations
        i = max(0, min(len(s) - 2, next((k for k in range(len(s) - 1) if s[k + 1][0] <= z), len(s) - 2)))
        h = s[i + 1][0] - s[i][0]
        t = (z - s[i][0]) / h
        out = []
        for k in range(1, 6):
            def slope(j):
                return (s[j + 1][k] - s[j][k]) / (s[j + 1][0] - s[j][0])

            def tangent(j):
                if j == 0 or j == len(s) - 1:
                    return slope(min(j, len(s) - 2))
                a, b = slope(j - 1), slope(j)
                return 0.0 if a * b <= 0 else 2 * a * b / (a + b)
            a, b, ma, mb = s[i][k], s[i + 1][k], tangent(i) * h, tangent(i + 1) * h
            out.append((2 * t**3 - 3 * t**2 + 1) * a + (t**3 - 2 * t**2 + t) * ma + (3 * t**2 - 2 * t**3) * b + (t**3 - t**2) * mb)
        return out

    def section(self, z):
        y, w, top, bottom, e = self.at(z)
        pts = []
        for i in range(self.segments):
            c, s = math.cos(math.tau * i / self.segments), math.sin(math.tau * i / self.segments)
            pts.append((w * math.copysign(abs(c) ** (2 / e), c), y + (top - y if s > 0 else y - bottom) * math.copysign(abs(s) ** (2 / e), s), z))
        return pts

    def x(self, y, z):
        """Half width of the hull at a height."""
        yc, w, top, bottom, e = self.at(z)
        t = (y - yc) / (top - yc) if y > yc else (yc - y) / (yc - bottom)
        return w * max(0.0, 1 - min(1.0, t) ** e) ** (1 / e)

    def top(self, z):
        return self.at(z)[2]


def lathe(profile, x=0.0, y=0.0, n=40, a0=0.0, a1=math.tau):
    """A surface of revolution through (z, r) points around Z: it faces outward where the profile runs forward (-Z), inward where aft."""
    out = []
    for (za, ra), (zb, rb) in zip(profile, profile[1:]):
        for i in range(n):
            t, u = a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n
            out.append(tuple((x + r * math.cos(w), y + r * math.sin(w), z) for z, r, w in ((za, ra, t), (zb, rb, t), (zb, rb, u), (za, ra, u))))
    return out


def foil(lead, trail, thick, up, n=9):
    """A wing section from its leading to its trailing edge point; up is the unit direction across its thickness."""
    pts = []
    for sgn in (1, -1):
        for i in range(n):
            t = i / n if sgn > 0 else 1 - i / n
            h = thick * 5 * (0.2969 * math.sqrt(t) - 0.126 * t - 0.3516 * t * t + 0.2843 * t**3 - 0.1036 * t**4)
            pts.append(tuple(a + (b - a) * t + sgn * h * u for a, b, u in zip(lead, trail, up)))
    return pts


def blade(root, tip, up, steps=6, curve=0.0):
    """A blade from root to tip, each (lead point, trail point, thickness); curve bows it forward between them."""
    rows = []
    for i in range(steps + 1):
        t = i / steps
        bow = -curve * 4 * t * (1 - t)
        lead, trail = ([a + (b - a) * t for a, b in zip(root[k], tip[k])] for k in (0, 1))
        lead[2] += bow
        trail[2] += bow
        rows.append(foil(lead, trail, root[2] + (tip[2] - root[2]) * t, up))
    return solid(rows)


def oriented(faces, origin, yaw=0.0, pitch=0.0):
    """Built at the origin facing +Z, then pitched (about X), yawed (about Y) and moved."""
    cy, sy, cp, sp = math.cos(yaw), math.sin(yaw), math.cos(pitch), math.sin(pitch)

    def go(p):
        x, y, z = p
        y, z = y * cp - z * sp, y * sp + z * cp
        x, z = x * cy + z * sy, -x * sy + z * cy
        return (x + origin[0], y + origin[1], z + origin[2])
    return [tuple(go(p) for p in f) for f in faces]


# --- a ship ---------------------------------------------------------------------------------------------------------

S, X, I = "Hull", "Hull/Exterior", "Hull/Interior"
ALONG_Z, ALONG_X = (math.pi / 2, 0, 0), (0, 0, math.pi / 2)
SCRIPTS = {
    "ctrl": "Gameplay/Ships/ShipController.cs", "interior": "Gameplay/Ships/ShipInterior.cs", "seat": "Gameplay/Interaction/PilotSeat.cs",
    "mfd": "Presentation/Cockpit/CockpitMfd.cs", "repair": "Gameplay/Interaction/RepairPanel.cs", "breaches": "Gameplay/Ships/CabinBreaches.cs",
    "light": "Presentation/Cockpit/CabinLighting.cs", "airlock": "Gameplay/Interaction/Airlock.cs", "door": "Gameplay/Interaction/Door.cs",
    "extinguisher": "Gameplay/Interaction/ExtinguisherStation.cs", "fires": "Gameplay/Ships/CabinFires.cs", "cargo": "Gameplay/Interaction/CargoAccess.cs",
    "lockpanel": "Gameplay/Interaction/AirlockPanel.cs", "locker": "Gameplay/Interaction/SuitLocker.cs", "hud": "Presentation/Diegetic/CanopyHud.cs",
    "caution": "Presentation/Cockpit/MasterCaution.cs", "fleet": "Gameplay/Interaction/FleetConsole.cs",
    "splits": "Gameplay/Ships/Brands/Skerrow/SplitBoard.cs",
}
# Displays: aqua on deep teal in graphite frames (citron would read as the amber caution colour). Cabin light a little cooler than Halden's.
AQUA, DEEP, FRAME, CABIN = "Color(0.4, 0.95, 0.9, 1)", "Color(0.004, 0.03, 0.034, 1)", "Color(0.25, 0.255, 0.27, 1)", "Color(0.95, 0.98, 1, 1)"
LOOK = {"mfd": {"Tint": AQUA, "Background": DEEP, "Bezel": FRAME, "Typeface": 'SubResource("leaning_mono")'}, "hud": {"Tint": AQUA, "Bezel": FRAME},
        "splits": {"Tint": AQUA, "Background": DEEP}, "light": {"Normal": CABIN}}
FONT = ('[sub_resource type="SystemFont" id="mono"]\nfont_names = PackedStringArray("JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace")\n\n'
        '[sub_resource type="FontVariation" id="leaning_mono"]\nbase_font = SubResource("mono")\nvariation_transform = Transform2D(1, 0.18, 0, 1, 0, 0)\n')
STRIP = ('[sub_resource type="StandardMaterial3D" id="strip_mat"]\nresource_local_to_scene = true\nalbedo_color = Color(0.9, 0.9, 0.85, 1)\n'
         'emission_enabled = true\nemission = Color(1, 0.94, 0.84, 1)\nemission_energy_multiplier = 1.5\n')


def vec(v):
    return "Vector3({:.5g}, {:.5g}, {:.5g})".format(*v)


class Ship:
    def __init__(self, name, model_id):
        self.name, self.id = name, model_id
        self.models = f"Assets/Models/{model_id}"
        self.scene = f"Scenes/Ships/{name}.tscn"
        self.parts, self.subs, self.nodes, self.tail, self.names, self.boxes = {}, {}, [], [], set(), []
        self.textures = {}

    # fittings: one merged mesh per group and material
    def add(self, group, material, faces, both=False):
        faces = smooth(faces)
        self.parts.setdefault((group, material), []).extend(faces + (mirror(faces) if both else []))

    def sub(self, kind, props):
        key = (kind, tuple(props.items()))
        return self.subs.setdefault(key, f"s{len(self.subs)}")

    def material(self, name, free_form):
        if name == "strip":
            return "strip_mat"
        if name in PLAIN:
            return self.sub("StandardMaterial3D", PLAIN[name])
        return self.sub("ShaderMaterial", surfaces.params(**MATERIALS[name], free_form=free_form))

    def unique(self, name):
        n, i = name, 1
        while n in self.names:
            i += 1
            n = f"{name}{i}"
        self.names.add(n)
        return n

    def span(self, parent, name, lo, hi, material="liner"):
        """A walked (colliding) box between two corners; material None: the collider only, where a shaped fitting is what you see."""
        lo, hi = [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]
        self.boxes.append((parent, name, lo, hi))
        props = {"size": vec([b - a for a, b in zip(lo, hi)])}
        if material:
            props["material"] = f'SubResource("{self.material(material, False)}")'
        if material == "strip":
            props["resource_local_to_scene"] = "true"
        mesh = self.sub("BoxMesh", props)
        self.nodes.append(f'[node name="{self.unique(name)}" type="MeshInstance3D" parent="{parent}"]\nposition = {vec([(a + b) / 2 for a, b in zip(lo, hi)])}\n'
                          + ("" if material else "visible = false\n") + f'mesh = SubResource("{mesh}")\n')

    def script(self, name, script, pos, props=None, rot=None, paths=None, kind="Node3D"):
        paths = {"Ship": ".."} if paths is None else paths
        if script in ("door", "airlock"):       # panels in the brand's paint; "panel" names another
            props = dict(props or {})
            props["PanelMaterial"] = f'SubResource("{self.material(props.pop("panel", "white" if script == "door" else "teal"), False)}")'
        if script in LOOK:
            props = LOOK[script] | (props or {})
        linked = f' node_paths=PackedStringArray({", ".join(chr(34) + p + chr(34) for p in paths)})' if paths else ""
        lines = [f'[node name="{name}" type="{kind}" parent="."{linked}]', f"position = {vec(pos)}"]
        if rot:
            lines.append(f"rotation = {vec(rot)}")
        lines.append(f'script = ExtResource("{script}")')
        lines += [f'{k} = NodePath("{v}")' for k, v in paths.items()] + [f"{k} = {v}" for k, v in (props or {}).items()]
        self.tail.append("\n".join(lines) + "\n")

    def light(self, name, pos, reach, energy=0.7, strips=False):
        self.script(name, "light", pos, {"light_color": CABIN, "light_energy": energy, "omni_range": reach, "light_specular": 0.15}
                    | ({"Strips": 'SubResource("strip_mat")'} if strips else {}), kind="OmniLight3D")

    def probe(self, name, lo, hi):
        self.tail.append(f'[node name="{name}" type="ReflectionProbe" parent="."]\nposition = {vec([(a + b) / 2 for a, b in zip(lo, hi)])}\nsize = {vec([b - a for a, b in zip(lo, hi)])}\n'
                         'interior = true\nambient_mode = 2\nambient_color = Color(1, 0.95, 0.88, 1)\nambient_color_energy = 0.08\n')

    def decal(self, picture, pos, out, up, width, height, depth=0.5, far=120):
        """Paint on the shell: a picture projected against out (the surface's outward direction), its top towards up."""
        f = [-v for v in out]
        right = [f[1] * up[2] - f[2] * up[1], f[2] * up[0] - f[0] * up[2], f[0] * up[1] - f[1] * up[0]]
        down = [right[1] * out[2] - right[2] * out[1], right[2] * out[0] - right[0] * out[2], right[0] * out[1] - right[1] * out[0]]
        tid = self.textures.setdefault(f"{BRAND}/{picture}.png", f"p_{picture}")
        cells = [v for row in zip(right, out, down) for v in row]
        self.tail.append(f'[node name="{self.unique("Paint")}" type="Decal" parent="Fittings"]\n'
                         f'transform = Transform3D({", ".join(f"{v:.5g}" for v in (*cells, *pos))})\nsize = {vec((width, depth, height))}\n'
                         f'texture_albedo = ExtResource("{tid}")\nupper_fade = 0.05\nlower_fade = 0.05\nnormal_fade = 0.3\ndistance_fade_enabled = true\ndistance_fade_begin = {far}.0\n')

    def label(self, text, pos, yaw, size, rgb="0.72, 0.8, 0.1", far=12, pitch=0.0):
        text = text.replace("\n", "\\n")
        self.tail.append(f'[node name="{self.unique("Label")}" type="Label3D" parent="Fittings"]\nposition = {vec(pos)}\nrotation = {vec((pitch, math.radians(yaw), 0))}\n'
                         f'visibility_range_end = {far}.0\ncast_shadow = 0\npixel_size = {size / 64:.6f}\nshaded = true\ndouble_sided = false\nalpha_cut = 1\n'
                         f'modulate = Color({rgb}, 1)\ntext = "{text}"\nfont_size = 64\noutline_size = 0\n')

    def check(self, zones, glazed):
        """No exterior part may reach into a compartment (5 cm tolerance); glazed(point) names the space the canopy closes off itself."""
        bad = set()

        def test(name, lo, hi):
            for z in zones:
                if all(lo[i] < z["max"][i] - 0.05 and hi[i] > z["min"][i] + 0.05 for i in range(3)):
                    bad.add(f"{name} cuts into {z['id']} near {[round(v, 2) for v in lo]}")
        for parent, name, lo, hi in self.boxes:
            if parent == X:
                test(name, lo, hi)
        for (group, material), faces in self.parts.items():
            if group == "ext":
                for f in faces:
                    if not all(glazed(p) for p, _ in f):
                        test(f"{group}/{material}", *([fn(p[i] for p, _ in f) for i in range(3)] for fn in (min, max)))
        if bad:
            raise SystemExit("exterior parts inside the walkable space:\n  " + "\n  ".join(sorted(bad)[:20]))

    def write(self, data, spawn, shapes):
        os.makedirs(self.models, exist_ok=True)
        meshes, triangles = [], 0
        for (group, material), faces in sorted(self.parts.items()):
            path = f"{self.models}/{group}_{material}.obj"
            triangles += write_obj(path, faces)
            meshes.append(f'[ext_resource type="ArrayMesh" path="res://{path}" id="{group}_{material}"]')
            extra = "" if group == "ext" and material in ("teal", "white", "graphite", "radiator", "citron") else "cast_shadow = 0\n"
            if group != "ext":
                extra += "visibility_range_end = 60.0\n"
            self.nodes.append(f'[node name="{group.capitalize()}{material.title().replace("_", "")}" type="MeshInstance3D" parent="Fittings"]\nmesh = ExtResource("{group}_{material}")\n'
                              f'material_override = SubResource("{self.material(material, True)}")\n{extra}')
        root = (f'[node name="{self.name}" type="RigidBody3D"]\ncan_sleep = false\ngravity_scale = 0.0\ncenter_of_mass_mode = 1\nlinear_damp_mode = 1\nangular_damp_mode = 1\n'
                f'script = ExtResource("ctrl")\nDefinitionPath = "res://{data}"\n')
        for name, lo, hi in shapes:
            shape = self.sub("BoxShape3D", {"size": vec([b - a for a, b in zip(lo, hi)])})
            root += f'\n[node name="{name}" type="CollisionShape3D" parent="."]\nposition = {vec([(a + b) / 2 for a, b in zip(lo, hi)])}\nshape = SubResource("{shape}")\n'
        root += ('\n[node name="Hull" type="Node3D" parent="." node_paths=PackedStringArray("SpawnPoint")]\nscript = ExtResource("interior")\nSpawnPoint = NodePath("SpawnPoint")\n'
                 '\n[node name="Exterior" type="Node3D" parent="Hull"]\n\n[node name="Interior" type="Node3D" parent="Hull"]\n'
                 f'\n[node name="SpawnPoint" type="Marker3D" parent="Hull"]\nposition = {vec(spawn)}\n\n[node name="Fittings" type="Node3D" parent="."]\n')
        subs = "\n".join(f'[sub_resource type="{kind}" id="{sid}"]\n' + "\n".join(f"{k} = {v}" for k, v in props) + "\n" for (kind, props), sid in self.subs.items())
        body = root + "\n" + "\n".join(self.nodes) + "\n" + "\n".join(self.tail)
        ext = [f'[ext_resource type="Script" path="res://{p}" id="{i}"]' for i, p in SCRIPTS.items()] + surfaces.ext_resources().splitlines() + meshes
        ext += [f'[ext_resource type="Texture2D" path="{p}" id="{i}"]' for p, i in self.textures.items()]
        used = [line for line in ext if f'ExtResource("{line.split(chr(34))[-2]}")' in subs + body]
        with open(self.scene, "w") as f:
            f.write("[gd_scene format=3]\n\n" + "\n".join(used) + "\n\n" + STRIP + "\n" + FONT + "\n" + subs + "\n" + body)
        print(f"{self.scene}: {len(self.boxes)} walked boxes, {len(meshes)} merged meshes, {triangles} triangles in them")


def write_obj(path, faces):
    out, k, triangles = [], 0, 0
    for f in faces:
        out += ["v {:.4f} {:.4f} {:.4f}".format(*p) for p, _ in f] + ["vn {:.4f} {:.4f} {:.4f}".format(*n) for _, n in f]
        out.append("f " + " ".join(f"{k + i + 1}//{k + i + 1}" for i in range(len(f))))
        k += len(f)
        triangles += len(f) - 2
    with open(path, "w") as file:
        file.write("\n".join(out) + "\n")
    return triangles


# --- parts both ships carry -----------------------------------------------------------------------------------------

def nacelle(ship, x, y, z, k=1.0, both=True):
    """A Slipstream drive in its pod: ogive, cooling slot, two-tone cowl, open coil bay, petals, bell. z is the ogive's tip, k the scale (6 m long at 1)."""
    def turn(profile, n=48):
        return lathe([(z + a * k, r * k) for a, r in reversed(profile)], x, y, n)

    def add(material, faces):
        ship.add("ext", material, faces, both)
    nose = turn([(0.0, 0.004), (0.05, 0.12), (0.18, 0.27), (0.45, 0.46), (0.8, 0.63), (1.2, 0.78), (1.55, 0.865)])
    tip, nose = split(nose, region(z1=z + 0.42 * k))
    add("citron", tip)
    add("white", nose)
    add("dark", turn([(1.55, 0.865), (1.56, 0.74), (1.72, 0.74), (1.73, 0.9)]))
    for i in range(24):     # vanes across the cooling slot
        a = math.tau * i / 24
        add("metal", box(x + 0.80 * k * math.cos(a), y + 0.80 * k * math.sin(a), z + 1.64 * k, 0.03 * k, 0.03 * k, 0.17 * k, 0.004))
    cowl = smooth(turn([(1.73, 0.9), (1.78, 0.93), (2.3, 0.985), (3.0, 1.0), (3.6, 0.975), (3.98, 0.925), (4.0, 0.9)], 64))
    # The livery sweeps forward over the cowl: a white collar, a citron line, then teal
    fore, aft = split(cowl, [(0, 0.35, 1, z + 2.35 * k + 0.35 * y)])
    line, aft = split(aft, [(0, 0.35, 1, z + 2.47 * k + 0.35 * y)])
    seam, aft = split(aft, region(z0=z + 3.1 * k, z1=z + 3.115 * k))
    add("white", fore), add("citron", line), add("dark", seam), add("teal", aft)
    add("dark", turn([(4.0, 0.9), (4.01, 0.7), (4.95, 0.7), (4.96, 0.86)]))
    for a in (4.12, 4.32, 4.52, 4.72):      # field coils
        add("copper", turn([(a, 0.7), (a + 0.01, 0.815), (a + 0.05, 0.835), (a + 0.09, 0.815), (a + 0.1, 0.7)], 40))
    for i in range(10):     # tie rods and feed lines over them
        a = math.tau * (i + 0.5) / 10
        c, s = math.cos(a), math.sin(a)
        add("metal" if i % 2 else "trim", tube([(x + 0.875 * k * c, y + 0.875 * k * s, z + 3.95 * k), (x + 0.875 * k * c, y + 0.875 * k * s, z + 5.0 * k)], (0.03 if i % 2 else 0.045) * k, 8))
    petals = 12
    for i in range(petals):
        a, b = math.tau * (i + 0.03) / petals, math.tau * (i + 0.97) / petals
        add("graphite", lathe([(z + p * k, r * k) for p, r in ((5.62, 0.70), (5.6, 0.735), (5.3, 0.82), (4.96, 0.875), (4.94, 0.82))], x, y, 4, a, b))
        add("dark", lathe([(z + 4.94 * k, 0.8 * k), (z + 5.62 * k, 0.70 * k)], x, y, 4, a, b))
    # Bell: ribbed outside, glowing throat inside
    add("heat", turn([(5.3, 0.50), (5.5, 0.56), (5.75, 0.62), (6.0, 0.655)]))
    add("heat", lathe([(z + p * k, r * k) for p, r in ((5.25, 0.40), (5.5, 0.53), (5.75, 0.595), (6.0, 0.63))], x, y, 40))
    for a in (5.68, 5.8, 5.92):
        add("metal", ring(x, y, z + a * k, (0.625 + (a - 5.68) * 0.13) * k, 0.025 * k, 0.03 * k, 40))
    add("metal", ring(x, y, z + 6.0 * k, 0.67 * k, 0.03 * k, 0.045 * k, 40))
    add("plume", cyl(x, y, z + 5.3 * k, 0.44 * k, 0.02, n=32))
    add("copper", ring(x, y, z + 5.36 * k, 0.47 * k, 0.05 * k, 0.07 * k, 32))


def seat(ship, x, y, z, yaw=0.0):
    """A racing shell: y is the cushion's top, z its middle; the occupant faces -Z, turned by yaw."""
    def add(material, faces):
        ship.add("int", material, oriented(faces, (x, y, z), yaw))
    shell = [side(0.44, -0.30, 0.30, -0.08, 0.95, 0.10), side(0.40, -0.33, 0.33, -0.10, 0.98, 0.10), side(0.34, -0.31, 0.31, -0.08, 0.95, 0.10)]
    add("graphite", solid(shell))
    for s in (-1, 1):       # one bolster each side: deep at the hip, cut away at the elbow, deep again at the shoulder and head
        for rows in (((-0.10, 0.54), (0.08, 0.52), (0.24, 0.32), (0.38, 0.16), (0.52, 0.22), (0.66, 0.24), (0.74, 0.12)), ((0.76, 0.10), (0.80, 0.20), (0.90, 0.20), (0.97, 0.08))):
            x0 = 0.275 if rows[0][0] < 0 else 0.175
            add("graphite", solid([[(s * x0, y, 0.38), (s * (x0 + 0.055), y, 0.38), (s * (x0 + 0.055), y, 0.36 - d + 0.02), (s * (x0 + 0.035), y, 0.36 - d), (s * x0, y, 0.36 - d + 0.03)] for y, d in rows]))
    add("graphite", solid([side(0.40, -0.31, 0.31, -0.13, -0.05, 0.03), side(-0.24, -0.29, 0.29, -0.11, -0.03, 0.03), side(-0.29, -0.26, 0.26, -0.10, -0.05, 0.02)]))
    for y0, y1, w in ((0.04, 0.20, 0.25), (0.22, 0.38, 0.25), (0.40, 0.56, 0.255), (0.58, 0.70, 0.25)):
        add("leather", solid([side(0.35, -w, w, y0, y1, 0.03), side(0.30, -w, w, y0, y1, 0.03), side(0.275, -w + 0.04, w - 0.04, y0 + 0.03, y1 - 0.03, 0.03)]))
    add("leather", solid([side(0.35, -0.16, 0.16, 0.74, 0.93, 0.04), side(0.28, -0.15, 0.15, 0.75, 0.92, 0.04), side(0.255, -0.11, 0.11, 0.78, 0.89, 0.03)]))
    for z0, z1 in ((0.10, 0.31), (-0.09, 0.09), (-0.27, -0.10)):
        add("leather", box(0, -0.025, (z0 + z1) / 2, 0.52, 0.055, z1 - z0, 0.022))
    for s in (-1, 1):
        add("citron", tube([(s * 0.262, 0.03, 0.30), (s * 0.262, 0.70, 0.30)], 0.005, 6) + tube([(s * 0.265, 0.004, 0.3), (s * 0.265, 0.004, -0.26)], 0.005, 6))
        add("citron", solid([[(s * a - 0.024, b, c), (s * a + 0.024, b, c), (s * a + 0.024, b, c + 0.006), (s * a - 0.024, b, c + 0.006)]
                             for a, b, c in ((0.11, 0.74, 0.31), (0.11, 0.66, 0.268), (0.07, 0.30, 0.268), (0.03, 0.10, 0.262))]))
        add("citron", box(s * 0.15, 0.03, 0.12, 0.24, 0.006, 0.045, 0.002))
        add("metal", box(s * 0.095, 0.48, 0.262, 0.06, 0.045, 0.014, 0.004))
    add("metal", cyl(0, 0.085, 0.245, 0.036, 0.02, "z", 16))
    add("red", cyl(0, 0.085, 0.232, 0.02, 0.012, "z", 12))


def switches(ship, x, y, z, columns, rows, dx, dz):
    """Toggles on a level panel; some are guarded."""
    for i in range(columns):
        for j in range(rows):
            px, pz = x + (i - (columns - 1) / 2) * dx, z + (j - (rows - 1) / 2) * dz
            ship.add("int", "metal", cyl(px, y + 0.004, pz, 0.009, 0.01, "y", 8) + tube([(px, y, pz), (px, y + 0.026, pz + (0.008 if (i + j) % 2 else -0.008))], 0.0035, 5))
            if (i * 2 + j) % 5 == 0:
                ship.add("int", "citron", box(px, y + 0.022, pz - 0.014, 0.02, 0.03, 0.006, 0.002))


def pads(ship, s, wall, z0, z1, rows, columns, thick=0.045):
    """Quilted wall padding with a citron piping line between the rows; s: +1 starboard."""
    e = 0.010
    faces = []
    for y0, y1 in rows:
        for i in range(columns):
            w = (z1 - z0) / columns
            a, b = z0 + i * w, z0 + (i + 1) * w

            def row(x, m):
                return [(x, y0 + m, a + m), (x, y0 + m, b - m), (x, y1 - m, b - m), (x, y1 - m, a + m)]
            faces += solid([row(wall, e), row(wall - thick * 0.55, e), row(wall - thick, e + 0.035)], (False, True))
    ship.add("int", "pad", faces if s > 0 else mirrored(faces))
    for y0, _ in rows[1:]:
        line = tube([(wall - 0.012, y0, z0 + 0.02), (wall - 0.012, y0, z1 - 0.02)], 0.005, 6)
        ship.add("int", "citron", line if s > 0 else mirrored(line))


def quad_rcs(ship, x, y, z, both=True):
    """A thruster cluster on a flank: a flat faired block with nozzles up, down, out, fore and aft."""
    ship.add("ext", "graphite", solid([side(z + 0.34, x - 0.12, x + 0.0, y - 0.07, y + 0.07, 0.03), side(z + 0.13, x - 0.12, x + 0.10, y - 0.13, y + 0.13, 0.04),
                                       side(z - 0.13, x - 0.12, x + 0.10, y - 0.13, y + 0.13, 0.04), side(z - 0.34, x - 0.12, x + 0.0, y - 0.07, y + 0.07, 0.03)]), both)
    for dx, dy, dz in ((0.03, 0.14, 0), (0.03, -0.14, 0), (0.11, 0, 0)):
        axis = "x" if dx > 0.1 else "y"
        ship.add("ext", "heat", cyl(x + dx, y + dy, z + dz, 0.05, 0.05, axis, 16), both)
        ship.add("ext", "dark", cyl(x + dx * (1.25 if axis == "x" else 1), y + dy * 1.19, z, 0.038, 0.006, axis, 16), both)


if __name__ == "__main__":
    # Self-check: a split loses no surface, keeps each side on its side, and a loft closes around its own section.
    def area(faces):
        total = 0.0
        for f in faces:
            p = [q for q, _ in f]
            for a, b in zip(p[1:], p[2:]):
                u, v = [m - n for m, n in zip(a, p[0])], [m - n for m, n in zip(b, p[0])]
                total += 0.5 * math.hypot(u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        return total
    h = Hull([(3, 0, 0.5, 0.5, -0.5, 2), (0, 0, 1, 1.2, -1, 4), (-3, 0, 0.1, 0.1, -0.1, 2)])
    a, b = split(h.faces, region(x0=0.2, y0=-0.3, z1=1.1))
    assert a and b and abs(area(a) + area(b) - area(h.faces)) < 1e-6
    assert all(p[0] >= 0.2 - 1e-6 and p[1] >= -0.3 - 1e-6 and p[2] <= 1.1 + 1e-6 for f in a for p, _ in f)
    assert abs(h.x(0.0, 0.0) - 1) < 1e-6 and abs(max(p[1] for p in h.section(0)) - 1.2) < 1e-6
    out = smooth(lathe([(1, 0.5), (0, 0.5)]))
    assert all(sum(n[i] * p[i] for i in (0, 1)) > 0 for f in out for p, n in f), "a profile running forward faces outward"
    print("ok")
