#!/usr/bin/env python3
"""Generates Scenes/Stations/Highport.tscn: the station's hangar, corridor, operations room, lift,
observation deck and concourse wing, plus its outer hull skin and interior detail.

Run from the repo root: python3 Tools/highport_scene.py

Station frame: +X starboard, +Y up, the hangar mouth opens toward +Z; Veyra lies toward -Z.
All gameplay nodes (DockingPort, HangarDoor, Lift, TradeTerminal, StationLife, ...) and every
existing mesh keep their name and place. Geometry under Hull is walkable collision (ShipInterior,
MeshColliders), so the self-check at the bottom proves the outer skin stays out of the walkable
spaces, the hangar approach and the observation window view.
"""
import json
import math

import highport_detail
import surfaces

OUT = "Scenes/Stations/Highport.tscn"

# --------------------------------------------------------------------------------------------- sub-resources
subs = []
sub_ids = {}


def sub(kind, props):
    key = (kind, tuple(sorted(props.items())))
    if key in sub_ids:
        return sub_ids[key]
    sid = f"s{len(subs)}"
    sub_ids[key] = sid
    body = "\n".join(f"{k} = {v}" for k, v in props.items())
    subs.append(f'[sub_resource type="{kind}" id="{sid}"]\n{body}\n')
    return sid


def col(r, g, b, a=1.0):
    return f"Color({r}, {g}, {b}, {a})"


M, ROUND = {}, {}     # material by name: for boxes, for cylinders


def paint(name, r, g, b, metallic=0.5, rough=0.6, emit=None, energy=1.0, alpha=None, unshaded=False, **surface):
    """Plain material for lights and glass; everything solid is a worn built surface (surfaces.py), one per mesh shape."""
    if emit is None and alpha is None and not unshaded:
        for rp in (False, True):
            (ROUND if rp else M)[name] = f'SubResource("{sub("ShaderMaterial", surfaces.params((r, g, b), metallic, rough, round_part=rp, **surface))}")'
        return
    p = {"albedo_color": col(r, g, b, 1.0 if alpha is None else alpha), "metallic": metallic, "roughness": rough}
    if alpha is not None:
        p["transparency"] = 1
    if emit:
        p["emission_enabled"] = "true"
        p["emission"] = col(*emit)
        p["emission_energy_multiplier"] = energy
    if unshaded:
        p["shading_mode"] = 0
    M[name] = f'SubResource("{sub("StandardMaterial3D", p)}")'


paint("trim", 0.17, 0.19, 0.22, 0.75, 0.42)
paint("armor", 0.36, 0.38, 0.41, 0.25, 0.50, plate=(4.0, 2.6), fasteners=True, bevel=0.03, seam=0.012)
paint("dark", 0.07, 0.08, 0.10, 0.55, 0.60)
paint("white", 0.72, 0.74, 0.76, 0.0, 0.5, plate=(2.4, 1.2), seam=0.01)
paint("hazard", 0.86, 0.62, 0.12, 0.15, 0.75)
paint("pad", 0.85, 0.62, 0.15, 0.20, 0.80)
paint("radiator", 0.45, 0.30, 0.20, 0.70, 0.35)
paint("solar", 0.8, 0.85, 1.0, 0.3, 0.3, tile="solar", wear=0, grime=0.1)
paint("crate", 0.36, 0.40, 0.30, 0.10, 0.80)
paint("crate2", 0.50, 0.33, 0.18, 0.10, 0.80)
paint("fabric", 0.7, 0.95, 1.15, 0.0, 0.95, tile="fabric", wear=0, grime=0.2, bevel=0.03)
paint("glass", 0.55, 0.70, 0.80, 0.90, 0.05, alpha=0.12)
paint("button", 0.30, 0.85, 1.0, 0.0, 0.4, unshaded=True)
paint("hull", 0.52, 0.53, 0.54, 0.15, 0.48, plate=(4.8, 3.2), fasteners=True, wear=0.4, grime=0.6, seam=0.014)
paint("panel", 0.47, 0.48, 0.48, 0.0, 0.55, plate=(1.2, 2.4), fasteners=True, wear=0.2, grime=0.35, seam=0.005)
paint("deck", 0.95, 0.96, 0.98, 0.4, 0.85, plate=(2.0, 2.0), wear=0.2, grime=0.6, tile="tread")
paint("hangar_wall", 0.44, 0.45, 0.45, 0.05, 0.6, plate=(5.0, 4.6), wear=0.2, grime=0.5, seam=0.012)
paint("hangar_ceiling", 0.30, 0.31, 0.32, 0.1, 0.7, plate=(5.0, 5.0), wear=0.1, grime=0.5, seam=0.012)
paint("hangar_floor", 0.27, 0.28, 0.29, 0.1, 0.62, plate=(4.0, 6.0), wear=0.35, grime=0.75, seam=0.012)
paint("pad_deck", 0.17, 0.18, 0.19, 0.1, 0.7, plate=(4.0, 3.0), wear=0.3, grime=0.7, seam=0.012)
paint("screen", 0.012, 0.03, 0.036, 0.0, 0.35, emit=(0.10, 0.32, 0.38), energy=0.12)
paint("diffuser", 0.6, 0.6, 0.58, 0.0, 0.6, emit=(1.0, 0.94, 0.84), energy=1.0)
paint("strip", 0.4, 0.4, 0.39, 0.0, 0.6, emit=(1.0, 0.93, 0.82), energy=0.8)
paint("light_warm", 1.0, 0.92, 0.78, 0.0, 0.5, emit=(1.0, 0.88, 0.70), energy=1.1)
paint("light_cyan", 0.5, 0.6, 0.65, 0.0, 0.5, emit=(0.62, 0.82, 0.92), energy=0.9)
paint("light_red", 1.0, 0.15, 0.10, 0.0, 0.5, emit=(1.0, 0.15, 0.10), energy=2.0)
paint("light_green", 0.20, 1.0, 0.40, 0.0, 0.5, emit=(0.20, 1.0, 0.40), energy=2.0)
paint("light_cool", 0.72, 0.86, 1.0, 0.0, 0.5, emit=(0.80, 0.90, 1.0), energy=0.9)
paint("window_dim", 1.0, 0.82, 0.58, 0.0, 0.5, emit=(1.0, 0.78, 0.52), energy=0.4)
paint("ring_plate", 0.40, 0.43, 0.47, 0.25, 0.45, plate=(2.0, 1.2), fasteners=True, seam=0.01, bevel=0.03)
paint("ring_frame", 0.14, 0.16, 0.19, 0.80, 0.35)
paint("accent", 0.58, 0.20, 0.12, 0.35, 0.55)
paint("solar_cell", 0.8, 0.85, 1.0, 0.3, 0.3, tile="solar", wear=0, grime=0.1)
paint("thruster", 0.02, 0.02, 0.03, 0.90, 0.20)
paint("tank", 0.55, 0.58, 0.62, 0.85, 0.30)
paint("pipe", 0.20, 0.22, 0.25, 0.80, 0.35)
paint("rail", 0.35, 0.38, 0.42, 0.85, 0.30)
paint("rubber", 0.35, 0.35, 0.35, 0.0, 0.95, tile="rubber", wear=0)

# --------------------------------------------------------------------------------------------- node helpers
nodes = []
names = set()
count = {"n": 0}
skin_boxes = []      # (name, lo, hi) outer hull parts: must stay out of the zones below
detail_boxes = []    # interior trim parts


def uniq(name):
    n, i = name, 1
    while n in names:
        i += 1
        n = f"{name}_{i}"
    names.add(n)
    return n


def vec(v):
    return f"Vector3({v[0]:.4g}, {v[1]:.4g}, {v[2]:.4g})"


def mesh_node(parent, name, mesh_id, pos, rot=None):
    count["n"] += 1
    lines = [f'[node name="{uniq(name)}" type="MeshInstance3D" parent="{parent}"]']
    if pos != (0, 0, 0):
        lines.append(f"position = {vec(pos)}")
    if rot:
        lines.append(f"rotation = {vec(rot)}")
    lines.append(f'mesh = SubResource("{mesh_id}")')
    nodes.append("\n".join(lines) + "\n")


def box(parent, name, center, size, m, rot=None):
    sid = sub("BoxMesh", {"material": M[m], "size": vec(size)})
    mesh_node(parent, name, sid, center, rot)


def span(parent, name, lo, hi, m):
    lo, hi = [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]
    center = [(a + b) / 2 for a, b in zip(lo, hi)]
    size = [b - a for a, b in zip(lo, hi)]
    box(parent, name, center, size, m)


def cyl(parent, name, center, radius, height, m, rot=None, top=None, segments=16):
    sid = sub("CylinderMesh", {
        "material": ROUND.get(m, M[m]),
        "top_radius": f"{radius if top is None else top:.4g}",
        "bottom_radius": f"{radius:.4g}",
        "height": f"{height:.4g}",
        "radial_segments": segments,
    })
    mesh_node(parent, name, sid, center, rot)


def label_node(parent, text, pos, yaw, size=0.006, font=64, color=(0.55, 0.9, 1.0)):
    count["n"] += 1
    lines = [f'[node name="{uniq("Label_" + text.replace(" ", "_"))}" type="Label3D" parent="{parent}"]',
             f"position = {vec(pos)}"]
    if yaw:
        lines.append(f"rotation = {vec((0, yaw, 0))}")
    lines += [f"pixel_size = {size}", f"modulate = {col(*color, 1.0)}", f"font_size = {font}", "outline_size = 0",
              f'text = "{text}"']
    nodes.append("\n".join(lines) + "\n")


def _rot_mat(rot):
    rx, ry, rz = rot or (0.0, 0.0, 0.0)
    cx, sx = math.cos(rx), math.sin(rx)
    cy, sy = math.cos(ry), math.sin(ry)
    cz, sz = math.cos(rz), math.sin(rz)
    Rx = ((1, 0, 0), (0, cx, -sx), (0, sx, cx))
    Ry = ((cy, 0, sy), (0, 1, 0), (-sy, 0, cy))
    Rz = ((cz, -sz, 0), (sz, cz, 0), (0, 0, 1))

    def mul(a, b):
        return tuple(tuple(sum(a[i][k] * b[k][j] for k in range(3)) for j in range(3)) for i in range(3))
    return mul(Ry, mul(Rx, Rz))


def rot_bounds(center, size, rot):
    R = _rot_mat(rot)
    h = [s / 2 for s in size]
    lo, hi = [1e9, 1e9, 1e9], [-1e9, -1e9, -1e9]
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                v = [sx * h[0], sy * h[1], sz * h[2]]
                p = [center[i] + sum(R[i][j] * v[j] for j in range(3)) for i in range(3)]
                for i in range(3):
                    lo[i] = min(lo[i], p[i])
                    hi[i] = max(hi[i], p[i])
    return lo, hi


def skin_rot(name, center, size, m, rot=None):
    box(SKIN, name, center, size, m, rot)
    lo, hi = rot_bounds(center, size, rot)
    skin_boxes.append((name, lo, hi))


def detail_rot(name, center, size, m, rot=None):
    box(DETAIL, name, center, size, m, rot)
    lo, hi = rot_bounds(center, size, rot)
    detail_boxes.append((name, lo, hi))


HULL = "Hull"
SKIN = "Hull/Exterior"
DETAIL = "Hull/Detail"


def skin(name, lo, hi, m):
    span(SKIN, name, lo, hi, m)
    skin_boxes.append((name, [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]))


def detail(name, lo, hi, m):
    span(DETAIL, name, lo, hi, m)
    detail_boxes.append((name, [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]))


def skin_cyl(name, center, radius, height, m, rot=None, top=None, segments=12):
    cyl(SKIN, name, center, radius, height, m, rot, top, segments)
    r = max(radius, radius if top is None else top)
    lo, hi = rot_bounds(center, (2 * r, height, 2 * r), rot)
    skin_boxes.append((name, lo, hi))


