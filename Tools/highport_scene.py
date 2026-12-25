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
import math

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


M = {
    "hull": 'ExtResource("m_hull")',
    "panel": 'ExtResource("m_panel")',
    "deck": 'ExtResource("m_deck")',
}


def paint(name, r, g, b, metallic=0.5, rough=0.6, emit=None, energy=1.0, alpha=None, unshaded=False):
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
paint("armor", 0.26, 0.29, 0.33, 0.65, 0.50)
paint("dark", 0.07, 0.08, 0.10, 0.55, 0.60)
paint("white", 0.72, 0.74, 0.76, 0.30, 0.55)
paint("hazard", 0.86, 0.62, 0.12, 0.15, 0.75)
paint("pad", 0.85, 0.62, 0.15, 0.20, 0.80)
paint("radiator", 0.45, 0.30, 0.20, 0.70, 0.35)
paint("solar", 0.05, 0.09, 0.20, 0.50, 0.15)
paint("crate", 0.36, 0.40, 0.30, 0.10, 0.80)
paint("crate2", 0.50, 0.33, 0.18, 0.10, 0.80)
paint("fabric", 0.30, 0.42, 0.52, 0.0, 0.95)
paint("glass", 0.55, 0.70, 0.80, 0.90, 0.05, alpha=0.12)
paint("button", 0.30, 0.85, 1.0, 0.0, 0.4, unshaded=True)
paint("light_warm", 1.0, 0.92, 0.78, 0.0, 0.5, emit=(1.0, 0.92, 0.78), energy=2.5)
paint("light_cyan", 0.30, 0.85, 1.0, 0.0, 0.5, emit=(0.30, 0.85, 1.0), energy=2.5)
paint("light_red", 1.0, 0.15, 0.10, 0.0, 0.5, emit=(1.0, 0.15, 0.10), energy=2.0)
paint("light_green", 0.20, 1.0, 0.40, 0.0, 0.5, emit=(0.20, 1.0, 0.40), energy=2.0)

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
    lo = [min(a, b) for a, b in zip(lo, hi)]
    hi = [max(a, b) for a, b in zip(lo, hi)]
    center = [(a + b) / 2 for a, b in zip(lo, hi)]
    size = [b - a for a, b in zip(lo, hi)]
    box(parent, name, center, size, m)


def cyl(parent, name, center, radius, height, m, rot=None, top=None, segments=16):
    sid = sub("CylinderMesh", {
        "material": M[m],
        "top_radius": f"{radius if top is None else top:.4g}",
        "bottom_radius": f"{radius:.4g}",
        "height": f"{height:.4g}",
        "radial_segments": segments,
    })
    mesh_node(parent, name, sid, center, rot)


HULL = "Hull"
SKIN = "Hull/Exterior"
DETAIL = "Hull/Detail"


def skin(name, lo, hi, m):
    span(SKIN, name, lo, hi, m)
    skin_boxes.append((name, [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]))


def detail(name, lo, hi, m):
    span(DETAIL, name, lo, hi, m)
    detail_boxes.append((name, [min(a, b) for a, b in zip(lo, hi)], [max(a, b) for a, b in zip(lo, hi)]))