# --------------------------------------------------------------------------------------------- original structure
# Names, places and sizes are as before: gameplay, crew rota and smoke tests depend on them.
ORIGINAL = [
    ("Floor", (0, -1, -25), (54, 2, 64), "hangar_floor"),
    ("Ceiling", (0, 19, -25), (54, 2, 64), "hangar_ceiling"),
    ("WallL", (-26, 9, -25), (2, 18, 64), "hangar_wall"),
    ("WallR", (26, 9, -25), (2, 18, 64), "hangar_wall"),
    ("BackL", (-13.25, 9, -56), (23.5, 18, 2), "hangar_wall"),
    ("BackR", (13.25, 9, -56), (23.5, 18, 2), "hangar_wall"),
    ("BackLintel", (0, 10.5, -56), (3, 15, 2), "hangar_wall"),
    ("PadMarking", (0, 0.025, -25), (16, 0.05, 18), "pad_deck"),
    ("CorFloor", (0, -0.2, -65), (4, 0.4, 16), "deck"),
    ("CorCeiling", (0, 3.7, -65), (4, 0.4, 16), "panel"),
    ("CorWallL", (-2.2, 1.75, -60), (0.4, 3.5, 6), "panel"),
    ("CorWallL2", (-2.2, 1.75, -69.5), (0.4, 3.5, 7), "panel"),
    ("CorWallR", (2.2, 1.75, -65), (0.4, 3.5, 16), "panel"),
    ("OpsFloor", (0, -0.2, -79), (12.8, 0.4, 12.4), "deck"),
    ("OpsCeilA", (-1.7, 4.2, -79), (8.6, 0.4, 12), "panel"),
    ("OpsCeilB", (5.5, 4.2, -79), (1, 0.4, 12), "panel"),
    ("OpsCeilC", (3.8, 4.2, -77.5), (2.4, 0.4, 9), "panel"),
    ("OpsCeilD", (3.8, 4.2, -84.7), (2.4, 0.4, 0.6), "panel"),
    ("OpsWallL", (-6.2, 2.2, -79), (0.4, 4.4, 12.4), "panel"),
    ("OpsWallR", (6.2, 2.2, -79), (0.4, 4.4, 12.4), "panel"),
    ("OpsBack", (0, 2.2, -85.2), (12.8, 4.4, 0.4), "panel"),
    ("OpsFrontL", (-4, 2.2, -73), (4, 4.4, 0.4), "panel"),
    ("OpsFrontR", (4, 2.2, -73), (4, 4.4, 0.4), "panel"),
    ("OpsLintel", (0, 3.95, -73), (4, 0.9, 0.4), "panel"),
    ("ShaftW", (2.5, 7.2, -83.2), (0.2, 5.6, 2.4), "panel"),
    ("ShaftN", (3.8, 7.2, -81.9), (2.4, 5.6, 0.2), "panel"),
    ("ShaftE", (5.1, 7.2, -83.2), (0.2, 5.6, 2.4), "panel"),
    ("ShaftS", (3.8, 7.2, -84.5), (2.4, 5.6, 0.2), "panel"),
    ("DeckFloorA", (-1.7, 9.8, -79), (8.6, 0.4, 12), "deck"),
    ("DeckFloorB", (5.5, 9.8, -79), (1, 0.4, 12), "deck"),
    ("DeckFloorC", (3.8, 9.8, -77.5), (2.4, 0.4, 9), "deck"),
    ("DeckFloorD", (3.8, 9.8, -84.7), (2.4, 0.4, 0.6), "deck"),
    ("DeckWallL", (-6.2, 12, -79), (0.4, 4, 12.4), "panel"),
    ("DeckWallR", (6.2, 12, -79), (0.4, 4, 12.4), "panel"),
    ("DeckFront", (0, 12, -72.8), (12.8, 4, 0.4), "panel"),
    ("DeckSill", (0, 10.2, -85.2), (12.8, 0.4, 0.4), "panel"),
    ("DeckHead", (0, 13.7, -85.2), (12.8, 0.6, 0.4), "panel"),
    ("Window", (0, 11.9, -85.2), (12, 3, 0.1), "glass"),
    ("DeckCeiling", (0, 14.2, -79), (12.8, 0.4, 12.4), "panel"),
]
for name, center, size, m in ORIGINAL:
    box(HULL, name, center, size, m)

# --------------------------------------------------------------------------------------------- outer hull: hangar
# Side plating, ribs, belt and radiators (outside the ±27 m hangar shell).
for sx, s in ((-1, "L"), (1, "R")):
    for i, (z0, z1) in enumerate(((-57.0, -41.0), (-40.2, -24.2), (-23.4, -7.4), (-6.6, 7.0))):
        skin(f"SidePlate{s}{i + 1}", (sx * 27.0, -2.0, z0), (sx * 27.35, 20.0, z1), "hull")
    for z in (-40.6, -23.8, -7.0):
        skin(f"SideRib{s}{z}", (sx * 27.35, -2.0, z - 0.4), (sx * 27.9, 20.0, z + 0.4), "armor")
    skin(f"SideBelt{s}", (sx * 27.0, 7.2, -57.0), (sx * 27.55, 9.2, 7.0), "armor")
    skin(f"SideStripe{s}", (sx * 27.4, 9.35, -57.0), (sx * 27.5, 9.6, 7.0), "white")
    # radiator array: dark backing, warm fins
    skin(f"RadiatorBase{s}", (sx * 27.35, 11.0, -38.0), (sx * 27.7, 17.0, -26.0), "dark")
    for k in range(6):
        z = -37.4 + k * 2.1
        skin(f"RadiatorFin{s}{k}", (sx * 27.7, 11.3, z - 0.14), (sx * 27.95, 16.7, z + 0.14), "radiator")
    # marker lights along the belt and at the mouth corners
    for k, z in enumerate((-48.0, -30.0, -12.0, 3.0)):
        skin(f"SideMarker{s}{k}", (sx * 27.55, 8.05, z - 0.45), (sx * 27.63, 8.35, z + 0.45), "light_warm")
    skin(f"NavLight{s}", (sx * 27.0, 5.0, 5.6), (sx * 27.12, 5.35, 6.2), "light_red" if sx < 0 else "light_green")

# Roof: plating, cross ribs, edge trims, dorsal spine, solar wings, mast, dish, vents.
skin("RoofPlate", (-27.0, 20.0, -57.0), (27.0, 20.35, 7.0), "hull")
for z in (-44.0, -30.0, -16.0, -2.0):
    skin(f"RoofRib{z}", (-27.0, 20.35, z - 0.4), (27.0, 20.95, z + 0.4), "armor")
for sx in (-1, 1):
    skin(f"RoofEdge{sx}", (sx * 27.0, 20.35, -57.0), (sx * 26.2, 20.6, 7.0), "trim")
    # solar arrays between ribs
    for i, (z0, z1) in enumerate(((-43.5, -31.0), (-29.0, -17.0))):
        skin(f"Solar{sx}{i}", (sx * 10.0, 20.45, z0), (sx * 23.0, 20.65, z1), "solar")
        for zf in (z0, (z0 + z1) / 2, z1 - 0.24):
            skin(f"SolarFrame{sx}{i}{zf:.1f}", (sx * 10.0, 20.45, zf), (sx * 23.0, 20.7, zf + 0.24), "trim")
        for xk in (10.0, 16.5, 22.76):
            skin(f"SolarRib{sx}{i}{xk:.1f}", (sx * xk, 20.65, z0), (sx * (xk + 0.24), 20.7, z1), "trim")
skin("DorsalSpine", (-3.5, 20.35, -50.0), (3.5, 22.2, -8.0), "armor")
skin("DorsalSpineTop", (-2.8, 22.2, -49.0), (2.8, 22.4, -9.0), "trim")
skin("DorsalSpineFwd", (-2.2, 20.35, -8.0), (2.2, 21.4, -5.0), "armor")
# antenna mast with yardarms and a red beacon
skin("Mast", (-0.25, 22.4, -40.25), (0.25, 28.5, -39.75), "trim")
skin("MastYardHigh", (-1.7, 27.2, -40.12), (1.7, 27.44, -39.88), "trim")
skin("MastYardLow", (-1.1, 25.4, -40.12), (1.1, 25.64, -39.88), "trim")
skin("MastBeacon", (-0.22, 28.5, -40.22), (0.22, 28.92, -39.78), "light_red")
skin("MastLight", (-0.3, 26.2, -40.3), (0.3, 26.4, -39.7), "light_cyan")
# comm dish
cyl(SKIN, "CommDishBase", (0.0, 22.9, -47.0), 0.35, 1.0, "trim", segments=12)
cyl(SKIN, "CommDish", (0.0, 23.5, -47.0), 1.5, 0.28, "white", top=0.9, segments=20)
cyl(SKIN, "CommFeed", (0.0, 24.1, -47.0), 0.1, 0.9, "dark", segments=8)
# vents
for sx in (-1, 1):
    cyl(SKIN, f"VentStack{sx}", (sx * 6.0, 21.4, -52.0), 0.55, 2.1, "dark", segments=14)
    cyl(SKIN, f"VentCap{sx}", (sx * 6.0, 22.5, -52.0), 0.72, 0.25, "trim", segments=14)
# roof running lights
for sx, s, m in ((-1, "L", "light_red"), (1, "R", "light_green")):
    skin(f"RoofNav{s}", (sx * 26.6, 20.6, 6.2), (sx * 27.0, 20.9, 6.8), m)

# Belly: plating, cross ribs and a keel box with hazard bands.
skin("BellyPlate", (-27.0, -2.35, -57.0), (27.0, -2.0, 7.0), "hull")
for z in (-44.0, -30.0, -16.0, -2.0):
    skin(f"BellyRib{z}", (-27.0, -2.62, z - 0.3), (27.0, -2.35, z + 0.3), "trim")
skin("Keel", (-3.0, -3.4, -52.0), (3.0, -2.35, 2.0), "armor")
for z0 in (-49.0, -1.0):
    skin(f"KeelBand{z0}", (-3.06, -3.46, z0), (3.06, -3.34, z0 + 1.0), "hazard")

# Hangar mouth frame (z 7.0..9.6) around the untouched opening x -25..25, y 0..18.
for sx, s in ((-1, "L"), (1, "R")):
    skin(f"MouthPillar{s}", (sx * 25.0, -2.0, 7.0), (sx * 27.6, 20.0, 9.6), "armor")
    skin(f"MouthPillarTrim{s}", (sx * 25.0, 8.6, 9.6), (sx * 27.6, 9.6, 9.78), "trim")
    skin(f"MouthPillarBand{s}", (sx * 25.0, 15.4, 9.6), (sx * 27.6, 16.0, 9.76), "white")
    skin(f"MouthHazardSide{s}", (sx * 25.0, 0.0, 9.6), (sx * 25.4, 18.0, 9.72), "hazard")
    for k, y in enumerate((3.0, 7.0, 11.0, 15.0)):
        skin(f"MouthGuideSide{s}{k}", (sx * 26.25, y - 0.2, 9.6), (sx * 26.65, y + 0.2, 9.74), "light_cyan")
skin("MouthTopBeam", (-27.6, 18.0, 7.0), (27.6, 20.0, 9.6), "armor")
skin("MouthTopHazard", (-25.0, 18.0, 9.6), (25.0, 18.4, 9.72), "hazard")
skin("MouthTopTrim", (-27.6, 19.3, 9.6), (27.6, 19.7, 9.74), "trim")
skin("MouthSill", (-27.6, -2.0, 7.0), (27.6, 0.0, 9.6), "hull")
skin("MouthSillHazard", (-25.0, -0.35, 9.6), (25.0, 0.0, 9.72), "hazard")
for k, x in enumerate((-20.0, -12.0, -4.0, 4.0, 12.0, 20.0)):
    skin(f"MouthGuideTop{k}", (x - 0.45, 18.65, 9.6), (x + 0.45, 19.05, 9.74), "light_cyan")

# --------------------------------------------------------------------------------------------- outer hull: rear spine
# Hangar rear face plated around the corridor mouth (opening x ±2.8, y -0.8..4.3).
skin("RearPlateL", (-27.0, -2.0, -57.4), (-2.8, 20.0, -57.0), "hull")
skin("RearPlateR", (2.8, -2.0, -57.4), (27.0, 20.0, -57.0), "hull")
skin("RearPlateTop", (-2.8, 4.3, -57.4), (2.8, 20.0, -57.0), "hull")
skin("RearPlateBottom", (-2.8, -2.0, -57.4), (2.8, -0.8, -57.0), "hull")

# Corridor casing (gap on the west side where the passage joins).
skin("CorRoof", (-2.8, 3.9, -73.2), (2.8, 4.3, -57.0), "hull")
skin("CorBelly", (-2.8, -0.8, -73.2), (2.8, -0.4, -57.0), "hull")
skin("CorSideE", (2.4, -0.4, -73.2), (2.8, 3.9, -57.0), "hull")
skin("CorSideW1", (-2.8, -0.4, -73.2), (-2.4, 3.9, -66.8), "hull")
skin("CorSideW2", (-2.8, -0.4, -62.2), (-2.4, 3.9, -57.0), "hull")
for z in (-70.0, -59.5):
    skin(f"CorRibTop{z}", (-3.1, 4.3, z - 0.35), (3.1, 4.55, z + 0.35), "armor")
    skin(f"CorRibE{z}", (2.8, -0.4, z - 0.35), (3.1, 4.3, z + 0.35), "armor")
    skin(f"CorRibW{z}", (-3.1, -0.4, z - 0.35), (-2.8, 4.3, z + 0.35), "armor")

# Side passage casing into the concourse wing.
skin("PassRoof", (-6.8, 3.9, -66.8), (-2.4, 4.3, -62.2), "hull")
skin("PassBelly", (-6.8, -0.8, -66.8), (-2.4, -0.4, -62.2), "hull")
skin("PassWallS", (-6.8, -0.4, -66.8), (-2.4, 3.9, -66.4), "hull")
skin("PassWallN", (-6.8, -0.4, -62.6), (-2.4, 3.9, -62.2), "hull")

# Operations room and the observation tower above it.
# west side: low rear part (behind the wing) and the tall part above the wing roof
skin("TowerSideWLow", (-6.8, -0.8, -85.9), (-6.4, 6.9, -84.2), "hull")
skin("TowerSideWHigh", (-6.8, 6.9, -85.9), (-6.4, 14.6, -72.4), "hull")
skin("TowerSideE", (6.4, -0.8, -85.9), (6.8, 14.6, -72.4), "hull")
skin("TowerFrontL", (-6.8, -0.8, -72.8), (-2.0, 14.6, -72.4), "hull")
skin("TowerFrontR", (2.0, -0.8, -72.8), (6.8, 14.6, -72.4), "hull")
skin("TowerFrontTop", (-2.0, 3.5, -72.8), (2.0, 14.6, -72.4), "hull")
# floor between ops room and the shaft/deck, cut around the lift shaft (2.4..5.2, -84.6..-81.8)
skin("OpsRoofW", (-6.8, 4.4, -85.9), (2.4, 4.8, -72.4), "hull")
skin("OpsRoofE", (5.2, 4.4, -85.9), (6.8, 4.8, -72.4), "hull")
skin("OpsRoofS", (2.4, 4.4, -85.9), (5.2, 4.8, -84.6), "hull")
skin("OpsRoofN", (2.4, 4.4, -81.8), (5.2, 4.8, -72.4), "hull")
# rear casing, open at the observation window (x -6..6, y 10.4..13.4)
skin("TowerRearLow", (-6.8, -0.8, -85.9), (6.8, 10.3, -85.4), "hull")
skin("TowerRearTop", (-6.8, 13.4, -85.9), (6.8, 14.6, -85.4), "hull")
skin("TowerRearL", (-6.8, 10.3, -85.9), (-6.0, 13.4, -85.4), "hull")
skin("TowerRearR", (6.0, 10.3, -85.9), (6.8, 13.4, -85.4), "hull")
# protruding bay frame around the window (outside the glass only)
skin("BayTop", (-6.8, 13.4, -86.4), (6.8, 14.6, -85.9), "armor")
skin("BayBottom", (-6.8, 9.4, -86.4), (6.8, 10.4, -85.9), "armor")
skin("BayL", (-6.8, 10.4, -86.4), (-6.0, 13.4, -85.9), "armor")
skin("BayR", (6.0, 10.4, -86.4), (6.8, 13.4, -85.9), "armor")
skin("BayRimTop", (-6.9, 14.6, -86.5), (6.9, 14.85, -85.9), "trim")
skin("TowerRoof", (-6.9, 14.4, -86.0), (6.9, 14.9, -72.2), "armor")
skin("TowerRoofTrim", (-6.4, 14.9, -85.4), (6.4, 15.1, -72.8), "trim")
# tower roof gear: short antenna, sensor drum
skin("TowerMast", (-0.22, 15.1, -80.22), (0.22, 19.2, -79.78), "trim")
skin("TowerMastYard", (-1.3, 18.0, -80.1), (1.3, 18.22, -79.9), "trim")
skin("TowerBeacon", (-0.2, 19.2, -80.2), (0.2, 19.6, -79.8), "light_red")
cyl(SKIN, "TowerDrum", (-3.0, 15.45, -75.0), 0.9, 0.7, "white", segments=18)
cyl(SKIN, "TowerDrumCap", (-3.0, 15.86, -75.0), 0.55, 0.14, "trim", segments=18)
# slit windows on both sides of the deck
for sx in (-1, 1):
    for k, z in enumerate((-83.0, -80.0, -77.0, -74.2)):
        skin(f"TowerSlit{sx}{k}", (sx * 6.8, 10.9, z - 0.35), (sx * 6.86, 12.6, z + 0.35), "light_warm")
    skin(f"TowerBelt{sx}", (sx * 6.4, 9.5, -85.9), (sx * 6.75, 10.1, -72.4), "armor")

# --------------------------------------------------------------------------------------------- outer hull: concourse wing
skin("WingRoofConcourse", (-41.0, 6.4, -84.4), (-6.0, 6.9, -57.4), "hull")
skin("WingRoofBlock", (-41.0, 6.4, -100.6), (-7.4, 6.9, -84.4), "hull")
skin("WingWest", (-41.4, -0.8, -100.6), (-41.0, 6.9, -57.4), "hull")
skin("WingSouth", (-41.4, -0.8, -100.6), (-7.4, 6.9, -100.2), "hull")
skin("WingEastBlock", (-7.8, -0.8, -100.6), (-7.4, 6.9, -84.2), "hull")
# east face of the concourse only south of the tower (the tower/ops wall covers the rest)
skin("WingEast1", (-6.4, -0.8, -72.8), (-6.0, 6.9, -66.8), "hull")
skin("WingEast2", (-6.4, 3.5, -66.8), (-6.0, 6.9, -62.2), "hull")
skin("WingEast3", (-6.4, -0.8, -62.2), (-6.0, 6.9, -57.4), "hull")
skin("WingBelly", (-41.4, -0.8, -100.6), (-6.0, -0.4, -57.4), "hull")
skin("JoinPlate", (-27.4, -0.8, -58.2), (-2.8, 6.9, -57.0), "armor")

# ribs on the wing roof and skin
for z in (-62.0, -68.0, -74.0, -80.0):
    skin(f"WingRib{z}", (-41.0, 6.9, z - 0.35), (-6.0, 7.35, z + 0.35), "armor")
for z in (-88.0, -94.0):
    skin(f"WingRibBlock{z}", (-41.0, 6.9, z - 0.35), (-7.4, 7.35, z + 0.35), "armor")
# roof modules
skin("RoofModuleA", (-38.0, 6.9, -72.0), (-31.0, 9.2, -64.0), "armor")
skin("RoofModuleATop", (-37.4, 9.2, -71.4), (-31.6, 9.4, -64.6), "trim")
skin("RoofModuleB", (-25.0, 6.9, -80.0), (-19.0, 8.8, -74.0), "hull")
skin("RoofModuleC", (-14.0, 6.9, -70.0), (-11.0, 8.2, -64.0), "armor")
skin("RoofModuleD", (-34.0, 6.9, -98.0), (-26.0, 8.4, -90.0), "armor")
for k, x in enumerate((-36.0, -31.0, -26.0)):
    skin(f"RoofVent{k}", (x - 0.35, 7.35, -76.2), (x + 0.35, 8.6, -75.5), "dark")
skin("WingSolar", (-22.0, 7.35, -97.6), (-10.0, 7.55, -90.4), "solar")
skin("WingSolarRim", (-22.2, 7.35, -97.8), (-9.8, 7.6, -90.2), "trim")
# rows of lit cabin windows on the wing's outer faces
for i, z in enumerate((-70.5, -67.5, -64.5, -60.5, -58.4)):
    skin(f"CabinWinE{i}", (-6.0, 3.6, z - 0.5), (-5.94, 4.4, z + 0.5), "light_warm")
for i, z in enumerate((-81.0, -78.0, -75.0, -72.0, -69.0, -66.5, -60.0)):
    skin(f"CabinWinW{i}", (-41.46, 3.6, z - 0.5), (-41.4, 4.4, z + 0.5), "light_warm")
for i, x in enumerate((-38.0, -35.0, -32.0, -29.0, -26.0, -23.0, -20.0, -17.0, -14.0, -11.0)):
    skin(f"CabinWinS{i}", (x - 0.5, 1.2, -100.66), (x + 0.5, 2.0, -100.6), "light_warm")

# --------------------------------------------------------------------------------------------- interior detail: hangar
for sx, s in ((-1, "L"), (1, "R")):
    detail(f"HangarSkirt{s}", (sx * 25.0, 0.0, -55.0), (sx * 24.72, 0.55, 7.0), "dark")
    detail(f"HangarStripe{s}", (sx * 25.0, 4.8, -55.0), (sx * 24.86, 5.2, 7.0), "white")
    for z in (-50.0, -40.0, -30.0, -20.0, -10.0, 0.0):
        detail(f"HangarRib{s}{z}", (sx * 25.0, 0.0, z - 0.3), (sx * 24.62, 17.25, z + 0.3), "armor")
        detail(f"HangarRibGlow{s}{z}", (sx * 24.62, 9.0, z - 0.08), (sx * 24.55, 14.0, z + 0.08), "strip")
detail("BackSkirtL", (-25.0, 0.0, -55.0), (-1.9, 0.55, -54.72), "dark")
detail("BackSkirtR", (1.9, 0.0, -55.0), (25.0, 0.55, -54.72), "dark")
detail("BackStripeL", (-25.0, 4.8, -55.0), (-1.9, 5.2, -54.86), "white")
detail("BackStripeR", (1.9, 4.8, -55.0), (25.0, 5.2, -54.86), "white")
for z in (-50.0, -40.0, -30.0, -20.0, -10.0, 0.0):
    detail(f"HangarBeam{z}", (-25.0, 17.25, z - 0.3), (25.0, 18.0, z + 0.3), "armor")
for x in (-16.0, 0.0, 16.0):
    detail(f"CeilLight{x}", (x - 0.5, 17.84, -54.0), (x + 0.5, 17.96, 6.0), "diffuser")
# pad border markings and approach line (flush)
detail("PadEdgeL", (-8.35, 0.0, -34.4), (-8.1, 0.02, -15.6), "hazard")
detail("PadEdgeR", (8.1, 0.0, -34.4), (8.35, 0.02, -15.6), "hazard")
detail("PadEdgeAft", (-8.35, 0.0, -34.65), (8.35, 0.02, -34.4), "hazard")
detail("PadEdgeFwd", (-8.35, 0.0, -15.6), (8.35, 0.02, -15.35), "hazard")
detail("ApproachLine", (-0.2, 0.0, -15.0), (0.2, 0.02, 6.0), "pad")
# door frame on the hangar side
detail("DoorJambL", (-1.9, 0.0, -55.0), (-1.5, 3.4, -54.7), "trim")
detail("DoorJambR", (1.5, 0.0, -55.0), (1.9, 3.4, -54.7), "trim")
detail("DoorHeader", (-1.9, 3.0, -55.0), (1.9, 3.4, -54.7), "trim")
detail("DoorHazard", (-4.0, 3.5, -55.0), (4.0, 4.1, -54.86), "hazard")
# cargo containers along the walls (clear of the pad and the crew's spots)
detail("ContainerE1", (21.0, 0.0, -47.0), (24.5, 2.6, -43.0), "crate2")
detail("ContainerE1Top", (21.0, 2.6, -47.0), (24.5, 2.75, -43.0), "trim")
detail("ContainerE1b", (21.5, 2.75, -46.4), (24.0, 4.4, -43.6), "crate")
detail("ContainerE2", (21.0, 0.0, -42.0), (24.5, 2.6, -38.0), "crate")
detail("ContainerE2Top", (21.0, 2.6, -42.0), (24.5, 2.75, -38.0), "trim")
detail("ContainerW1", (-24.5, 0.0, -38.0), (-21.0, 2.6, -34.0), "crate")
detail("ContainerW1Top", (-24.5, 2.6, -38.0), (-21.0, 2.75, -34.0), "trim")

# --------------------------------------------------------------------------------------------- interior detail: corridor & passage
for sx in (-1, 1):
    detail(f"CorSkirt{sx}", (sx * 2.0, 0.0, -73.0), (sx * 1.86, 0.35, -57.0), "dark")
    detail(f"CorStripe{sx}", (sx * 2.0, 2.2, -73.0), (sx * 1.94, 2.4, -57.0), "white")
detail("CorCeilStrip", (-0.3, 3.42, -72.0), (0.3, 3.5, -58.0), "diffuser")
for z in (-70.0, -66.0, -62.0, -58.5):
    detail(f"CorBeam{z}", (-2.0, 3.3, z - 0.14), (2.0, 3.5, z + 0.14), "armor")
for sx, zs in ((-1, (-71.0, -59.5)), (1, (-71.0, -66.0, -62.0, -59.0))):
    for z in zs:
        detail(f"CorWallRib{sx}{z}", (sx * 2.0, 0.0, z - 0.16), (sx * 1.86, 3.5, z + 0.16), "armor")
detail("OpsLintelHazard", (-2.0, 3.5, -72.84), (2.0, 3.68, -72.8), "hazard")
for z, m in ((-66.0, "dark"), (-63.0, "dark")):
    detail(f"PassSkirt{z}", (-6.6, 0.0, z), (-2.0, 0.35, z + 0.14), m)
detail("PassCeilStrip", (-6.2, 3.42, -64.6), (-2.4, 3.5, -64.4), "diffuser")

# --------------------------------------------------------------------------------------------- interior detail: ops room
for sx in (-1, 1):
    detail(f"OpsSkirt{sx}", (sx * 6.0, 0.0, -85.0), (sx * 5.85, 0.4, -72.8), "dark")
    detail(f"OpsStripe{sx}", (sx * 6.0, 3.0, -85.0), (sx * 5.9, 3.2, -72.8), "white")
    detail(f"OpsFrontSkirt{sx}", (sx * 6.0, 0.0, -73.0), (sx * 2.0, 0.4, -72.86), "dark")
    detail(f"OpsFrontStripe{sx}", (sx * 6.0, 3.0, -73.0), (sx * 2.0, 3.2, -72.9), "white")