# --------------------------------------------------------------------------------------------- original structure
# Names, places and sizes are as before: gameplay, crew rota and smoke tests depend on them.
ORIGINAL = [
    ("Floor", (0, -1, -25), (54, 2, 64), "deck"),
    ("Ceiling", (0, 19, -25), (54, 2, 64), "panel"),
    ("WallL", (-26, 9, -25), (2, 18, 64), "panel"),
    ("WallR", (26, 9, -25), (2, 18, 64), "panel"),
    ("BackL", (-13.25, 9, -56), (23.5, 18, 2), "panel"),
    ("BackR", (13.25, 9, -56), (23.5, 18, 2), "panel"),
    ("BackLintel", (0, 10.5, -56), (3, 15, 2), "panel"),
    ("PadMarking", (0, 0.025, -25), (16, 0.05, 18), "pad"),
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
        detail(f"HangarRibGlow{s}{z}", (sx * 24.62, 9.0, z - 0.08), (sx * 24.55, 14.0, z + 0.08), "light_cyan")
detail("BackSkirtL", (-25.0, 0.0, -55.0), (-1.9, 0.55, -54.72), "dark")
detail("BackSkirtR", (1.9, 0.0, -55.0), (25.0, 0.55, -54.72), "dark")
detail("BackStripeL", (-25.0, 4.8, -55.0), (-1.9, 5.2, -54.86), "white")
detail("BackStripeR", (1.9, 4.8, -55.0), (25.0, 5.2, -54.86), "white")
for z in (-50.0, -40.0, -30.0, -20.0, -10.0, 0.0):
    detail(f"HangarBeam{z}", (-25.0, 17.25, z - 0.3), (25.0, 18.0, z + 0.3), "armor")
for x in (-16.0, 0.0, 16.0):
    detail(f"CeilLight{x}", (x - 0.5, 17.84, -54.0), (x + 0.5, 17.96, 6.0), "light_warm")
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
detail("CorCeilStrip", (-0.3, 3.42, -72.0), (0.3, 3.5, -58.0), "light_warm")
for z in (-70.0, -66.0, -62.0, -58.5):
    detail(f"CorBeam{z}", (-2.0, 3.3, z - 0.14), (2.0, 3.5, z + 0.14), "armor")
for sx, zs in ((-1, (-71.0, -59.5)), (1, (-71.0, -66.0, -62.0, -59.0))):
    for z in zs:
        detail(f"CorWallRib{sx}{z}", (sx * 2.0, 0.0, z - 0.16), (sx * 1.86, 3.5, z + 0.16), "armor")
detail("OpsLintelHazard", (-2.0, 3.5, -72.84), (2.0, 3.68, -72.8), "hazard")
for z, m in ((-66.0, "dark"), (-63.0, "dark")):
    detail(f"PassSkirt{z}", (-6.6, 0.0, z), (-2.0, 0.35, z + 0.14), m)
detail("PassCeilStrip", (-6.2, 3.42, -64.6), (-2.4, 3.5, -64.4), "light_warm")

# --------------------------------------------------------------------------------------------- interior detail: ops room
for sx in (-1, 1):
    detail(f"OpsSkirt{sx}", (sx * 6.0, 0.0, -85.0), (sx * 5.85, 0.4, -72.8), "dark")
    detail(f"OpsStripe{sx}", (sx * 6.0, 3.0, -85.0), (sx * 5.9, 3.2, -72.8), "white")
    detail(f"OpsFrontSkirt{sx}", (sx * 6.0, 0.0, -73.0), (sx * 2.0, 0.4, -72.86), "dark")
    detail(f"OpsFrontStripe{sx}", (sx * 6.0, 3.0, -73.0), (sx * 2.0, 3.2, -72.9), "white")
detail("OpsBackSkirt", (-6.0, 0.0, -85.0), (6.0, 0.4, -84.86), "dark")
for x0, x1 in ((-4.8, -1.6), (-1.2, 1.2)):
    detail(f"OpsCeilLight{x0}", (x0, 4.1, -84.4), (x1, 4.18, -73.6), "light_warm")
# back wall console with a glowing screen
detail("OpsConsoleBase", (-1.6, 0.0, -84.86), (2.0, 0.9, -84.35), "dark")
detail("OpsConsoleTop", (-1.7, 0.9, -84.86), (2.1, 1.0, -84.3), "trim")
detail("OpsConsoleScreen", (-1.35, 1.1, -84.42), (1.75, 1.75, -84.34), "light_cyan")
# east wall console and wall screens
detail("EastConsoleBase", (5.5, 0.0, -80.4), (6.0, 0.95, -74.2), "dark")
detail("EastConsoleTop", (5.45, 0.95, -80.5), (6.0, 1.02, -74.1), "trim")
for z0, z1 in ((-79.2, -77.8), (-77.0, -75.6)):
    detail(f"EastScreen{z0}", (5.9, 1.6, z0), (5.98, 2.4, z1), "light_cyan")

# --------------------------------------------------------------------------------------------- interior detail: observation deck
for sx in (-1, 1):
    detail(f"DeckSkirt{sx}", (sx * 6.0, 10.0, -85.0), (sx * 5.85, 10.4, -73.0), "dark")
    detail(f"DeckPanel{sx}", (sx * 6.0, 11.2, -82.0), (sx * 5.94, 12.2, -80.0), "light_cyan")
    detail(f"DeckPanelB{sx}", (sx * 6.0, 11.2, -78.0), (sx * 5.94, 12.2, -76.0), "light_cyan")
detail("DeckFrontSkirt", (-6.0, 10.0, -73.0), (6.0, 10.4, -72.86), "dark")
detail("DeckBackSkirt", (-6.0, 10.0, -85.0), (6.0, 10.4, -84.86), "dark")
detail("DeckCeilStrip", (-2.5, 13.84, -84.0), (2.5, 13.94, -74.0), "light_warm")
# window frame and mullions on the inside
detail("WinFrameBot", (-6.0, 10.4, -85.0), (6.0, 10.52, -84.88), "trim")
detail("WinFrameTop", (-6.0, 13.28, -85.0), (6.0, 13.4, -84.88), "trim")
detail("WinFrameL", (-6.0, 10.4, -85.0), (-5.88, 13.4, -84.88), "trim")
detail("WinFrameR", (5.88, 10.4, -85.0), (6.0, 13.4, -84.88), "trim")
detail("WinMullionA", (-2.0, 10.52, -85.0), (-1.92, 13.28, -84.9), "trim")
detail("WinMullionB", (1.92, 10.52, -85.0), (2.0, 13.28, -84.9), "trim")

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

[node name="HangarLight" type="OmniLight3D" parent="."]
position = Vector3(0, 15, -25)
light_energy = 8.0
omni_range = 70.0
omni_attenuation = 0.6

[node name="CorridorLight" type="OmniLight3D" parent="."]
position = Vector3(0, 3, -65)
light_energy = 1.5
omni_range = 12.0

[node name="OpsLight" type="OmniLight3D" parent="."]
position = Vector3(0, 3.6, -79)
light_energy = 2.0
omni_range = 14.0

[node name="DeckLight" type="OmniLight3D" parent="."]
position = Vector3(0, 13.6, -76)
light_energy = 1.5
omni_range = 14.0

[node name="Infirmary" type="Marker3D" parent="Hull"]
transform = Transform3D(-1, 0, 0, 0, 1, 0, 0, 0, -1, -17.25, 0, -97.2)

[node name="Concourse" type="Node3D" parent="Hull" node_paths=PackedStringArray("Port")]
script = ExtResource("10_concourse")
Port = NodePath("../../DockingPort")

[node name="StationLife" type="Node" parent="." node_paths=PackedStringArray("Grid")]
script = ExtResource("11_life")
Grid = NodePath("../Hull")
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
[ext_resource type="Material" path="res://Assets/Materials/hull_plates.tres" id="m_hull"]
[ext_resource type="Material" path="res://Assets/Materials/interior_panels.tres" id="m_panel"]
[ext_resource type="Material" path="res://Assets/Materials/deck_plate.tres" id="m_deck"]
'''
body_mat = None
button_mat = sub("StandardMaterial3D", {"shading_mode": 0, "albedo_color": col(0.30, 0.85, 1.0, 1.0)})
TAIL = TAIL.replace("MESH_button", sub("BoxMesh", {"material": f'SubResource("{button_mat}")', "size": vec((0.25, 0.35, 0.1))}))
assert body_mat is None

ROOT = '''[node name="Highport" type="AnimatableBody3D"]
script = ExtResource("1_colliders")

[node name="Hull" type="Node3D" parent="."]
script = ExtResource("2_grid")

[node name="Exterior" type="Node3D" parent="Hull"]

[node name="Detail" type="Node3D" parent="Hull"]
'''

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
with open(OUT, "w") as f:
    f.write(scene)

n_skin = len(skin_boxes)
n_detail = len(detail_boxes)
print(f"{OUT}: {count['n']} hull meshes ({n_skin} skin, {n_detail} interior detail), {len(subs)} sub-resources")