detail("OpsBackSkirt", (-6.0, 0.0, -85.0), (6.0, 0.4, -84.86), "dark")
for x0, x1 in ((-4.8, -1.6), (-1.2, 1.2)):
    detail(f"OpsCeilLight{x0}", (x0, 3.9, -84.4), (x1, 3.98, -73.6), "diffuser")
# back wall console with a glowing screen
detail("OpsConsoleBase", (-1.6, 0.0, -84.86), (2.0, 0.9, -84.35), "dark")
detail("OpsConsoleTop", (-1.7, 0.9, -84.86), (2.1, 1.0, -84.3), "trim")
detail("OpsConsoleScreen", (-1.35, 1.1, -84.42), (1.75, 1.75, -84.34), "screen")
# east wall console and wall screens
detail("EastConsoleBase", (5.5, 0.0, -80.4), (6.0, 0.95, -74.2), "dark")
detail("EastConsoleTop", (5.45, 0.95, -80.5), (6.0, 1.02, -74.1), "trim")
for z0, z1 in ((-79.2, -77.8), (-77.0, -75.6)):
    detail(f"EastScreen{z0}", (5.9, 1.6, z0), (5.98, 2.4, z1), "screen")

# --------------------------------------------------------------------------------------------- interior detail: observation deck
for sx in (-1, 1):
    detail(f"DeckSkirt{sx}", (sx * 6.0, 10.0, -85.0), (sx * 5.85, 10.4, -73.0), "dark")
    detail(f"DeckPanel{sx}", (sx * 6.0, 11.2, -82.0), (sx * 5.94, 12.2, -80.0), "screen")
    detail(f"DeckPanelB{sx}", (sx * 6.0, 11.2, -78.0), (sx * 5.94, 12.2, -76.0), "screen")
detail("DeckFrontSkirt", (-6.0, 10.0, -73.0), (6.0, 10.4, -72.86), "dark")
detail("DeckBackSkirt", (-6.0, 10.0, -85.0), (6.0, 10.4, -84.86), "dark")
detail("DeckCeilStrip", (-2.5, 13.84, -84.0), (2.5, 13.94, -74.0), "diffuser")
# window frame and mullions on the inside
detail("WinFrameBot", (-6.0, 10.4, -85.0), (6.0, 10.52, -84.88), "trim")
detail("WinFrameTop", (-6.0, 13.28, -85.0), (6.0, 13.4, -84.88), "trim")
detail("WinFrameL", (-6.0, 10.4, -85.0), (-5.88, 13.4, -84.88), "trim")
detail("WinFrameR", (5.88, 10.4, -85.0), (6.0, 13.4, -84.88), "trim")
detail("WinMullionA", (-2.0, 10.52, -85.0), (-1.92, 13.28, -84.9), "trim")
detail("WinMullionB", (1.92, 10.52, -85.0), (2.0, 13.28, -84.9), "trim")

# --------------------------------------------------------------------------------------------- exterior detail: docking rings
# Original ring design: a segmented torus with a hub, eight spokes, four berth arms and clamp tips.
def ring_vertical(prefix, cx, cy, cz, R, segs, thick, depth, hub_r, berth_angles):
    step = 2 * math.pi / segs
    arc = 2 * math.pi * R / segs
    for k in range(segs):
        a = k * step
        ca, sa = math.cos(a), math.sin(a)
        rot = (0, 0, a + math.pi / 2)
        p = lambda r, z=cz: (cx + r * ca, cy + r * sa, z)
        skin_rot(f"{prefix}Seg{k}", p(R), (arc * 1.02, thick, depth), "ring_plate" if k % 2 else "armor", rot)
        skin_rot(f"{prefix}OutRim{k}", p(R + thick / 2 + 0.15), (arc * 0.94, 0.4, depth * 0.72), "ring_frame", rot)
        skin_rot(f"{prefix}InRim{k}", p(R - thick / 2 - 0.12), (arc * 0.94, 0.3, depth * 0.82), "trim", rot)
        wm = "light_warm" if k % 3 else "window_dim"
        for zf in (-1, 1):
            skin_rot(f"{prefix}Win{k}{zf}", p(R - 0.15, cz + zf * (depth / 2 + 0.04)), (arc * 0.62, 0.4, 0.08), wm, rot)
        if k % 2 == 0:
            skin_rot(f"{prefix}Edge{k}", p(R + thick / 2 + 0.42), (arc * 0.16, 0.22, 0.45), "light_cyan", rot)
    # spokes from the hub to the inner rim
    inner = R - thick / 2 - 0.12
    for j in range(8):
        a = j * math.pi / 4
        ca, sa = math.cos(a), math.sin(a)
        length = inner - hub_r
        mid_r = hub_r + length / 2
        rot = (0, 0, a)
        c = (cx + mid_r * ca, cy + mid_r * sa, cz)
        skin_rot(f"{prefix}Spoke{j}", c, (length, 0.55, depth * 0.42), "trim", rot)
        if j % 2 == 0:
            for zf in (-1, 1):
                skin_rot(f"{prefix}SpokeGlow{j}{zf}", (c[0], c[1], cz + zf * (depth * 0.21 + 0.03)),
                         (length * 0.9, 0.1, 0.06), "light_cyan", rot)
    # hub drum on the ring axis
    skin_cyl(f"{prefix}Hub", (cx, cy, cz), hub_r, depth + 1.6, "armor", (math.pi / 2, 0, 0), segments=20)
    skin_cyl(f"{prefix}HubCap", (cx, cy, cz), hub_r * 0.72, depth + 2.2, "ring_frame", (math.pi / 2, 0, 0), segments=18)
    skin_cyl(f"{prefix}HubCore", (cx, cy, cz), hub_r * 0.44, depth + 2.8, "trim", (math.pi / 2, 0, 0), segments=14)
    hstep = 2 * math.pi / 12
    for k in range(12):
        a = k * hstep
        ca, sa = math.cos(a), math.sin(a)
        rot = (0, 0, a + math.pi / 2)
        for zf in (-1, 1):
            skin_rot(f"{prefix}HubLight{k}{zf}", (cx + hub_r * 0.85 * ca, cy + hub_r * 0.85 * sa, cz + zf * (depth / 2 + 1.1)),
                     (hub_r * hstep * 0.8, 0.16, 0.08), "light_cyan" if k % 2 else "light_warm", rot)
    # berth arms with clamp heads
    for bi, a in enumerate(berth_angles):
        ca, sa = math.cos(a), math.sin(a)
        rot = (0, 0, a)
        base_r = R + thick / 2
        arm_r = base_r + 1.7
        c = (cx + arm_r * ca, cy + arm_r * sa, cz)
        skin_rot(f"{prefix}BerthArm{bi}", c, (3.4, 0.8, depth * 0.5), "armor", rot)
        skin_rot(f"{prefix}BerthHaz{bi}", (cx + (base_r + 0.55) * ca, cy + (base_r + 0.55) * sa, cz),
                 (0.5, 0.88, depth * 0.54), "hazard", rot)
        tip = (cx + (base_r + 3.85) * ca, cy + (base_r + 3.85) * sa, cz)
        skin_rot(f"{prefix}BerthClamp{bi}", tip, (1.1, 2.0, depth * 0.72), "ring_frame", rot)
        skin_rot(f"{prefix}BerthTipLight{bi}", (tip[0], tip[1] + 1.05, cz), (0.6, 0.18, depth * 0.4), "light_green", rot)
        for zf in (-1, 1):
            skin_rot(f"{prefix}BerthGuide{bi}{zf}", (c[0], c[1], cz + zf * (depth * 0.25 + 0.03)),
                     (2.6, 0.12, 0.06), "light_cyan", rot)


def ring_horizontal(prefix, cx, cy, cz, R, segs, thick, depth, hub_r, berth_angles):
    step = 2 * math.pi / segs
    arc = 2 * math.pi * R / segs
    for k in range(segs):
        a = k * step
        ca, sa = math.cos(a), math.sin(a)
        rot = (0, -a - math.pi / 2, 0)
        p = lambda r, y=cy: (cx + r * ca, y, cz + r * sa)
        skin_rot(f"{prefix}Seg{k}", p(R), (arc * 1.02, depth, thick), "ring_plate" if k % 2 else "armor", rot)
        skin_rot(f"{prefix}OutRim{k}", p(R + thick / 2 + 0.12), (arc * 0.94, depth * 0.55, 0.35), "ring_frame", rot)
        skin_rot(f"{prefix}InRim{k}", p(R - thick / 2 - 0.1), (arc * 0.94, depth * 0.62, 0.3), "trim", rot)
        wm = "light_warm" if k % 3 else "window_dim"
        skin_rot(f"{prefix}WinSide{k}", p(R + thick / 2 + 0.04), (arc * 0.6, 0.42, 0.08), wm, rot)
        skin_rot(f"{prefix}WinUnder{k}", p(R, cy - depth / 2 - 0.04), (arc * 0.58, 0.08, 0.95), wm, rot)
        if k % 3 == 0:
            skin_rot(f"{prefix}Edge{k}", p(R + thick / 2 + 0.38), (arc * 0.15, 0.25, 0.35), "light_cyan", rot)
    inner = R - thick / 2 - 0.1
    for j in range(8):
        a = j * math.pi / 4
        ca, sa = math.cos(a), math.sin(a)
        length = inner - hub_r
        mid_r = hub_r + length / 2
        rot = (0, -a, 0)
        c = (cx + mid_r * ca, cy, cz + mid_r * sa)
        skin_rot(f"{prefix}Spoke{j}", c, (length, 0.55, 0.95), "trim", rot)
        if j % 2 == 0:
            skin_rot(f"{prefix}SpokeGlow{j}", (c[0], cy - 0.32, c[2]), (length * 0.88, 0.06, 0.14), "light_cyan", rot)
    skin_cyl(f"{prefix}Hub", (cx, cy, cz), hub_r, depth + 2.0, "armor", segments=20)
    skin_cyl(f"{prefix}HubCap", (cx, cy + 0.6, cz), hub_r * 0.7, depth + 2.8, "ring_frame", segments=18)
    skin_cyl(f"{prefix}HubCore", (cx, cy - 1.0, cz), hub_r * 0.4, depth + 3.6, "trim", segments=14)
    hstep = 2 * math.pi / 12
    for k in range(12):
        a = k * hstep
        ca, sa = math.cos(a), math.sin(a)
        rot = (0, -a - math.pi / 2, 0)
        skin_rot(f"{prefix}HubLight{k}", (cx + hub_r * 0.85 * ca, cy - depth / 2 - 1.5, cz + hub_r * 0.85 * sa),
                 (hub_r * hstep * 0.8, 0.08, 0.18), "light_cyan" if k % 2 else "light_warm", rot)
    for bi, a in enumerate(berth_angles):
        ca, sa = math.cos(a), math.sin(a)
        rot = (0, -a, 0)
        base_r = R + thick / 2
        arm_r = base_r + 1.8
        c = (cx + arm_r * ca, cy, cz + arm_r * sa)
        skin_rot(f"{prefix}BerthArm{bi}", c, (3.6, 0.9, 1.7), "armor", rot)
        skin_rot(f"{prefix}BerthHaz{bi}", (cx + (base_r + 0.6) * ca, cy, cz + (base_r + 0.6) * sa),
                 (0.5, 0.98, 1.76), "hazard", rot)
        tip = (cx + (base_r + 4.05) * ca, cy, cz + (base_r + 4.05) * sa)
        skin_rot(f"{prefix}BerthClamp{bi}", tip, (1.2, 1.9, 2.2), "ring_frame", rot)
        skin_rot(f"{prefix}BerthTipLight{bi}", (tip[0], cy + 1.02, tip[2]), (0.6, 0.18, 1.0), "light_green", rot)
        for yf in (-1, 1):
            skin_rot(f"{prefix}BerthGuide{bi}{yf}", (c[0], cy + yf * (0.48), c[2]), (2.8, 0.06, 0.12), "light_cyan", rot)


# Rear docking ring on the concourse block's aft face (z < -100.2, clear of every interior zone).
ring_vertical("AftRing", -24.0, 6.0, -104.0, 14.0, 20, 1.8, 3.2, 3.2, (0.7854, 2.3562, 3.9270, 5.4978))
# Aft ring radiators on its crown (radial panel bank).
skin("AftRingRadBase", (-27.2, 20.9, -105.0), (-20.8, 25.4, -103.0), "dark")
for k in range(6):
    x = -26.6 + k * 1.0
    skin(f"AftRingRadFin{k}", (x - 0.08, 21.1, -104.8), (x + 0.08, 25.1, -103.2), "radiator")
skin("AftRingRadRail", (-27.4, 25.3, -105.0), (-20.6, 25.6, -103.0), "trim")
# Aft ring trusses into the wing's south wall (z -100.2).
for k, x in enumerate((-27.5, -24.0, -20.5)):
    skin(f"AftRingStrut{k}", (x - 0.5, 4.7, -102.6), (x + 0.5, 5.7, -100.1), "trim")
    skin(f"AftRingStrutFoot{k}", (x - 0.9, 4.3, -100.6), (x + 0.9, 6.1, -100.1), "armor")
skin("AftRingRootBeam", (-29.0, 4.6, -101.4), (-19.0, 5.8, -100.6), "ring_frame")
# Floodlights on the block's aft wall around the ring.
for k, x in enumerate((-38.0, -31.0, -17.0, -10.0)):
    skin(f"AftFlood{k}Base", (x - 0.32, 5.1, -101.0), (x + 0.32, 5.7, -100.6), "dark")
    skin(f"AftFlood{k}Lens", (x - 0.24, 5.18, -101.06), (x + 0.24, 5.62, -101.0), "light_warm")

# Equatorial docking ring around the hangar box, below the belly (y -9.1..-6.9, clear of all decks).
ring_horizontal("EquaRing", -7.0, -8.0, -25.0, 36.0, 24, 1.6, 2.2, 4.5, (0.5236, 2.6180, 3.6652, 5.7596))
# Support struts from the ring up to the belly and the wing belly.
for k, ang in enumerate((0.5236, 1.0472, 2.0944, 4.1888, 4.7124, 5.2360, 5.7596)):
    px = -7.0 + 36.0 * math.cos(ang)
    pz = -25.0 + 36.0 * math.sin(ang)
    attach = -0.8 if (-41.0 <= px <= -6.0 and -100.0 <= pz <= -57.0) else -2.35
    h = attach - (-8.0)
    skin(f"EquaStrut{k}", (px - 0.45, -8.0, pz - 0.45), (px + 0.45, attach, pz + 0.45), "trim")
    skin(f"EquaStrutPad{k}", (px - 0.85, attach - 0.2, pz - 0.85), (px + 0.85, attach + 0.05, pz + 0.85), "armor")
    skin(f"EquaStrutFoot{k}", (px - 0.75, -9.1, pz - 0.75), (px + 0.75, -8.0, pz + 0.75), "ring_frame")

# --------------------------------------------------------------------------------------------- exterior detail: solar arrays
# Outboard solar wings on the hangar roof (both sides), with support trusses and tip lights.
for sx, s in ((-1, "L"), (1, "R")):
    for i, (z0, z1) in enumerate(((-53.0, -34.0), (-30.0, -11.0))):
        x0, x1, y = 28.4, 45.0, 21.3
        cx = sx * (x0 + x1) / 2
        skin_rot(f"WingSolar{i}{s}Base", (cx, y - 0.09, (z0 + z1) / 2), (x1 - x0, 0.18, z1 - z0), "ring_frame")
        for pj in range(2):
            px0 = 29.0 + pj * 8.0
            px1 = px0 + 7.0
            skin_rot(f"WingSolar{i}{s}Cell{pj}", (sx * (px0 + px1) / 2, y + 0.05, (z0 + z1) / 2),
                     (px1 - px0, 0.06, z1 - z0 - 0.8), "solar_cell")
            for zr in (-0.25, 0.25):
                zc = (z0 + z1) / 2 + zr * (z1 - z0 - 0.9)
                skin_rot(f"WingSolar{i}{s}Rib{pj}{zr}", (sx * (px0 + px1) / 2, y + 0.1, zc),
                         (px1 - px0, 0.05, 0.14), "trim")
        for k in range(5):
            px = 28.8 + k * 3.95
            skin_rot(f"WingSolar{i}{s}Frame{k}", (sx * px, y + 0.09, (z0 + z1) / 2), (0.2, 0.08, z1 - z0), "trim")
        for ze in (z0, z1):
            skin_rot(f"WingSolar{i}{s}End{ze}", (cx, y + 0.09, ze), (x1 - x0, 0.08, 0.24), "trim")
        zm = (z0 + z1) / 2
        skin_rot(f"WingSolar{i}{s}Mast", (sx * 27.9, 20.75, zm), (0.6, 0.85, 0.8), "trim")
        skin_rot(f"WingSolar{i}{s}Beam", (sx * 28.4, y - 0.42, zm), (2.4, 0.32, 0.5), "armor")
        skin_rot(f"WingSolar{i}{s}BeamB", (sx * 34.0, y - 0.42, zm), (10.0, 0.26, 0.45), "trim")
        skin_rot(f"WingSolar{i}{s}TipLight", (sx * 45.2, y + 0.1, zm), (0.35, 0.24, 0.9), "light_red" if sx < 0 else "light_green")
        for k, zz in enumerate((z0 + 2.5, z1 - 2.5)):
            skin_rot(f"WingSolar{i}{s}EdgeLight{k}", (sx * 44.4, y + 0.16, zz), (0.5, 0.12, 0.3), "light_cyan")

# Raised solar banks on the concourse wing roof (on posts, clear of the roof modules).
for idx, (x0, x1, z0, z1, y) in enumerate(((-40.0, -28.0, -82.5, -78.5, 8.3), (-22.0, -16.0, -62.5, -59.5, 8.0),
                                             (-39.0, -30.0, -88.5, -84.8, 8.1))):
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    skin(f"RoofSolar{idx}Base", (x0, y - 0.18, z0), (x1, y - 0.02, z1), "ring_frame")
    skin(f"RoofSolar{idx}Cell", (x0 + 0.35, y - 0.02, z0 + 0.35), (x1 - 0.35, y + 0.04, z1 - 0.35), "solar_cell")
    for k in range(5):
        xf = x0 + 0.3 + k * (x1 - x0 - 0.6) / 4
        skin(f"RoofSolar{idx}Rib{k}", (xf - 0.08, y - 0.02, z0), (xf + 0.08, y + 0.08, z1), "trim")
    for xf in (x0, x1):
        skin(f"RoofSolar{idx}End{xf:.0f}", (xf - 0.12, y - 0.02, z0), (xf + 0.12, y + 0.08, z1), "trim")
    for px in (x0 + 0.7, x1 - 0.7):
        for pz in (z0 + 0.6, z1 - 0.6):
            skin(f"RoofSolar{idx}Post{px:.0f}{pz:.0f}", (px - 0.18, 6.9, pz - 0.18), (px + 0.18, y - 0.2, pz + 0.18), "trim")
    skin(f"RoofSolar{idx}Glow", (x1 - 0.3, y + 0.05, z0 + 0.3), (x1 - 0.2, y + 0.1, z1 - 0.3), "light_cyan")

# --------------------------------------------------------------------------------------------- exterior detail: radiators
# Roof radiator bank between the dorsal spine and the roof solar arrays.
skin("RoofRadBase", (4.8, 20.35, -30.2), (9.2, 20.7, -19.8), "dark")
for k in range(7):
    x = 5.4 + k * 0.5
    skin(f"RoofRadFin{k}", (x - 0.07, 20.7, -29.8), (x + 0.07, 23.3, -20.2), "radiator")
skin("RoofRadRail", (5.1, 23.3, -30.0), (8.9, 23.55, -20.0), "trim")
for k, z in enumerate((-28.5, -21.5)):
    skin(f"RoofRadFeed{k}", (4.7, 20.6, z - 0.3), (9.3, 23.4, z + 0.3), "pipe")
# Wing-roof radiator tower (fins in the YZ plane).
skin("WingRadBase", (-18.0, 6.9, -84.0), (-14.0, 7.25, -76.0), "dark")
for k in range(7):
    x = -17.4 + k * 0.52
    skin(f"WingRadFin{k}", (x - 0.07, 7.25, -83.6), (x + 0.07, 11.0, -76.4), "radiator")
skin("WingRadTop", (-17.8, 11.0, -84.0), (-14.0, 11.25, -76.0), "trim")
for k, z in enumerate((-83.7, -76.3)):
    skin(f"WingRadPost{k}", (-17.7, 6.9, z - 0.25), (-14.3, 11.2, z + 0.25), "ring_frame")
# West-edge radiator wall above the wing roof.
skin("WestRadBase", (-43.6, 6.95, -93.4), (-41.6, 11.6, -88.6), "dark")
for k in range(6):
    z = -92.9 + k * 0.82
    skin(f"WestRadFin{k}", (-43.4, 7.2, z - 0.08), (-41.8, 11.3, z + 0.08), "radiator")
skin("WestRadRail", (-43.7, 11.3, -93.6), (-41.5, 11.55, -88.4), "trim")

# --------------------------------------------------------------------------------------------- exterior detail: antennas and sensor gear
# Hangar roof: second mast, sensor dome, dishes, whips, dipole array.
skin("MastB", (17.75, 20.35, -52.25), (18.25, 26.2, -51.75), "trim")
for k, (y, half) in enumerate(((25.0, 1.5), (23.4, 1.0), (21.8, 0.7))):
    skin(f"MastBYard{k}", (18.0 - half, y - 0.12, -52.12), (18.0 + half, y + 0.12, -51.88), "trim")
skin("MastBBeacon", (17.78, 26.2, -52.22), (18.22, 26.6, -51.78), "light_red")
skin("MastBLight", (17.7, 24.0, -52.3), (18.3, 24.2, -51.7), "light_cyan")
skin_cyl("RoofSensorBase", (-16.0, 20.8, -6.0), 1.4, 0.9, "white", segments=18)
skin_cyl("RoofSensorDome", (-16.0, 21.5, -6.0), 1.15, 0.6, "white", top=0.5, segments=18)
skin_cyl("RoofSensorCap", (-16.0, 21.85, -6.0), 0.35, 0.15, "trim", segments=12)
for k, (x, z) in enumerate(((-20.0, -52.0), (14.0, -8.0))):
    skin_cyl(f"RoofDishBase{k}", (x, 20.6, z), 0.35, 0.5, "trim", segments=12)
    skin_cyl(f"RoofDish{k}", (x, 21.1, z), 1.25, 0.24, "white", top=0.8, segments=18)
    skin_cyl(f"RoofDishFeed{k}", (x, 21.6, z), 0.09, 0.8, "dark", segments=8)
for k, (x, z) in enumerate(((24.5, 5.2), (-24.5, 5.2), (-24.5, -54.0), (24.5, -54.0))):
    skin_cyl(f"RoofWhip{k}", (x, 22.0, z), 0.06, 3.3, "trim", segments=6)
    skin(f"RoofWhipTip{k}", (x - 0.12, 23.65, z - 0.12), (x + 0.12, 23.95, z + 0.12), "light_red")
# Dipole array on the dorsal spine.
skin("DipoleMast", (-0.14, 22.4, -28.14), (0.14, 27.4, -27.86), "trim")
for k, y in enumerate((25.2, 26.2, 27.1)):
    skin(f"DipoleArm{k}", (-1.5, y - 0.07, -28.07), (1.5, y + 0.07, -27.93), "trim")
    skin(f"DipoleTipL{k}", (-1.58, y - 0.1, -28.09), (-1.42, y + 0.1, -27.91), "white")
    skin(f"DipoleTipR{k}", (1.42, y - 0.1, -28.09), (1.58, y + 0.1, -27.91), "white")
skin("DipoleBeacon", (-0.16, 27.4, -28.16), (0.16, 27.75, -27.84), "light_red")
# Tower roof: dishes, whips, second sensor drum.
for k, (x, z) in enumerate(((3.4, -77.0), (-4.2, -82.0))):
    skin_cyl(f"TowerDishBase{k}", (x, 15.35, z), 0.28, 0.5, "trim", segments=12)
    skin_cyl(f"TowerDish{k}", (x, 15.85, z), 1.0, 0.2, "white", top=0.65, segments=16)
    skin_cyl(f"TowerDishFeed{k}", (x, 16.25, z), 0.07, 0.65, "dark", segments=8)
skin_cyl("TowerDrumB", (4.6, 15.4, -84.0), 0.75, 0.6, "white", segments=16)
skin_cyl("TowerDrumBCap", (4.6, 15.76, -84.0), 0.45, 0.12, "trim", segments=16)
for k, (x, z) in enumerate(((5.8, -73.2), (-5.8, -73.2), (5.8, -85.2), (-5.8, -85.2))):
    skin_cyl(f"TowerWhip{k}", (x, 17.3, z), 0.055, 4.0, "trim", segments=6)
    skin(f"TowerWhipTip{k}", (x - 0.11, 19.3, z - 0.11), (x + 0.11, 19.6, z + 0.11), "light_red")
# Wing roof antenna farm on the roof modules.
skin("WingMastA", (-34.7, 9.4, -67.8), (-34.3, 13.6, -67.4), "trim")
for k, (y, half) in enumerate(((12.6, 1.2), (11.0, 0.8))):
    skin(f"WingMastAYard{k}", (-34.5 - half, y - 0.1, -67.7), (-34.5 + half, y + 0.1, -67.5), "trim")
skin("WingMastABeacon", (-34.66, 13.6, -67.84), (-34.34, 13.95, -67.36), "light_red")
skin_cyl("WingDishA", (-31.5, 10.0, -66.0), 0.85, 0.18, "white", top=0.55, rot=(0.35, 0, 0), segments=16)
skin_cyl("WingDishABase", (-31.5, 9.5, -66.0), 0.24, 0.8, "trim", segments=10)
skin("WingMastB", (-30.1, 8.4, -93.9), (-29.7, 12.0, -93.5), "trim")
skin("WingMastBBeacon", (-30.06, 12.0, -94.04), (-29.74, 12.32, -93.36), "light_red")
skin_cyl("WingDishB", (-27.5, 9.0, -91.0), 0.75, 0.16, "white", top=0.48, rot=(0, 0, -0.35), segments=16)
skin_cyl("WingDishBBase", (-27.5, 8.55, -91.0), 0.22, 0.7, "trim", segments=10)

# --------------------------------------------------------------------------------------------- exterior detail: lit window strips
# Hangar side rows between the ribs (kept clear of the radiator arrays).
for sx, s in ((-1, "L"), (1, "R")):
    for i, (z0, z1) in enumerate(((-54.0, -39.5), (-24.5, -8.0))):
        skin(f"SideWinFrame{i}{s}", (sx * 27.35, 11.9, z0), (sx * 27.41, 13.2, z1), "ring_frame")
        n = int((z1 - z0 - 1.0) / 2.7)
        for k in range(n):
            zc = z0 + 1.0 + k * 2.7
            wm = "light_warm" if k % 3 else "window_dim"
            skin(f"SideWin{i}{s}{k}", (sx * 27.41, 12.15, zc), (sx * 27.45, 12.95, zc + 2.1), wm)
# Wing west face: second lit row above the cabin windows.
skin("WingWestWinFrame", (-41.46, 4.8, -99.0), (-41.40, 5.6, -59.0), "ring_frame")
for k in range(15):
    zc = -98.4 + k * 2.6
    wm = "light_warm" if k % 3 else "window_dim"
    skin(f"WingWestWin{k}", (-41.51, 5.0, zc), (-41.46, 5.4, zc + 2.0), wm)
# Wing south face: upper lit row between the lower cabin windows and the ring struts.
skin("WingSouthWinFrame", (-40.0, 2.7, -100.66), (-8.0, 3.5, -100.60), "ring_frame")
for k in range(13):
    xc = -39.2 + k * 2.45
    wm = "light_warm" if k % 3 else "window_dim"
    skin(f"WingSouthWin{k}", (xc, 2.9, -100.71), (xc + 1.85, 3.3, -100.66), wm)
# Tower side strips at the blind mechanical level.
for sx, s in ((-1, "L"), (1, "R")):
    skin(f"TowerStripFrame{s}", (sx * 6.80, 6.9, -84.0), (sx * 6.86, 8.1, -73.6), "ring_frame")
    for k in range(4):
        zc = -83.2 + k * 2.5
        wm = "light_cool" if k % 2 else "light_warm"
        skin(f"TowerStrip{s}{k}", (sx * 6.86, 7.1, zc), (sx * 6.90, 7.9, zc + 1.8), wm)
# Tower rear face: two rows of lit windows below the observation bay.
for row, (y0, y1) in enumerate(((4.5, 5.3), (6.5, 7.3))):
    skin(f"RearWinFrame{row}", (-5.6, y0, -85.96), (5.6, y1, -85.90), "ring_frame")
    for k in range(7):
        xc = -5.3 + k * 1.52
        wm = "light_warm" if (k + row) % 3 else "window_dim"
        skin(f"RearWin{row}{k}", (xc, y0 + 0.2, -86.01), (xc + 1.2, y1 - 0.2, -85.96), wm)

# --------------------------------------------------------------------------------------------- exterior detail: hull greebles
# Side pipe runs, valves and armor accents.
for sx, s in ((-1, "L"), (1, "R")):
    skin(f"SidePipe{s}", (sx * 27.35, 18.4, -56.0), (sx * 27.55, 18.75, 6.0), "pipe")
    for k, z in enumerate((-50.0, -38.0, -26.0, -14.0, -2.0)):
        skin(f"SideValve{s}{k}", (sx * 27.55, 18.25, z - 0.45), (sx * 27.78, 18.9, z + 0.45), "dark")
        skin(f"SideValveGlow{s}{k}", (sx * 27.78, 18.5, z - 0.16), (sx * 27.82, 18.66, z + 0.16), "light_cyan" if k % 2 else "light_warm")
    skin(f"SideConduit{s}", (sx * 27.35, 3.0, -56.0), (sx * 27.52, 3.3, 6.0), "trim")
    for k, (z0, z1) in enumerate(((-56.8, -50.0), (-39.5, -24.5), (-7.0, 6.2))):
        skin(f"SideArmor{s}{k}", (sx * 27.35, 2.2, z0), (sx * 27.44, 4.2, z1), "accent" if k == 1 else "armor")
    for k, z in enumerate((-54.0, -12.0, 2.0)):
        skin(f"SideThruster{s}{k}Pod", (sx * 27.2, 13.4, z - 0.9), (sx * 27.95, 15.0, z + 0.9), "armor")
        skin_cyl(f"SideThruster{s}{k}Nozzle", (sx * 28.15, 14.2, z), 0.55, 0.7, "thruster", rot=(0, 0, math.pi / 2 * sx), top=0.38, segments=14)
        skin(f"SideThruster{s}{k}Glow", (sx * 27.96, 14.05, z - 0.3), (sx * 28.0, 14.35, z + 0.3), "light_cyan")
# Roof pipe runs and edge greebles.
for sx in (-1, 1):
    skin(f"RoofPipe{sx}", (sx * 24.3, 20.35, -56.0), (sx * 24.7, 20.62, 6.0), "pipe")
    for k, z in enumerate((-48.0, -34.0, -20.0, -6.0)):
        skin(f"RoofPipeClamp{sx}{k}", (sx * 24.1, 20.35, z - 0.3), (sx * 24.9, 20.75, z + 0.3), "trim")
# Belly tanks and pipes beneath the hangar.
for sx in (-1, 1):
    for k, zc in enumerate((-38.0, -18.0)):
        skin_cyl(f"BellyTank{sx}{k}", (sx * 12.0, -3.55, zc), 0.95, 12.0, "tank", rot=(math.pi / 2, 0, 0), segments=18)
        skin_cyl(f"BellyTankCap{sx}{k}", (sx * 12.0, -3.55, zc + 6.1), 0.55, 0.3, "trim", rot=(math.pi / 2, 0, 0), segments=14)
        for zs in (zc - 4.0, zc + 4.0):
            skin(f"BellyTankStrap{sx}{k}{zs:.0f}", (sx * 12.0 - 1.05, -4.55, zs - 0.25), (sx * 12.0 + 1.05, -2.5, zs + 0.25), "ring_frame")
    skin(f"BellyPipe{sx}", (sx * 20.0, -2.8, -54.0), (sx * 20.4, -2.55, 4.0), "pipe")
# Mouth guide booms and floodlights outside the entrance frame (x beyond the approach lane).
for sx, s in ((-1, "L"), (1, "R")):
    for k, y in enumerate((4.0, 12.0)):
        skin(f"MouthBoom{s}{k}", (sx * 27.6, y - 0.35, 7.4), (sx * 28.3, y + 0.35, 9.4), "trim")
        skin(f"MouthBoomLight{s}{k}", (sx * 28.3, y - 0.16, 8.0), (sx * 28.36, y + 0.16, 8.8), "light_warm")
    skin(f"MouthClampBase{s}", (sx * 27.6, 1.0, 7.4), (sx * 28.0, 6.4, 9.2), "armor")
    skin(f"MouthClampHaz{s}", (sx * 28.0, 3.2, 7.6), (sx * 28.08, 4.2, 9.0), "hazard")

# --------------------------------------------------------------------------------------------- interior detail: hangar upgrades
# Catwalks, ladders, railings, wall bands, ceiling trusses, floor markings, cargo racks, labels.
for sx, s in ((-1, "L"), (1, "R")):
    detail(f"Catwalk{s}", (sx * 23.45, 14.2, -54.0), (sx * 24.7, 14.35, 6.0), "dark")
    detail(f"CatwalkRailTop{s}", (sx * 23.36, 15.55, -54.0), (sx * 23.46, 15.65, 6.0), "rail")
    detail(f"CatwalkRailMid{s}", (sx * 23.36, 15.0, -54.0), (sx * 23.46, 15.08, 6.0), "rail")
    for z in range(-52, 6, 4):
        detail(f"CatwalkPost{s}{z}", (sx * 23.36, 14.35, z - 0.05), (sx * 23.46, 15.65, z + 0.05), "rail")
        detail(f"CatwalkBrace{s}{z}", (sx * 23.0, 13.92, z - 0.1), (sx * 24.7, 14.2, z + 0.1), "trim")
    for zr in (-52.5, -51.7):
        detail(f"LadderRail{s}{zr}", (sx * 24.48, 0.6, zr - 0.05), (sx * 24.62, 15.3, zr + 0.05), "rail")
    for k in range(28):
        y = 0.8 + k * 0.52
        detail(f"LadderRung{s}{k}", (sx * 24.45, y - 0.03, -52.5), (sx * 24.62, y + 0.03, -51.7), "rail")
    detail(f"WallBandHi{s}", (sx * 24.82, 5.4, -54.0), (sx * 25.0, 5.6, 6.0), "armor")
    detail(f"WallBandLo{s}", (sx * 24.82, 15.2, -54.0), (sx * 25.0, 15.4, 6.0), "armor")
    detail(f"WallPipe{s}", (sx * 24.72, 11.2, -54.0), (sx * 24.9, 11.5, 6.0), "pipe")
    for k, z in enumerate((-48.0, -36.0, -24.0, -12.0, 0.0)):
        detail(f"WallPipeClamp{s}{k}", (sx * 24.68, 11.08, z - 0.2), (sx * 24.94, 11.62, z + 0.2), "trim")
        detail(f"WallVent{s}{k}", (sx * 24.76, 7.6, z + 2.0), (sx * 24.9, 9.0, z + 5.0), "dark")
        for r in range(4):
            yy = 7.85 + r * 0.3
            detail(f"WallVentSlat{s}{k}{r}", (sx * 24.72, yy - 0.05, z + 2.2), (sx * 24.78, yy + 0.05, z + 4.8), "trim")
    detail(f"Handrail{s}", (sx * 24.48, 1.05, -54.0), (sx * 24.58, 1.13, 6.0), "rail")
    for z in range(-54, 7, 4):
        detail(f"HandrailPost{s}{z}", (sx * 24.45, 0.55, z - 0.04), (sx * 24.58, 1.1, z + 0.04), "rail")
    # wall panel insets between the structural ribs
    for k, (z0, z1) in enumerate(((-49.5, -40.6), (-39.5, -30.6), (-29.5, -20.6), (-19.5, -10.6), (-9.5, -0.6), (0.5, 6.0))):
        detail(f"HangarPanel{s}{k}", (sx * 24.88, 6.0, z0), (sx * 25.0, 15.0, z1), "hangar_wall")
        detail(f"HangarPanelSeam{s}{k}", (sx * 24.84, 6.0, (z0 + z1) / 2 - 0.06), (sx * 24.9, 15.0, (z0 + z1) / 2 + 0.06), "dark")
# ceiling trusses, trays, pipes and light housings
for x in (-20.0, -4.0, 8.0, 20.0):
    detail(f"CeilTray{x}", (x - 0.3, 16.55, -54.0), (x + 0.3, 16.85, 6.0), "dark")
    for z in range(-52, 7, 8):
        detail(f"CeilTrayHanger{x}{z}", (x - 0.42, 16.85, z - 0.1), (x + 0.42, 17.25, z + 0.1), "trim")
for z in (-45.0, -35.0, -25.0, -15.0, -5.0):
    detail(f"HangarSubBeam{z}", (-25.0, 17.4, z - 0.16), (25.0, 17.72, z + 0.16), "armor")
for x in (-22.0, 22.0):
    detail(f"CeilPipe{x}", (x - 0.16, 16.85, -54.0), (x + 0.16, 17.1, 6.0), "pipe")
for x in (-16.0, 0.0, 16.0):
    for off in (-0.62, 0.62):
        detail(f"CeilLightHousing{x}{off}", (x + off - 0.06, 17.78, -54.0), (x + off + 0.06, 17.98, 6.0), "trim")
# floor markings (flush, 2 cm or less)
detail("PadInnerL", (-6.1, 0.0, -32.0), (-6.0, 0.02, -18.0), "pad")
detail("PadInnerR", (6.0, 0.0, -32.0), (6.1, 0.02, -18.0), "pad")
detail("PadInnerAft", (-6.1, 0.0, -32.1), (6.1, 0.02, -32.0), "pad")
detail("PadInnerFwd", (-6.1, 0.0, -18.0), (6.1, 0.02, -17.9), "pad")
for k in range(12):
    a = k * math.pi / 6
    ca, sa = math.cos(a), math.sin(a)
    detail_rot(f"PadCircle{k}", (5.0 * ca, 0.01, -25.0 + 5.0 * sa), (2.6, 0.02, 0.16), "white", (0, -a - math.pi / 2, 0))
for sx in (-1, 1):
    detail(f"TaxiLine{sx}", (sx * 10.5 - 0.06, 0.0, -54.5), (sx * 10.5 + 0.06, 0.015, 6.0), "pad")
    detail(f"Drain{sx}", (sx * 14.0 - 0.25, 0.0, -47.0), (sx * 14.0 + 0.25, 0.015, -41.0), "dark")
    for k in range(4):
        detail(f"DrainSlot{sx}{k}", (sx * 14.0 - 0.21, 0.015, -46.6 + k * 1.4), (sx * 14.0 + 0.21, 0.02, -46.2 + k * 1.4), "trim")
# cargo racks and wall tanks (away from route links)
for k, z in enumerate((-53.4, -48.2)):
    detail(f"CargoRackPost{k}", (24.35, 0.0, z - 0.12), (24.52, 5.0, z + 0.12), "trim")
for y in (1.8, 4.0):
    detail(f"CargoRackRail{y}", (24.35, y, -53.6), (24.6, y + 0.2, -48.0), "armor")
for k, z in enumerate((-36.0, -32.0)):
    detail(f"CargoRack2Post{k}", (-24.52, 0.0, z - 0.12), (-24.35, 4.6, z + 0.12), "trim")
for y in (1.8, 3.6):
    detail(f"CargoRack2Rail{y}", (-24.6, y, -36.2), (-24.35, y + 0.2, -31.8), "armor")
for sx in (-1, 1):
    detail(f"HangarTankBase{sx}", (sx * 23.5 - 1.0, 0.0, -31.2), (sx * 23.5 + 1.0, 0.35, -25.2), "dark")
    for k, z in enumerate((-27.2, -29.2)):
        cyl(DETAIL, f"HangarTank{sx}{k}", (sx * 23.5, 1.35, z), 0.9, 3.6, "tank", rot=(math.pi / 2, 0, 0), segments=18)
        cyl(DETAIL, f"HangarTankCap{sx}{k}", (sx * 23.5, 1.35, z + 1.9), 0.35, 0.2, "trim", rot=(math.pi / 2, 0, 0), segments=12)
# label nodes (diegetic signs, no collision)
label_node(DETAIL, "HANGAR 1", (0.0, 4.7, -54.8), 0.0)
label_node(DETAIL, "CARGO", (24.82, 5.2, -42.0), -1.5708)
label_node(DETAIL, "PAD 1", (-24.82, 5.2, -25.0), 1.5708)
# door surround
panel_lo, panel_hi = (-2.6, 4.05, -54.86), (2.6, 5.35, -54.8)
detail("DoorSignPanel", panel_lo, panel_hi, "trim")
detail("DoorSignGlowL", (-2.35, 4.15, -54.8), (-2.25, 5.25, -54.76), "strip")
detail("DoorSignGlowR", (2.25, 4.15, -54.8), (2.35, 5.25, -54.76), "strip")
detail("DoorFloorHazard", (-2.4, 0.0, -54.4), (2.4, 0.02, -54.1), "hazard")

# --------------------------------------------------------------------------------------------- interior detail: corridor & passage upgrades
for sx in (-1, 1):
    detail(f"CorWallGlow{sx}", (sx * 1.87, 2.6, -72.0), (sx * 1.93, 2.75, -57.0), "strip")
    detail(f"CorHandrail{sx}", (sx * 1.82, 0.95, -72.0), (sx * 1.92, 1.03, -57.0), "rail")
    detail(f"CorPipe{sx}", (sx * 1.52, 3.15, -73.0), (sx * 1.72, 3.33, -57.0), "pipe")
    detail(f"CorFloorStrip{sx}", (sx * 1.5 - 0.05, 0.0, -72.0), (sx * 1.5 + 0.05, 0.015, -57.0), "dark")
    for z in range(-70, -56, 4):
        detail(f"CorHandrailPost{sx}{z}", (sx * 1.8, 0.55, z - 0.04), (sx * 1.92, 1.0, z + 0.04), "rail")
        detail(f"CorPipeClamp{sx}{z}", (sx * 1.48, 3.1, z - 0.14), (sx * 1.76, 3.38, z + 0.14), "trim")
for z in (-70.0, -66.0, -62.0, -58.5):
    detail(f"CorLampFrame{z}", (-0.55, 3.36, z - 0.52), (0.55, 3.5, z + 0.52), "trim")
    detail(f"CorLamp{z}", (-0.45, 3.38, z - 0.42), (0.45, 3.48, z + 0.42), "diffuser")
detail("CorFloorHazardN", (-1.5, 0.0, -57.35), (1.5, 0.02, -57.1), "hazard")
detail("CorFloorHazardS", (-1.5, 0.0, -72.9), (1.5, 0.02, -72.65), "hazard")
detail("PassPipeA", (-6.4, 3.15, -65.5), (-2.2, 3.33, -65.3), "pipe")
detail("PassPipeB", (-6.4, 3.15, -63.7), (-2.2, 3.33, -63.5), "pipe")
detail("PassGlowS", (-6.3, 2.5, -66.34), (-2.3, 2.65, -66.28), "strip")
detail("PassGlowN", (-6.3, 2.5, -62.72), (-2.3, 2.65, -62.66), "strip")
detail("PassFloorLine", (-6.4, 0.0, -64.32), (-2.1, 0.015, -64.18), "pad")
detail("PassLampFrame", (-6.0, 3.38, -65.0), (-2.6, 3.5, -64.0), "trim")
detail("PassLamp", (-5.8, 3.4, -64.85), (-2.8, 3.48, -64.15), "diffuser")

# --------------------------------------------------------------------------------------------- interior detail: ops room upgrades
for sx in (-1, 1):
    detail(f"OpsWallBandHi{sx}", (sx * 5.9, 3.6, -84.8), (sx * 6.0, 3.85, -73.2), "armor")
    detail(f"OpsWallBase{sx}", (sx * 5.86, 0.4, -84.8), (sx * 6.0, 0.6, -73.2), "trim")
    for k, z in enumerate((-84.55, -73.45)):
        detail(f"OpsPilaster{sx}{k}", (sx * 5.85, 0.0, z - 0.14), (sx * 6.0, 3.9, z + 0.14), "trim")
for z in (-76.0, -79.0, -82.0):
    detail(f"OpsCeilBeam{z}", (-6.0, 3.74, z - 0.14), (6.0, 4.0, z + 0.14), "armor")
for x in (-3.0, 3.0):
    detail(f"OpsCeilRail{x}", (x - 0.1, 3.86, -85.0), (x + 0.1, 4.0, -73.0), "trim")
for x0, x1 in ((-4.8, -1.6), (-1.2, 1.2)):
    for off in (-(x1 - x0) / 2 - 0.06, (x1 - x0) / 2 + 0.06):
        cx = (x0 + x1) / 2 + off
        detail(f"OpsLightFrame{x0}{off:.1f}", (cx - 0.06, 3.88, -84.5), (cx + 0.06, 4.0, -73.5), "trim")
# server racks and overhead lockers at the back wall corners
detail("OpsRackA", (-5.8, 0.0, -84.95), (-4.5, 2.5, -84.4), "dark")
detail("OpsRackATop", (-5.85, 2.5, -84.95), (-4.45, 2.62, -84.36), "trim")
detail("OpsRackAGlow", (-5.6, 0.9, -84.4), (-4.7, 2.1, -84.35), "screen")
detail("OpsRackB", (-4.1, 0.0, -84.95), (-2.8, 2.5, -84.4), "dark")
detail("OpsRackBTop", (-4.15, 2.5, -84.95), (-2.75, 2.62, -84.36), "trim")
detail("OpsRackBGlow", (-3.9, 0.9, -84.4), (-3.0, 2.1, -84.35), "screen")
detail("OpsOverhead", (-5.8, 2.85, -85.0), (-2.6, 3.55, -84.6), "armor")
for k in range(4):
    detail(f"OpsOverheadLamp{k}", (-5.5 + k * 0.72, 2.98, -84.6), (-5.2 + k * 0.72, 3.42, -84.56), "screen")
for sx in (-1, 1):
    for k, z in enumerate((-79.8, -78.2, -76.6, -75.0)):
        detail(f"OpsEastGlow{sx}{k}", (5.42 if sx > 0 else -6.0, 0.58, z - 0.35), (5.5 if sx > 0 else -5.92, 0.66, z + 0.35), "dark")
# lift pit hazard frame (flush) and floor guide line
detail("LiftHazN", (2.5, 0.0, -81.9), (5.1, 0.02, -81.76), "hazard")
detail("LiftHazS", (2.5, 0.0, -84.64), (5.1, 0.02, -84.5), "hazard")
detail("LiftHazW", (2.36, 0.0, -84.64), (2.5, 0.02, -81.76), "hazard")
detail("LiftHazE", (5.1, 0.0, -84.64), (5.24, 0.02, -81.76), "hazard")
detail("OpsFloorLine", (-0.15, 0.0, -84.2), (0.15, 0.015, -73.3), "pad")
detail("OpsDoorHazard", (-2.0, 0.0, -73.4), (2.0, 0.02, -73.15), "hazard")

# --------------------------------------------------------------------------------------------- interior detail: observation deck upgrades
for sx in (-1, 1):
    detail(f"DeckBenchSeat{sx}", (sx * 5.15, 10.3, -80.5), (sx * 5.9, 10.45, -77.5), "fabric")
    detail(f"DeckBenchBase{sx}", (sx * 5.3, 10.0, -80.1), (sx * 5.85, 10.3, -77.9), "dark")
    detail(f"DeckBenchBack{sx}", (sx * 5.78, 10.45, -80.5), (sx * 5.9, 11.15, -77.5), "fabric")
    detail(f"DeckWallBand{sx}", (sx * 5.9, 13.4, -84.0), (sx * 6.0, 13.8, -74.0), "armor")
    detail(f"DeckSideStrip{sx}", (sx * 4.7, 13.84, -84.0), (sx * 4.2, 13.94, -74.0), "diffuser")
    for k, z in enumerate((-84.5, -73.5)):
        detail(f"DeckPilaster{sx}{k}", (sx * 5.85, 10.0, z - 0.13), (sx * 6.0, 13.8, z + 0.13), "trim")
    for k, (z0, z1) in enumerate(((-82.0, -80.0), (-78.0, -76.0))):
        detail(f"DeckPanelFrame{sx}{k}", (sx * 5.92, 11.12, z0 - 0.12), (sx * 6.0, 12.28, z1 + 0.12), "trim")
for z in (-82.0, -79.0, -76.0):
    detail(f"DeckCeilBeam{z}", (-6.0, 13.72, z - 0.13), (6.0, 14.0, z + 0.13), "armor")
detail("DeckSillGlow", (-5.8, 10.28, -84.86), (5.8, 10.36, -84.78), "strip")
detail("DeckWindowHazard", (-6.0, 10.0, -84.9), (6.0, 10.02, -84.74), "hazard")
detail("DeckGuideLine", (3.7, 10.0, -83.0), (3.9, 10.015, -74.0), "pad")
detail("DeckBorderE", (5.75, 10.0, -84.0), (5.9, 10.015, -74.0), "dark")
detail("DeckBorderW", (-5.9, 10.0, -84.0), (-5.75, 10.015, -74.0), "dark")
label_node(DETAIL, "OBSERVATION", (0.0, 13.25, -73.08), math.pi)

# --------------------------------------------------------------------------------------------- interior detail: concourse overhead
for z in (-81.0, -77.0, -73.0, -69.0, -65.0, -61.0):
    detail(f"ConcTruss{z}", (-39.9, 5.62, z - 0.14), (-6.9, 6.0, z + 0.14), "armor")
for x in (-36.2, -25.0, -10.1):
    detail(f"ConcTray{x}", (x - 0.3, 5.48, -83.5), (x + 0.3, 5.62, -58.5), "dark")
    detail(f"ConcCove{x}", (x + 0.9, 5.54, -82.5), (x + 2.3, 5.6, -59.5), "light_warm")
detail("ConcPipe", (-39.75, 5.3, -83.5), (-39.55, 5.55, -58.5), "pipe")
detail("ConcBandN", (-39.8, 5.3, -58.36), (-6.9, 5.7, -58.2), "armor")
detail("ConcBandW", (-39.8, 5.3, -83.8), (-39.64, 5.7, -58.4), "armor")
detail("ConcBandS", (-39.8, 5.3, -83.8), (-6.9, 5.7, -83.64), "armor")
detail("ConcFloorW", (-39.75, 0.0, -83.8), (-39.6, 0.015, -58.4), "dark")
detail("ConcFloorN", (-39.8, 0.0, -58.42), (-6.9, 0.015, -58.28), "dark")

# extra warm light at the hangar mouth
EXTRA_LIGHTS = '''
[node name="HangarMouthLightL" type="OmniLight3D" parent="."]
position = Vector3(-14, 15.5, 1)
light_color = Color(1, 0.92, 0.78, 1)
light_energy = 2.0
omni_range = 30.0

[node name="HangarMouthLightR" type="OmniLight3D" parent="."]
position = Vector3(14, 15.5, 1)
light_color = Color(1, 0.92, 0.78, 1)
light_energy = 2.0
omni_range = 30.0
'''

# --------------------------------------------------------------------------------------------- gameplay nodes
TAIL = '''
[node name="DockingPort" type="Node3D" parent="." node_paths=PackedStringArray("StationGrid")]
position = Vector3(0, 1.66, -25)
rotation = Vector3(0, 3.14159, 0)
script = ExtResource("3_port")
StationGrid = NodePath("../Hull")
DeckStand = Vector3(9, 0, -25)

[node name="Gantry" type="Node3D" parent="." node_paths=PackedStringArray("Port")]
position = Vector3(8.5, 1.2, -25)
script = ExtResource("4_gantry")
Port = NodePath("../DockingPort")

[node name="HangarDoor" type="Node3D" parent="." node_paths=PackedStringArray("Grid")]
position = Vector3(0, 1.5, -56)
script = ExtResource("5_door")
Grid = NodePath("../Hull")

[node name="Lift" type="Node3D" parent="." node_paths=PackedStringArray("Grid")]
position = Vector3(3.8, 0, -83.2)
script = ExtResource("6_lift")
Grid = NodePath("../Hull")

[node name="RideButton" type="Node3D" parent="Lift" node_paths=PackedStringArray("Lift")]
position = Vector3(-0.9, 1.1, 0.9)
script = ExtResource("7_button")
Lift = NodePath("..")

[node name="Mesh" type="MeshInstance3D" parent="Lift/RideButton"]
mesh = SubResource("MESH_button")

[node name="CallDown" type="Node3D" parent="." node_paths=PackedStringArray("Lift")]
position = Vector3(2.2, 1.3, -81.6)
script = ExtResource("7_button")
Lift = NodePath("../Lift")
Level = 0

[node name="Mesh" type="MeshInstance3D" parent="CallDown"]
mesh = SubResource("MESH_button")

[node name="CallUp" type="Node3D" parent="." node_paths=PackedStringArray("Lift")]
position = Vector3(2.2, 11.3, -81.6)
script = ExtResource("7_button")
Lift = NodePath("../Lift")
Level = 1

[node name="Mesh" type="MeshInstance3D" parent="CallUp"]
mesh = SubResource("MESH_button")

[node name="OpsDisplay" type="Label3D" parent="." node_paths=PackedStringArray("Port")]
position = Vector3(-5.9, 2.4, -79)
rotation = Vector3(0, 1.5708, 0)
pixel_size = 0.004
modulate = Color(0.55, 0.9, 1, 1)
font_size = 48
outline_size = 0
horizontal_alignment = 0
text = "OPERATIONS"
script = ExtResource("8_ops")
Port = NodePath("../DockingPort")

[node name="TradeTerminal" type="Node3D" parent="." node_paths=PackedStringArray("Port")]
position = Vector3(-5.95, 1.45, -76)
rotation = Vector3(0, 1.5708, 0)
script = ExtResource("9_trade")
Port = NodePath("../DockingPort")
SizeM = Vector2(0.8, 0.5)

[node name="ShipyardKiosk" type="Node3D" parent="." node_paths=PackedStringArray("Port")]
position = Vector3(-5.95, 1.5, -81.5)
rotation = Vector3(0, 1.5708, 0)
script = ExtResource("12_yard")
Port = NodePath("../DockingPort")

[node name="ShipCatalogKiosk" type="Node3D" parent="."]
position = Vector3(-5.95, 1.5, -80.0)
rotation = Vector3(0, 1.5708, 0)
script = ExtResource("13_catalog")
ScreenM = Vector2(0.9, 0.65)

SHOWROOM
[node name="HangarLight" type="OmniLight3D" parent="."]
position = Vector3(0, 15, -25)
light_energy = 8.0
light_specular = 0.3
omni_range = 70.0
omni_attenuation = 0.6

[node name="CorridorLight" type="OmniLight3D" parent="."]
position = Vector3(0, 3, -65)
light_color = Color(1, 0.95, 0.87, 1)
light_energy = 2.4
light_specular = 0.2
omni_range = 12.0

[node name="OpsLight" type="OmniLight3D" parent="."]
position = Vector3(0, 3.6, -79)
light_color = Color(1, 0.95, 0.87, 1)
light_energy = 3.2
light_specular = 0.2
omni_range = 14.0

[node name="DeckLight" type="OmniLight3D" parent="."]
position = Vector3(0, 13.6, -76)
light_color = Color(1, 0.95, 0.87, 1)
light_energy = 2.2
light_specular = 0.2
omni_range = 14.0

[node name="Infirmary" type="Marker3D" parent="Hull"]
transform = Transform3D(-1, 0, 0, 0, 1, 0, 0, 0, -1, -17.25, 0, -97.2)

[node name="Concourse" type="Node3D" parent="Hull" node_paths=PackedStringArray("Port")]
script = ExtResource("10_concourse")
Port = NodePath("../../DockingPort")

[node name="StationLife" type="Node" parent="." node_paths=PackedStringArray("Grid")]
script = ExtResource("11_life")
Grid = NodePath("../Hull")

[node name="FleetConsole" type="Node3D" parent="."]
position = Vector3(-5.95, 1.45, -73.5)
rotation = Vector3(0, 1.5708, 0)
script = ExtResource("fleet_console")
SizeM = Vector2(0.7, 0.45)
'''

# --------------------------------------------------------------------------------------------- self-check
ZONES = [
    ("hangar", (-25.0, 0.0, -55.0), (25.0, 18.0, 6.9)),
    ("corridor", (-2.0, 0.0, -73.0), (2.0, 3.5, -57.0)),
    ("passage", (-6.6, 0.0, -66.0), (-2.0, 3.5, -63.0)),
    ("ops", (-6.0, 0.0, -85.0), (6.0, 4.2, -73.2)),
    ("shaft", (2.6, 4.4, -84.3), (5.0, 9.6, -82.0)),
    ("deck", (-6.0, 10.0, -85.0), (6.0, 14.0, -73.0)),
    ("concourse", (-40.0, 0.0, -84.0), (-6.8, 6.0, -58.2)),
    ("block", (-40.0, 0.0, -100.0), (-8.0, 3.0, -84.2)),
    ("approach", (-24.9, 0.1, 7.0), (24.9, 17.9, 40.0)),
    ("window_view", (-5.9, 10.5, -86.6), (5.9, 13.3, -85.3)),
]
bad = []
for name, lo, hi in skin_boxes:
    for zn, zlo, zhi in ZONES:
        a = [v + 0.05 for v in zlo]
        b = [v - 0.05 for v in zhi]
        if all(lo[i] < b[i] and hi[i] > a[i] for i in range(3)):
            bad.append(f"{name} cuts into {zn}")
if bad:
    raise SystemExit("outer hull parts inside a clear space:\n  " + "\n  ".join(bad))

# Route self-check: every hub layout link stays clear of hull and trim at chest height (y 1.3).
# Mirrors the TD-085 smoke check so a new trim box cannot block an NPC route unnoticed.
import json
layout = json.load(open("Data/Stations/halden_stations.json"))["layouts"][0]
pos = layout["nodes"]
all_boxes = skin_boxes + detail_boxes

def _link_blocked(a, b, lo, hi):
    if not (lo[1] < 1.3 < hi[1]):
        return False
    t0, t1 = 0.0, 1.0
    for i, av, bv in ((0, a[0], b[0]), (2, a[2], b[2])):
        d = bv - av
        if abs(d) < 1e-9:
            if av < lo[i] or av > hi[i]:
                return False
        else:
            ta, tb = (lo[i] - av) / d, (hi[i] - av) / d
            if ta > tb:
                ta, tb = tb, ta
            t0, t1 = max(t0, ta), min(t1, tb)
            if t0 > t1:
                return False
    return True

blocked = []
for link in layout["links"]:
    a, b = link[0], link[1]
    for nm, lo, hi in all_boxes:
        if _link_blocked(pos[a], pos[b], lo, hi):
            blocked.append(f"{nm} blocks {a}-{b}")
if blocked:
    raise SystemExit("trim inside an NPC route at chest height:\n  " + "\n  ".join(blocked))

# ConcourseBuilder's crates, solid at run time
CRATES = [("CrateA", (-23.5, 0, -52), (-21.5, 2, -50)), ("CrateB", (-23.5, 0, -49.5), (-21.5, 2, -47.5)), ("CrateC", (-23.5, 2, -52), (-21.5, 4, -50))]

# --------------------------------------------------------------------------------------------- write scene
HEADER_EXT = '''[ext_resource type="Script" path="res://World/Stations/MeshColliders.cs" id="1_colliders"]
[ext_resource type="Script" path="res://Gameplay/Ships/ShipInterior.cs" id="2_grid"]
[ext_resource type="Script" path="res://Gameplay/Ships/DockingPort.cs" id="3_port"]
[ext_resource type="Script" path="res://Gameplay/Interaction/BoardingGantry.cs" id="4_gantry"]
[ext_resource type="Script" path="res://Gameplay/Interaction/Door.cs" id="5_door"]
[ext_resource type="Script" path="res://Gameplay/Interaction/Elevator.cs" id="6_lift"]
[ext_resource type="Script" path="res://Gameplay/Interaction/ElevatorButton.cs" id="7_button"]
[ext_resource type="Script" path="res://World/Stations/OperationsDisplay.cs" id="8_ops"]
[ext_resource type="Script" path="res://Gameplay/Interaction/TradeTerminal.cs" id="9_trade"]
[ext_resource type="Script" path="res://World/Stations/ConcourseBuilder.cs" id="10_concourse"]
[ext_resource type="Script" path="res://World/Stations/StationLife.cs" id="11_life"]
[ext_resource type="Script" path="res://Gameplay/Interaction/ShipyardKiosk.cs" id="12_yard"]
[ext_resource type="Script" path="res://Gameplay/Interaction/ShipCatalogKiosk.cs" id="13_catalog"]
[ext_resource type="Script" path="res://Gameplay/Interaction/FleetConsole.cs" id="fleet_console"]
''' + surfaces.ext_resources()
body_mat = None
button_mat = sub("StandardMaterial3D", {"shading_mode": 0, "albedo_color": col(0.30, 0.85, 1.0, 1.0)})
TAIL = TAIL.replace("MESH_button", sub("BoxMesh", {"material": f'SubResource("{button_mat}")', "size": vec((0.25, 0.35, 0.1))}))
# Shipyard showroom on the hangar's back wall: a screen for every ship Highport sells but the first (the ops room kiosk's)
OFFERS = [o["ship"] for o in json.load(open("Data/Economy/halden_economy.json"))["shipyard"] if "veyra_highport" in o["stations"]][1:]
assert len(OFFERS) <= 12, "the showroom wall is full"
TAIL = TAIL.replace("SHOWROOM", "\n".join(f'''[node name="Showroom_{ship}" type="Node3D" parent="." node_paths=PackedStringArray("Port")]
position = Vector3({4.4 + 1.7 * i:.4g}, 1.5, -54.88)
script = ExtResource("12_yard")
Port = NodePath("../DockingPort")
ShipId = "{ship}"
ScreenM = Vector2(1.12, 0.8)
''' for i, ship in enumerate(OFFERS)))
assert body_mat is None

ROOT = '''[node name="Highport" type="AnimatableBody3D"]
script = ExtResource("1_colliders")

[node name="Hull" type="Node3D" parent="."]
script = ExtResource("2_grid")

[node name="Exterior" type="Node3D" parent="Hull"]

[node name="Detail" type="Node3D" parent="Hull"]
'''

fit_ext, fit_nodes = highport_detail.build(sub, skin_boxes, [(n, [c - s / 2 for c, s in zip(at, size)], [c + s / 2 for c, s in zip(at, size)]) for n, at, size, _ in ORIGINAL]
                                           + detail_boxes + CRATES, ZONES)
HEADER_EXT += fit_ext
n_ext = HEADER_EXT.count("[ext_resource")
scene = f'[gd_scene load_steps={n_ext + len(subs) + 2} format=3]\n\n'
scene += HEADER_EXT + "\n"
scene += "\n".join(subs) + "\n"
scene += ROOT
# hull meshes (scripted groups are declared after the first hull meshes, so reparent the groups above the meshes)
# Move the Exterior/Detail group node declarations after all mesh nodes would be wrong for parent lookup? Godot is fine
# with parent nodes declared first; meshes below use "Hull/Exterior" and "Hull/Detail" which already exist.
scene += "\n".join(nodes) + "\n"
scene += TAIL
scene += EXTRA_LIGHTS
scene += fit_nodes
with open(OUT, "w") as f:
    f.write(scene)

n_skin = len(skin_boxes)
n_detail = len(detail_boxes)
print(f"{OUT}: {count['n']} hull meshes ({n_skin} skin, {n_detail} interior detail), {len(subs)} sub-resources")
