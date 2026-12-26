#!/usr/bin/env python3
"""Generates Scenes/Ships/Petrel.tscn (TD-086): the Petrel GS-1's hull, interior, stations and fittings.

Plain materials, full geometry (core first, art later). Run from the repo root: python3 Tools/petrel_scene.py
Ship frame: +X starboard, +Y up, -Z forward. Main deck top at y = -0.5; data in Data/Ships/petrel_gs1.json.
Every MeshInstance3D under Hull becomes walkable collision (ShipInterior), so the interior is closed by real walls.
"""
import math

import petrel_detail
import surfaces

OUT = "Scenes/Ships/Petrel.tscn"
DECK = -0.5          # deck top
CEIL = 1.9           # crew/bridge/engineering ceiling underside
CARGO_CEIL = 2.4

subs = []            # (id, text)
sub_ids = {}
nodes = []           # text blocks


def sub(kind, props):
    key = (kind, tuple(sorted(props.items())))
    if key in sub_ids:
        return sub_ids[key]
    sid = f"s{len(subs)}"
    sub_ids[key] = sid
    body = "\n".join(f"{k} = {v}" for k, v in props.items())
    subs.append(f'[sub_resource type="{kind}" id="{sid}"]\n{body}\n')
    return sid


def color(r, g, b, a=1.0):
    return f"Color({r}, {g}, {b}, {a})"


def mat(r, g, b, metallic=0.5, rough=0.6, emit=None, energy=1.0, alpha=None, **surface):
    """Plain material for lights and glass; everything solid is a worn built surface (surfaces.py), one id per mesh shape."""
    if emit is None and alpha is None:
        return tuple(sub("ShaderMaterial", surfaces.params((r, g, b), metallic, rough, round_part=rp, **surface)) for rp in (False, True))
    p = {"albedo_color": color(r, g, b, 1.0 if alpha is None else alpha), "metallic": metallic, "roughness": rough}
    if alpha is not None:
        p["transparency"] = 1
    if emit:
        p["emission_enabled"] = "true"
        p["emission"] = color(*emit)
        p["emission_energy_multiplier"] = energy
    return sub("StandardMaterial3D", p)


EXT = {"hull": 'ExtResource("m_hull")', "deck": 'ExtResource("m_deck")', "panel": 'ExtResource("m_panel")'}
M = {
    "hull": None, "deck": None, "panel": None,
    "hull2": mat(0.42, 0.44, 0.46, 0.2, 0.5, plate=(1.2, 0.8), fasteners=True),
    "armor": mat(0.30, 0.32, 0.34, 0.25, 0.5, plate=(1.4, 1.0), fasteners=True, bevel=0.02, wear=0.55),
    "dark": mat(0.10, 0.11, 0.12, 0.6, 0.6),
    "trim": mat(0.18, 0.19, 0.2, 0.7, 0.45),
    "frame": mat(0.24, 0.25, 0.27, 0.8, 0.4),
    "glass": mat(0.5, 0.7, 0.8, 0.9, 0.03, alpha=0.08),
    "seat": mat(0.95, 0.90, 0.84, 0.0, 0.8, tile="leather", wear=0, grime=0.2, bevel=0.03),
    "console": mat(0.08, 0.09, 0.1, 0.3, 0.5, plate=(0.4, 0.3), seam=0.003, bevel=0.008, wear=0.3),
    "screen": mat(0.02, 0.04, 0.05, 0.2, 0.3, emit=(0.25, 0.6, 0.8), energy=0.25),
    "warn": mat(0.85, 0.62, 0.1, 0.2, 0.6),
    "red": mat(0.7, 0.08, 0.06, 0.2, 0.5),
    "green_light": mat(0.1, 0.8, 0.3, 0.0, 0.5, emit=(0.2, 1, 0.4), energy=3.0),
    "red_light": mat(0.8, 0.1, 0.1, 0.0, 0.5, emit=(1, 0.15, 0.1), energy=3.0),
    "white_light": mat(0.9, 0.9, 0.9, 0.0, 0.5, emit=(1, 0.95, 0.85), energy=2.0),
    "strip": None,
    "nozzle": mat(0.05, 0.05, 0.05, 0.6, 0.4, emit=(0.45, 0.75, 1), energy=6.0),
    "bell": mat(0.16, 0.14, 0.13, 0.9, 0.35),
    "radiator": mat(0.55, 0.38, 0.22, 0.8, 0.35),
    "crate": mat(0.36, 0.40, 0.30, 0.1, 0.8),
    "crate2": mat(0.50, 0.33, 0.18, 0.1, 0.8),
    "fabric": mat(0.55, 0.65, 0.80, 0.0, 0.95, tile="fabric", wear=0, grime=0.2, bevel=0.03),
    "rubber": mat(0.35, 0.35, 0.35, 0.0, 0.95, tile="rubber", wear=0),
    "pipe": mat(0.45, 0.40, 0.30, 0.8, 0.4),
}
M["strip"] = "strip_mat"


FILES = {"hull": "hull_plates", "deck": "deck_plate", "panel": "interior_panels"}


def matref(name, round_part=False):
    if name in EXT and not round_part:
        return EXT[name]
    if name in EXT:
        return f'SubResource("{sub("ShaderMaterial", surfaces.params(**surfaces.SHARED[FILES[name]], round_part=True))}")'
    m = M[name]
    return f'SubResource("{m[round_part] if isinstance(m, tuple) else m}")'


def vec(v):
    return f"Vector3({v[0]:.4g}, {v[1]:.4g}, {v[2]:.4g})"


count = {"n": 0}


def mesh_node(parent, name, mesh_id, pos, rot=None):
    count["n"] += 1
    lines = [f'[node name="{name}" type="MeshInstance3D" parent="{parent}"]']
    lines.append(f"position = {vec(pos)}")
    if rot:
        lines.append(f"rotation = {vec(rot)}")
    lines.append(f'mesh = SubResource("{mesh_id}")')
    nodes.append("\n".join(lines) + "\n")


names = set()


def uniq(name):
    n, i = name, 1
    while n in names:
        i += 1
        n = f"{name}{i}"
    names.add(n)
    return n


aabbs = []          # (parent, name, lo, hi) for the walkable-space self-check


def box(parent, name, center, size, m="hull", rot=None):
    if not rot:
        aabbs.append((parent, name, [c - s / 2 for c, s in zip(center, size)], [c + s / 2 for c, s in zip(center, size)]))
    props = {"material": matref(m), "size": vec(size)}
    if m == "strip":
        props["resource_local_to_scene"] = "true"   # each ship's strips follow its own alarm light (as strip_mat does)
    sid = sub("BoxMesh", props)
    mesh_node(parent, uniq(name), sid, center, rot)


def span(parent, name, lo, hi, m="hull"):
    """Box between two corners."""
    c = [(a + b) / 2 for a, b in zip(lo, hi)]
    s = [abs(b - a) for a, b in zip(lo, hi)]
    box(parent, name, c, s, m)


def cyl(parent, name, center, radius, height, m="hull", rot=None, top=None, segments=16):
    r = max(radius, radius if top is None else top)
    half = [r, height / 2, r] if not rot else ([r, r, height / 2] if rot == ALONG_Z else [height / 2, r, r])
    aabbs.append((parent, name, [c - h for c, h in zip(center, half)], [c + h for c, h in zip(center, half)]))
    sid = sub("CylinderMesh", {"material": matref(m, True), "top_radius": f"{radius if top is None else top:.4g}",
                               "bottom_radius": f"{radius:.4g}", "height": f"{height:.4g}", "radial_segments": segments})
    mesh_node(parent, uniq(name), sid, center, rot)


ALONG_Z = (math.pi / 2, 0, 0)   # cylinder axis (Y) along -Z/+Z
ALONG_X = (0, 0, math.pi / 2)

S, I, X = "Hull", "Hull/Interior", "Hull/Exterior"

# --------------------------------------------------------------------------------------------- structure (walkable)
# Floors (top at DECK)
span(S, "FloorBridge", (-2.2, DECK - 0.1, -15.4), (2.2, DECK, -10.0), "deck")
span(S, "FloorCrew", (-2.2, DECK - 0.1, -10.0), (2.2, DECK, -2.0), "deck")
span(S, "FloorAirlock", (-3.8, DECK - 0.1, -6.2), (-2.2, DECK, -4.2), "deck")
span(S, "FloorCargo", (-3.0, DECK - 0.1, -2.0), (3.0, DECK, 7.0), "deck")
span(S, "FloorEngineering", (-2.4, DECK - 0.1, 7.0), (2.4, DECK, 11.4), "deck")
# Ceilings
span(S, "CeilingBridge", (-2.3, CEIL, -15.5), (2.3, CEIL + 0.1, -10.0), "panel")
span(S, "CeilingCrewFwd", (-2.3, CEIL, -10.0), (2.3, CEIL + 0.1, -3.7), "panel")
span(S, "CeilingCrewL", (-2.3, CEIL, -3.7), (-0.5, CEIL + 0.1, -2.75), "panel")
span(S, "CeilingCrewR", (0.5, CEIL, -3.7), (2.3, CEIL + 0.1, -2.75), "panel")
span(S, "CeilingCrewAft", (-2.3, CEIL, -2.75), (2.3, CEIL + 0.1, -2.0), "panel")
span(S, "CeilingAirlock", (-3.9, CEIL, -6.3), (-2.3, CEIL + 0.1, -4.1), "panel")
span(S, "CeilingCargo", (-3.1, CARGO_CEIL, -2.0), (3.1, CARGO_CEIL + 0.1, 7.0), "panel")
span(S, "CeilingEngineering", (-2.5, CEIL, 7.0), (2.5, CEIL + 0.1, 11.5), "panel")
# Bridge walls and forward glazing
for sx, n in ((-1, "L"), (1, "R")):
    span(S, f"BridgeWallLow{n}", (sx * 2.2, DECK, -15.5), (sx * 2.4, 0.45, -10.0), "panel")
    span(S, f"BridgeWallHigh{n}", (sx * 2.2, 1.6, -15.5), (sx * 2.4, CEIL, -10.0), "panel")
    for k, (z0, z1) in enumerate(((-15.5, -14.6), (-13.4, -12.9), (-11.1, -10.0))):
        span(S, f"BridgeWallPost{n}", (sx * 2.2, 0.45, z0), (sx * 2.4, 1.6, z1), "panel")
    for k, (z0, z1) in enumerate(((-14.6, -13.4), (-12.9, -11.1))):
        span(X, f"SideWindow{n}", (sx * 2.28, 0.45, z0), (sx * 2.32, 1.6, z1), "glass")
span(S, "BridgeFrontLow", (-2.4, DECK, -15.6), (2.4, 0.35, -15.4), "panel")
for x0, x1 in ((-2.4, -2.05), (-0.85, -0.65), (0.65, 0.85), (2.05, 2.4)):
    span(S, "BridgeFrontPost", (x0, 0.35, -15.6), (x1, CEIL + 0.1, -15.4), "frame")
for x0, x1 in ((-2.05, -0.85), (-0.65, 0.65), (0.85, 2.05)):
    span(X, "Windscreen", (x0, 0.35, -15.53), (x1, CEIL, -15.47), "glass")
span(S, "BridgeFrontHeader", (-2.4, CEIL, -15.6), (2.4, CEIL + 0.2, -15.4), "frame")
# Bridge/crew bulkhead (door 0.9 x 2.0)
span(S, "BulkheadBridgeL", (-2.4, DECK, -10.1), (-0.45, CEIL, -9.9), "panel")
span(S, "BulkheadBridgeR", (0.45, DECK, -10.1), (2.4, CEIL, -9.9), "panel")
span(S, "BulkheadBridgeHeader", (-0.45, 1.5, -10.1), (0.45, CEIL, -9.9), "panel")
# Crew deck walls (port wall: airlock door 0.9 wide at z -5.2)
span(S, "CrewWallPortFwd", (-2.4, DECK, -10.0), (-2.2, CEIL, -5.65), "panel")
span(S, "CrewWallPortAft", (-2.4, DECK, -4.75), (-2.2, CEIL, -2.0), "panel")
span(S, "CrewWallPortHeader", (-2.4, 1.5, -5.65), (-2.2, CEIL, -4.75), "panel")
span(S, "CrewWallStbd", (2.2, DECK, -10.0), (2.4, CEIL, -2.0), "panel")
# Airlock chamber
# outer wall with the hatch opening (1.1 x 2.0 at z -5.2): the Airlock component draws the sliding hatch (TD-083)
span(S, "AirlockOuterWallFwd", (-4.0, DECK, -6.3), (-3.8, CEIL, -5.75), "panel")
span(S, "AirlockOuterWallAft", (-4.0, DECK, -4.65), (-3.8, CEIL, -4.1), "panel")
span(S, "AirlockOuterWallHeader", (-4.0, 1.65, -5.75), (-3.8, CEIL, -4.65), "panel")
span(S, "AirlockOuterWallSill", (-4.0, DECK, -5.75), (-3.8, -0.35, -4.65), "panel")
span(S, "AirlockFwdWall", (-4.0, DECK, -6.4), (-2.2, CEIL, -6.2), "panel")
span(S, "AirlockAftWall", (-4.0, DECK, -4.2), (-2.2, CEIL, -4.0), "panel")
# Crew/cargo bulkhead (door 1.4 x 2.1)
span(S, "BulkheadCargoL", (-3.1, DECK, -2.1), (-0.7, CARGO_CEIL, -1.9), "panel")
span(S, "BulkheadCargoR", (0.7, DECK, -2.1), (3.1, CARGO_CEIL, -1.9), "panel")
span(S, "BulkheadCargoHeader", (-0.7, 1.6, -2.1), (0.7, CARGO_CEIL, -1.9), "panel")
# Cargo walls
span(S, "CargoWallPort", (-3.2, DECK, -2.0), (-3.0, CARGO_CEIL, 7.0), "panel")
span(S, "CargoWallStbd", (3.0, DECK, -2.0), (3.2, CARGO_CEIL, 7.0), "panel")
# Cargo/engineering bulkhead (door 0.9 x 2.0)
span(S, "BulkheadEngL", (-3.1, DECK, 6.9), (-0.45, CARGO_CEIL, 7.1), "panel")
span(S, "BulkheadEngR", (0.45, DECK, 6.9), (3.1, CARGO_CEIL, 7.1), "panel")
span(S, "BulkheadEngHeader", (-0.45, 1.5, 6.9), (0.45, CARGO_CEIL, 7.1), "panel")
# Engineering walls
span(S, "EngWallPort", (-2.6, DECK, 7.0), (-2.4, CEIL, 11.5), "panel")
span(S, "EngWallStbd", (2.4, DECK, 7.0), (2.6, CEIL, 11.5), "panel")
span(S, "EngAftBulkhead", (-2.6, DECK, 11.4), (2.6, CEIL, 11.6), "panel")
# Turret compartment above the crew deck (floor = crew ceiling top at 2.0), glazed dome
TF = CEIL + 0.1
span(S, "TurretWallFwd", (-1.1, TF, -5.4), (1.1, 3.0, -5.2), "panel")
span(S, "TurretWallAft", (-1.1, TF, -2.8), (1.1, 3.0, -2.6), "panel")
span(S, "TurretWallL", (-1.2, TF, -5.4), (-1.0, 3.0, -2.6), "panel")
span(S, "TurretWallR", (1.0, TF, -5.4), (1.2, 3.0, -2.6), "panel")
for x0, x1 in ((-1.0, -0.35), (-0.25, 0.25), (0.35, 1.0)):
    span(X, "DomeFwd", (x0, 3.0, -5.33), (x1, 3.7, -5.27), "glass")
for z0, z1 in ((-5.2, -4.05), (-3.95, -2.8)):
    span(X, "DomeSideL", (-1.13, 3.0, z0), (-1.07, 3.7, z1), "glass")
    span(X, "DomeSideR", (1.07, 3.0, z0), (1.13, 3.7, z1), "glass")
span(X, "DomeAft", (-1.0, 3.0, -2.73), (1.0, 3.7, -2.67), "glass")
for x in (-1.1, -0.3, 0.3, 1.1):
    span(S, "DomeMullion", (x - 0.05, 3.0, -5.4), (x + 0.05, 4.0, -5.2), "frame")
for z in (-5.3, -4.0, -2.7):
    for x in (-1.1, 1.1):
        span(S, "DomePost", (x - 0.06, 3.0, z - 0.06), (x + 0.06, 4.0, z + 0.06), "frame")
span(S, "DomeCap", (-1.2, 4.0, -5.4), (1.2, 4.15, -2.6), "armor")

# --------------------------------------------------------------------------------------------- exterior skin and plating
# Fuselage skin around bridge + crew (outer x ±2.6, roof 2.0..2.45, belly -1.6)
for z0, z1, n in ((-15.5, -10.0, "Bridge"), (-10.0, -2.0, "Crew")):
    zs = [z0 + (z1 - z0) * k / 4 for k in range(5)]
    for a, b in zip(zs, zs[1:]):
        if n == "Crew" and a < -2.6 and b > -5.4:   # around the turret room
            for x0, x1 in ((-2.45, -1.2), (1.2, 2.45)):
                span(X, f"Roof{n}", (x0, 2.0, a + 0.02), (x1, 2.42, b - 0.02), "hull")
            if a < -5.4:
                span(X, f"Roof{n}", (-1.2, 2.0, a + 0.02), (1.2, 2.42, -5.4), "hull")
            if b > -2.6:
                span(X, f"Roof{n}", (-1.2, 2.0, -2.6), (1.2, 2.42, b - 0.02), "hull")
        else:
            span(X, f"Roof{n}", (-2.45, 2.0, a + 0.02), (2.45, 2.42, b - 0.02), "hull")
        span(X, f"Belly{n}", (-2.45, -1.62, a + 0.02), (2.45, -0.62, b - 0.02), "hull")
        for sx, s in ((-1, "L"), (1, "R")):
            if n == "Bridge":   # around the side windows: below and above the glazing only
                span(X, f"Side{n}Low{s}", (sx * 2.45, -1.4, a + 0.02), (sx * 2.62, 0.4, b - 0.02), "hull")
                span(X, f"Side{n}High{s}", (sx * 2.45, 1.65, a + 0.02), (sx * 2.62, 2.2, b - 0.02), "hull")
            elif not (s == "L" and a < -4.0 and b > -6.4):   # port: the airlock pod takes the wall
                span(X, f"Side{n}{s}", (sx * 2.45, -1.4, a + 0.02), (sx * 2.62, 2.2, b - 0.02), "hull")
        span(X, f"RoofArmor{n}", (-1.9, 2.42, a + 0.15), (1.9, 2.5, b - 0.15), "armor") if not (n == "Crew" and a < -2.6 and b > -5.4) else None
    for sx, s in ((-1, "L"), (1, "R")):
        span(X, f"Chine{n}{s}", (sx * 2.4, 2.15, z0), (sx * 2.66, 2.35, z1), "trim")
        span(X, f"Keel{n}{s}", (sx * 2.3, -1.65, z0), (sx * 2.66, -1.4, z1), "trim")
# Cargo section skin (outer x ±3.4, roof 2.5..2.95)
zs = [-2.0 + 9.0 * k / 6 for k in range(7)]
for a, b in zip(zs, zs[1:]):
    span(X, "RoofCargo", (-3.3, 2.5, a + 0.02), (3.3, 2.92, b - 0.02), "hull")
    span(X, "BellyCargo", (-3.3, -1.62, a + 0.02), (3.3, -0.62, b - 0.02), "hull")
    for sx, s in ((-1, "L"), (1, "R")):
        span(X, f"SideCargo{s}", (sx * 3.22, -1.4, a + 0.02), (sx * 3.42, 2.7, b - 0.02), "hull")
        span(X, f"SideCargoArmor{s}", (sx * 3.42, -0.9, a + 0.12), (sx * 3.5, 1.9, b - 0.12), "armor")
for sx, s in ((-1, "L"), (1, "R")):
    span(X, f"CargoShoulder{s}", (sx * 2.6, 2.4, -2.3), (sx * 3.42, 2.95, -1.9), "hull2")
    span(X, f"CargoShoulderLow{s}", (sx * 2.6, -1.62, -2.3), (sx * 3.42, 2.4, -2.0), "hull2")
    span(X, f"CargoChine{s}", (sx * 3.2, 2.7, -2.0), (sx * 3.5, 2.95, 7.0), "trim")
    span(X, f"CargoKeel{s}", (sx * 3.0, -1.66, -2.0), (sx * 3.5, -1.4, 7.0), "trim")
# Ventral cargo ramp (shut) and its hinge, frame and warning edge
span(X, "CargoRamp", (-1.6, -1.7, 1.0), (1.6, -1.62, 6.0), "hull2")
span(X, "CargoRampHinge", (-1.7, -1.72, 5.9), (1.7, -1.62, 6.1), "dark")
for x in (-1.65, 1.65):
    span(X, "CargoRampEdge", (x - 0.05, -1.72, 1.0), (x + 0.05, -1.64, 6.0), "warn")
for z in (1.6, 2.8, 4.0, 5.2):
    span(X, "CargoRampRib", (-1.5, -1.74, z - 0.05), (1.5, -1.7, z + 0.05), "trim")
# Engineering + engine section skin (outer x ±2.85)
zs = [7.0 + 10.0 * k / 5 for k in range(6)]
for a, b in zip(zs, zs[1:]):
    span(X, "RoofEngine", (-2.7, 1.95, a + 0.02), (2.7, 2.4, b - 0.02), "hull")
    span(X, "BellyEngine", (-2.7, -1.62, a + 0.02), (2.7, -0.62, b - 0.02), "hull")
    for sx, s in ((-1, "L"), (1, "R")):
        span(X, f"SideEngine{s}", (sx * 2.62, -1.4, a + 0.02), (sx * 2.85, 2.2, b - 0.02), "hull")
for sx in (-1, 1):   # the step from the wide cargo hull down to the engine hull (outside the engineering bay only)
    span(X, "CargoStepAft", (sx * 2.85, -1.62, 7.0), (sx * 3.42, 2.95, 7.15), "hull2")
span(X, "CargoStepAftTop", (-2.85, 2.45, 7.0), (2.85, 2.95, 7.15), "hull2")
span(X, "AftFairing", (-2.7, -1.3, 16.9), (2.7, 2.1, 17.2), "dark")
span(X, "AftFairingFrame", (-2.85, -1.4, 16.95), (2.85, -1.2, 17.25), "trim")
span(X, "AftFairingFrameTop", (-2.85, 2.0, 16.95), (2.85, 2.2, 17.25), "trim")
# Long-range drive emitter and core, aft centre
cyl(X, "DriveEmitter", (0, 0.4, 17.35), 0.9, 0.3, "bell", ALONG_Z, segments=24)
cyl(X, "DriveCore", (0, 0.4, 17.52), 0.55, 0.06, "nozzle", ALONG_Z, segments=24)
for k in range(8):
    a = k * math.pi / 4
    box(X, "DriveCoil", (0.75 * math.cos(a), 0.4 + 0.75 * math.sin(a), 17.3), (0.12, 0.12, 0.4), "frame")
# Decoy tubes
for sx, s in ((-1, "L"), (1, "R")):
    span(X, f"DecoyHousing{s}", (sx * 1.4, -1.35, 15.4), (sx * 2.4, -0.7, 16.95), "dark")
    for k in range(4):
        cyl(X, f"DecoyTube{s}", (sx * (1.55 + 0.25 * k), -1.02, 17.0), 0.09, 0.12, "rubber", ALONG_Z, segments=10)
# Nose
NZ = [(-15.6, 2.3, 0.45, -1.5), (-16.3, 1.9, 0.35, -1.35), (-16.9, 1.4, 0.2, -1.1), (-17.4, 0.85, 0.05, -0.8)]
prev = -15.5
for z, hw, top, bot in NZ:
    span(X, "NoseSection", (-hw, bot, z), (hw, top, prev), "hull")
    prev = z
cyl(X, "SensorDome", (0, -0.35, -17.55), 0.45, 0.3, "dark", ALONG_Z, top=0.25, segments=20)
for sx in (-1, 1):
    box(X, "NoseStrake", (sx * 1.6, -0.6, -16.4), (0.12, 0.3, 1.6), "trim")
    box(X, "NoseLight", (sx * 1.2, 0.3, -16.25), (0.12, 0.08, 0.05), "white_light")
# Chin gun pods (AC-20 x2) with barrels
for sx, s in ((-1, "L"), (1, "R")):
    span(X, f"ChinPod{s}", (sx * 1.15, -1.55, -15.2), (sx * 1.85, -0.95, -12.0), "armor")
    cyl(X, f"ChinBarrel{s}", (sx * 1.5, -1.25, -15.75), 0.07, 1.1, "dark", ALONG_Z, segments=12)
    cyl(X, f"ChinMuzzle{s}", (sx * 1.5, -1.25, -16.3), 0.1, 0.12, "dark", ALONG_Z, segments=12)
    cyl(X, f"ChinShroud{s}", (sx * 1.5, -1.25, -15.25), 0.13, 0.3, "frame", ALONG_Z, segments=12)
# Airlock pod (port) with outer hatch, frame, handrails and lights
span(X, "AirlockPodRoof", (-4.05, 1.95, -6.5), (-2.6, 2.25, -3.9), "hull")
span(X, "AirlockPodBelly", (-4.05, -1.4, -6.5), (-2.6, DECK - 0.1, -3.9), "hull")
span(X, "AirlockPodFwd", (-4.05, -1.4, -6.55), (-2.6, 2.25, -6.4), "hull2")
span(X, "AirlockPodAft", (-4.05, -1.4, -4.0), (-2.6, 2.25, -3.85), "hull2")
span(X, "AirlockHatchFrameTop", (-4.1, 1.65, -5.85), (-4.0, 1.75, -4.55), "frame")
span(X, "AirlockHatchFrameLow", (-4.1, -0.45, -5.85), (-4.0, -0.35, -4.55), "frame")
span(X, "AirlockHatchFrameFwd", (-4.1, -0.35, -5.85), (-4.0, 1.65, -5.75), "frame")
span(X, "AirlockHatchFrameAft", (-4.1, -0.35, -4.65), (-4.0, 1.65, -4.55), "frame")
span(X, "AirlockHatchStripeTop", (-4.13, 1.66, -5.75), (-4.1, 1.73, -4.65), "warn")
span(X, "AirlockHatchStripeLow", (-4.13, -0.43, -5.75), (-4.1, -0.36, -4.65), "warn")
for z in (-6.1, -4.3):
    span(X, "AirlockHandrail", (-4.25, -0.2, z - 0.03), (-4.2, 1.5, z + 0.03), "warn")
    span(X, "AirlockHandrailFoot", (-4.25, -0.2, z - 0.03), (-4.0, -0.14, z + 0.03), "warn")
    span(X, "AirlockHandrailHead", (-4.25, 1.44, z - 0.03), (-4.0, 1.5, z + 0.03), "warn")
box(X, "AirlockLight", (-4.12, 1.85, -5.2), (0.06, 0.08, 0.3), "green_light")
# Dorsal turret base ring and armour around the dome
cyl(X, "TurretRing", (0, 4.16, -4.0), 1.35, 0.12, "frame", segments=28)
span(X, "TurretCollarFwd", (-1.5, 2.4, -5.75), (1.5, 2.75, -5.4), "armor")   # armour collar round the turret room, outside its walls
span(X, "TurretCollarAft", (-1.5, 2.4, -2.6), (1.5, 2.75, -2.25), "armor")
for sx in (-1, 1):
    span(X, "TurretCollarSide", (sx * 1.2, 2.4, -5.4), (sx * 1.5, 2.75, -2.6), "armor")
# Wings with radiator panels and fins
for sx, s in ((-1, "L"), (1, "R")):
    span(X, f"WingRoot{s}", (sx * 3.4, -0.35, 0.5), (sx * 3.9, 0.35, 9.0), "hull2")
    span(X, f"Wing{s}", (sx * 3.9, -0.12, 0.8), (sx * 7.2, 0.12, 9.0), "hull")
    span(X, f"WingLeadingEdge{s}", (sx * 3.9, -0.15, 0.55), (sx * 7.2, 0.15, 0.85), "trim")
    span(X, f"WingTipPod{s}", (sx * 7.2, -0.3, 0.4), (sx * 7.5, 0.3, 9.2), "armor")
    box(X, f"NavLight{s}", (sx * 7.5, 0, 0.5), (0.06, 0.1, 0.2), "red_light" if sx < 0 else "green_light")
    for z0, z1 in ((1.0, 4.4), (5.2, 8.8)):
        span(X, f"RadiatorPanel{s}", (sx * 4.2, 0.12, z0), (sx * 7.0, 0.16, z1), "radiator")
        span(X, f"RadiatorPanelLow{s}", (sx * 4.2, -0.16, z0), (sx * 7.0, -0.12, z1), "radiator")
        n = 8
        for k in range(n):
            x = 4.35 + (6.85 - 4.35) * k / (n - 1)
            span(X, f"RadiatorFin{s}", (sx * x - 0.02, 0.16, z0 + 0.1), (sx * x + 0.02, 0.3, z1 - 0.1), "radiator")
            span(X, f"RadiatorFinLow{s}", (sx * x - 0.02, -0.3, z0 + 0.1), (sx * x + 0.02, -0.16, z1 - 0.1), "radiator")
# Engine nacelles on pylons: two MD-900 drives
for sx, s in ((-1, "L"), (1, "R")):
    x = sx * 4.2
    span(X, f"Pylon{s}", (sx * 2.85, -0.25, 9.5), (sx * 3.45, 0.45, 15.5), "hull2")
    cyl(X, f"Nacelle{s}", (x, 0.1, 12.6), 0.95, 7.0, "hull", ALONG_Z, segments=24)
    cyl(X, f"NacelleIntake{s}", (x, 0.1, 8.95), 0.8, 0.3, "dark", ALONG_Z, top=0.95, segments=24)
    for z in (10.2, 12.0, 13.8, 15.6):
        cyl(X, f"NacelleCollar{s}", (x, 0.1, z), 1.0, 0.18, "trim", ALONG_Z, segments=24)
    cyl(X, f"NozzleBell{s}", (x, 0.1, 16.7), 0.95, 0.8, "bell", ALONG_Z, top=0.7, segments=24)
    cyl(X, f"Nozzle{s}", (x, 0.1, 17.12), 0.62, 0.05, "nozzle", ALONG_Z, segments=24)
    for k in range(6):
        a = k * math.pi / 3
        box(X, f"NacelleStrut{s}", (x + 1.0 * math.cos(a), 0.1 + 1.0 * math.sin(a), 16.3), (0.1, 0.1, 0.9), "frame")
# RCS clusters: four corners fore and aft, each with three nozzles
for z in (-14.0, 15.0):
    for sx in (-1, 1):
        for sy, y in ((-1, -1.4), (1, 2.15)):
            cx = sx * (2.62 if z < 0 else 2.85)
            box(X, "RcsBlock", (cx + sx * 0.12, y, z), (0.25, 0.35, 0.6), "armor")
            cyl(X, "RcsNozzleSide", (cx + sx * 0.28, y, z), 0.06, 0.08, "dark", ALONG_X, segments=10)
            cyl(X, "RcsNozzleUp", (cx + sx * 0.12, y + sy * 0.2, z), 0.06, 0.08, "dark", segments=10)
            cyl(X, "RcsNozzleFwd", (cx + sx * 0.12, y, z - 0.32 if z < 0 else z + 0.32), 0.06, 0.08, "dark", ALONG_Z, segments=10)
# Missile bay doors (ventral), landing gear doors, antennas, dish, lights
for sx, s in ((-1, "L"), (1, "R")):
    span(X, f"MissileBayDoor{s}", (sx * 1.9, -1.68, -2.2), (sx * 2.9, -1.62, 0.2), "hull2")
    span(X, f"MissileBayDoorEdge{s}", (sx * 1.88, -1.7, -2.2), (sx * 2.92, -1.66, -2.14), "warn")
    span(X, f"GearDoorMain{s}", (sx * 1.0, -1.68, 8.5), (sx * 2.3, -1.62, 10.5), "hull2")
span(X, "GearDoorNose", (-0.6, -1.68, -13.6), (0.6, -1.62, -11.8), "hull2")
cyl(X, "AntennaMast", (1.2, 3.35, 3.0), 0.03, 0.9, "frame", segments=8)
cyl(X, "AntennaMast", (-1.2, 3.25, 5.0), 0.03, 0.7, "frame", segments=8)
cyl(X, "CommsDishMount", (0, 2.4, 13.5), 0.12, 0.3, "frame", segments=10)
cyl(X, "CommsDish", (0, 2.6, 13.5), 0.55, 0.08, "hull2", top=0.2, segments=20)
box(X, "TailLight", (0, 2.45, 16.9), (0.2, 0.06, 0.06), "white_light")
for z in (-8.0, -6.5, 1.0, 5.0):
    box(X, "DorsalLight", (0, 2.93 if z > -2 else 2.52, z), (0.08, 0.04, 0.12), "red_light")
# Hull panel seams and maintenance hatches (raised trims)
for z in (-12.0, -6.5, 3.0, 9.0, 13.0):
    for sx in (-1, 1):
        w = 2.62 if not (-2 < z < 7) else 3.42
        if not (sx < 0 and -6.6 < z < -3.8):
            box(X, "MaintHatch", (sx * (w + 0.02), 0.3, z), (0.04, 0.8, 0.9), "trim")
            box(X, "MaintHatchLatch", (sx * (w + 0.05), 0.65, z + 0.35), (0.03, 0.06, 0.12), "warn")
for z in (-13.0, -9.5, -6.0, -1.0, 2.0, 5.0, 9.5, 12.5, 15.5):
    w = 3.43 if -2 < z < 7 else (2.86 if z > 7 else 2.63)
    for sx in (-1, 1):
        if not (sx < 0 and -6.6 < z < -3.8):
            box(X, "FrameRib", (sx * w, 0.4, z), (0.03, 3.4, 0.06), "trim")
# EVA handholds along the spine
for z in (-9.0, -7.0, -1.0, 1.5, 4.0, 6.5, 8.5):
    y = 2.95 if -2 < z < 7 else 2.45
    span(X, "EvaRail", (-0.6, y, z - 0.02), (0.6, y + 0.06, z + 0.02), "warn")

# --------------------------------------------------------------------------------------------- interior fittings
# Bridge: consoles, seats, controls
span(I, "PilotConsole", (-1.55, DECK, -15.4), (-0.15, 0.25, -13.6), "console")
span(I, "CoPilotConsole", (0.15, DECK, -15.4), (1.55, 0.25, -13.6), "console")
span(I, "CentrePedestal", (-0.15, DECK, -15.4), (0.15, 0.1, -12.6), "console")
span(I, "DashTop", (-2.2, 0.25, -15.4), (2.2, 0.35, -14.6), "dark")
for sx, s, rx in ((-1, "L", "Pilot"), (1, "R", "CoPilot")):
    cx = sx * 0.85
    span(I, f"{rx}SeatBase", (cx - 0.3, -0.05, -12.75), (cx + 0.3, 0.12, -12.15), "seat")
    span(I, f"{rx}SeatBack", (cx - 0.3, 0.12, -12.15), (cx + 0.3, 0.95, -12.0), "seat")
    span(I, f"{rx}Headrest", (cx - 0.15, 0.95, -12.12), (cx + 0.15, 1.2, -12.02), "seat")
    cyl(I, f"{rx}SeatPost", (cx, -0.28, -12.45), 0.08, 0.45, "frame", segments=10)
    span(I, f"{rx}ArmrestL", (cx - 0.38, 0.2, -12.7), (cx - 0.3, 0.3, -12.2), "seat")
    span(I, f"{rx}ArmrestR", (cx + 0.3, 0.2, -12.7), (cx + 0.38, 0.3, -12.2), "seat")
    span(I, f"{rx}SideConsole", (cx + sx * 0.45, DECK, -13.3), (cx + sx * 0.75, 0.2, -12.0), "console")
    cyl(I, f"{rx}Stick", (cx + 0.3, 0.3, -12.85), 0.025, 0.25, "dark", segments=8)
    box(I, f"{rx}StickGrip", (cx + 0.3, 0.46, -12.85), (0.05, 0.1, 0.06), "rubber")
    cyl(I, f"{rx}Throttle", (cx - 0.33, 0.3, -12.8), 0.02, 0.2, "dark", segments=8)
    box(I, f"{rx}ThrottleGrip", (cx - 0.33, 0.42, -12.8), (0.08, 0.05, 0.07), "rubber")
    span(I, f"Overhead{s}", (cx - 0.5, CEIL - 0.12, -15.0), (cx + 0.5, CEIL, -13.0), "console")
    for k in range(5):
        box(I, f"OverheadSwitch{s}", (cx - 0.3 + 0.15 * k, CEIL - 0.14, -14.2), (0.04, 0.03, 0.06), "warn" if k % 2 else "dark")
span(I, "BridgeAftLocker", (1.5, DECK, -10.7), (2.2, 1.7, -10.1), "panel")
span(I, "BridgeChartTable", (-2.2, DECK, -11.2), (-1.5, 0.45, -10.2), "console")
for z in (-15.0, -12.5, -10.3):
    span(I, "BridgeCeilingFrame", (-2.2, CEIL - 0.08, z - 0.05), (2.2, CEIL, z + 0.05), "frame")
for sx in (-1, 1):
    span(I, "BridgeLightStrip", (sx * 2.15, CEIL - 0.06, -15.0), (sx * 2.2, CEIL - 0.02, -10.4), "strip")
# Crew deck: bunks (port), galley, table, lockers (starboard), lift shaft posts, light strips, conduits
for z0, z1 in ((-9.85, -7.85), (-3.95, -2.15)):
    for y, k in ((DECK + 0.35, "Low"), (DECK + 1.3, "High")):
        span(I, f"BunkFrame{k}", (-2.2, y - 0.1, z0), (-1.4, y, z1), "frame")
        span(I, f"BunkMattress{k}", (-2.15, y, z0 + 0.05), (-1.45, y + 0.14, z1 - 0.05), "fabric")
        span(I, f"BunkRail{k}", (-1.45, y + 0.14, z0 + 0.3), (-1.4, y + 0.3, z1 - 0.3), "frame")
    span(I, "BunkEnd", (-2.2, DECK, z0), (-1.4, CEIL, z0 + 0.06), "panel")
    span(I, "BunkEnd", (-2.2, DECK, z1 - 0.06), (-1.4, CEIL, z1), "panel")
    span(I, "BunkCurtainRail", (-1.42, CEIL - 0.08, z0), (-1.38, CEIL - 0.04, z1), "frame")
span(I, "GalleyCounter", (1.55, DECK, -9.85), (2.2, 0.45, -7.6), "panel")
span(I, "GalleyTop", (1.5, 0.45, -9.85), (2.2, 0.5, -7.6), "dark")
span(I, "GalleyCabinet", (1.75, 1.0, -9.85), (2.2, 1.7, -7.6), "panel")
box(I, "GalleyHeater", (1.9, 0.6, -8.3), (0.4, 0.2, 0.5), "dark")
span(I, "MessTable", (0.9, 0.2, -7.0), (2.2, 0.26, -5.6), "panel")
cyl(I, "MessTablePost", (1.6, -0.15, -6.3), 0.05, 0.7, "frame", segments=8)
span(I, "MessBenchFwd", (0.9, DECK, -7.5), (2.2, -0.05, -7.15), "seat")
span(I, "MessBenchAft", (0.9, DECK, -5.45), (2.2, -0.05, -5.1), "seat")
span(I, "Lockers", (1.65, DECK, -4.95), (2.2, 1.75, -3.6), "panel")
for z in (-4.6, -4.0):
    box(I, "LockerHandle", (1.63, 0.8, z), (0.03, 0.2, 0.03), "frame")
span(I, "ShieldBay", (1.75, DECK, -3.45), (2.2, 1.2, -2.15), "dark")
span(I, "MedCabinet", (-2.2, 0.4, -7.6), (-1.95, 1.4, -6.5), "panel")
box(I, "MedCross", (-1.94, 1.0, -7.05), (0.02, 0.25, 0.08), "red")
box(I, "MedCross", (-1.94, 1.0, -7.05), (0.02, 0.08, 0.25), "red")
for x, z in ((-0.56, -3.76), (0.56, -3.76), (-0.56, -2.69), (0.56, -2.69)):
    span(I, "LiftPost", (x - 0.04, DECK, z - 0.04), (x + 0.04, CEIL, z + 0.04), "warn")
span(I, "LiftFloorMark", (-0.5, DECK, -3.7), (0.5, DECK + 0.005, -2.75), "warn")
for sx in (-1, 1):
    span(I, "CrewLightStrip", (sx * 2.15, CEIL - 0.06, -9.8), (sx * 2.2, CEIL - 0.02, -2.2), "strip")
    span(I, "CrewConduit", (sx * 2.12, CEIL - 0.2, -9.9), (sx * 2.2, CEIL - 0.12, -2.1), "pipe")
for z in (-9.0, -7.0, -5.0, -2.5):
    span(I, "CrewCeilingFrame", (-2.2, CEIL - 0.08, z - 0.05), (2.2, CEIL, z + 0.05), "frame")
span(I, "Extinguisher", (-0.85, 0.2, -2.35), (-0.7, 0.65, -2.2), "red")
# Airlock chamber: benches, suit lockers, lamps
span(I, "AirlockSuitLocker", (-3.8, DECK, -4.55), (-2.4, 1.6, -4.25), "panel")
span(I, "AirlockBench", (-3.8, DECK, -6.15), (-2.9, -0.1, -5.85), "seat")
box(I, "AirlockLampInner", (-3.1, 1.8, -5.2), (0.3, 0.05, 0.3), "white_light")
span(I, "AirlockStripe", (-3.8, DECK, -5.75), (-3.75, DECK + 0.02, -4.65), "warn")
# Cargo bay: CG-48 grid racks with crates, tie-down rails, overhead crane rail, lights
for sx in (-1, 1):
    x0, x1 = (-3.0, -1.9) if sx < 0 else (1.9, 3.0)
    for z in (-1.4, 1.2, 3.8):
        span(I, "CargoRackPost", (x0, DECK, z - 0.05), (x1, CARGO_CEIL, z + 0.05), "frame")
        span(I, "CargoRackPost", (x0, DECK, z + 2.15), (x1, CARGO_CEIL, z + 2.25), "frame")
        for y in (0.65, 1.6):
            span(I, "CargoRackShelf", (x0, y - 0.05, z), (x1, y, z + 2.2), "frame")
        for k, y in enumerate((DECK, 0.65)):
            span(I, "CargoCrate", (x0 + 0.05, y, z + 0.1), (x1 - 0.05, y + 0.85, z + 1.05), "crate" if k else "crate2")
            span(I, "CargoCrate", (x0 + 0.05, y, z + 1.15), (x1 - 0.05, y + 0.85, z + 2.1), "crate2" if k else "crate")
    span(I, "TieDownRail", (sx * 1.5 - 0.04, DECK, -1.8), (sx * 1.5 + 0.04, DECK + 0.04, 6.8), "warn")
span(I, "CraneRail", (-0.08, CARGO_CEIL - 0.2, -1.8), (0.08, CARGO_CEIL, 6.8), "frame")
span(I, "CraneTrolley", (-0.3, CARGO_CEIL - 0.35, 2.0), (0.3, CARGO_CEIL - 0.2, 2.5), "warn")
for z in (-0.5, 2.5, 5.5):
    box(I, "CargoLight", (0, CARGO_CEIL - 0.03, z), (1.2, 0.04, 0.2), "white_light")
span(I, "RampInnerFrame", (-1.65, DECK, 0.95), (1.65, DECK + 0.01, 1.05), "warn")
span(I, "RampInnerFrameAft", (-1.65, DECK, 5.95), (1.65, DECK + 0.01, 6.05), "warn")
# Engineering: station console (port wall), power cabinets, life support unit, pipes, reactor access
span(I, "EngConsole", (-2.4, DECK, 8.4), (-1.95, 0.4, 10.0), "console")
span(I, "EngConsoleUpper", (-2.4, 0.4, 8.4), (-2.25, 1.5, 10.0), "dark")
span(I, "EngSeatBase", (-1.6, -0.05, 8.9), (-1.0, 0.12, 9.5), "seat")
span(I, "EngSeatBack", (-1.0, 0.12, 8.9), (-0.85, 0.95, 9.5), "seat")
cyl(I, "EngSeatPost", (-1.3, -0.28, 9.2), 0.08, 0.45, "frame", segments=10)
span(I, "PowerCabinet", (1.75, DECK, 7.2), (2.4, 1.7, 8.4), "panel")
for y in (0.0, 0.5, 1.0):
    box(I, "BreakerRow", (1.73, y, 7.8), (0.03, 0.12, 1.0), "dark")
span(I, "LifeSupportUnit", (1.55, DECK, 9.8), (2.4, 1.3, 11.3), "panel")
cyl(I, "LifeSupportTank", (2.05, 1.6, 10.55), 0.25, 0.6, "pipe", ALONG_Z, segments=12)
span(I, "ReactorAccess", (-0.7, DECK, 11.32), (0.7, 1.6, 11.4), "dark")
span(I, "ReactorAccessBand", (-0.7, 0.6, 11.3), (0.7, 0.7, 11.32), "warn")
for x in (-1.6, -1.2, 1.2):
    span(I, "EngPipe", (x - 0.05, DECK, 11.2), (x + 0.05, CEIL, 11.3), "pipe")
span(I, "EngPipeOverhead", (-2.3, CEIL - 0.15, 11.2), (2.3, CEIL - 0.05, 11.3), "pipe")
span(I, "EngLightStrip", (-2.35, CEIL - 0.06, 7.3), (-2.3, CEIL - 0.02, 11.0), "strip")
span(I, "EngLightStrip", (2.3, CEIL - 0.06, 7.3), (2.35, CEIL - 0.02, 11.0), "strip")
# Turret compartment: gunner seat on the ring floor, grips
span(I, "GunnerSeatBase", (-0.3, TF + 0.45, -4.7), (0.3, TF + 0.6, -4.1), "seat")
span(I, "GunnerSeatBack", (-0.3, TF + 0.6, -4.1), (0.3, TF + 1.35, -3.95), "seat")
cyl(I, "GunnerSeatPost", (0, TF + 0.22, -4.4), 0.08, 0.45, "frame", segments=10)
for sx in (-1, 1):
    cyl(I, "GunnerGrip", (sx * 0.28, TF + 0.85, -4.9), 0.025, 0.22, "rubber", segments=8)
span(I, "GunnerSight", (-0.15, TF + 1.05, -5.15), (0.15, TF + 1.25, -5.05), "screen")
span(I, "TurretRingFloorEdge", (-1.0, TF, -3.78), (1.0, TF + 0.02, -3.72), "warn")

marker = '[node name="SpawnPoint" type="Marker3D" parent="Hull"]\nposition = Vector3(0, -0.5, -6.5)\n'

# --------------------------------------------------------------------------------------------- the rotating turret head
turret = []
TP = (0, 4.35, -4.0)


def tbox(name, center, size, m):
    sid = sub("BoxMesh", {"material": matref(m), "size": vec(size)})
    turret.append(f'[node name="{name}" type="MeshInstance3D" parent="TurretHead"]\nposition = {vec([c - p for c, p in zip(center, TP)])}\nmesh = SubResource("{sid}")\n')


def tcyl(name, center, radius, height, m, rot=None):
    sid = sub("CylinderMesh", {"material": matref(m, True), "top_radius": f"{radius:.4g}", "bottom_radius": f"{radius:.4g}", "height": f"{height:.4g}", "radial_segments": 12})
    r = f"\nrotation = {vec(rot)}" if rot else ""
    turret.append(f'[node name="{name}" type="MeshInstance3D" parent="TurretHead"]\nposition = {vec([c - p for c, p in zip(center, TP)])}{r}\nmesh = SubResource("{sid}")\n')


tbox("Housing", (0, 4.45, -4.0), (1.5, 0.5, 1.9), "armor")
tbox("HousingFront", (0, 4.45, -5.05), (1.1, 0.4, 0.2), "armor")
tbox("Mantlet", (0, 4.55, -5.25), (1.0, 0.36, 0.3), "dark")
for sx, s in ((-1, "L"), (1, "R")):
    tcyl(f"Barrel{s}", (sx * 0.32, 4.55, -6.3), 0.055, 2.0, "dark", ALONG_Z)
    tcyl(f"Shroud{s}", (sx * 0.32, 4.55, -5.65), 0.1, 0.5, "frame", ALONG_Z)
    tcyl(f"Muzzle{s}", (sx * 0.32, 4.55, -7.3), 0.08, 0.12, "dark", ALONG_Z)
    tbox(f"AmmoFeed{s}", (sx * 0.62, 4.4, -4.2), (0.2, 0.3, 1.2), "trim")
tbox("Sensor", (0.5, 4.75, -4.6), (0.2, 0.12, 0.25), "screen")

# --------------------------------------------------------------------------------------------- scripted nodes
ROOT = '''[node name="Petrel" type="RigidBody3D"]
can_sleep = false
gravity_scale = 0.0
center_of_mass_mode = 1
linear_damp_mode = 1
angular_damp_mode = 1
script = ExtResource("1_ctrl")
DefinitionPath = "res://Data/Ships/petrel_gs1.json"
'''

shapes = [  # ship collision: compound boxes (lo, hi) so a side hatch's outer point is outside the hull
    ("Fuselage", (-2.66, -1.66, -15.6), (2.66, 2.5, 7.0)),
    ("CargoHull", (-3.5, -1.7, -2.3), (3.5, 2.95, 7.1)),
    ("EngineHull", (-2.86, -1.66, 7.0), (2.86, 2.4, 17.6)),
    ("Nose", (-2.3, -1.5, -17.75), (2.3, 0.45, -15.6)),
    ("TurretHull", (-1.45, 2.4, -5.45), (1.45, 4.75, -2.55)),
    ("AirlockPod", (-4.15, -1.4, -6.55), (-2.6, 2.25, -3.85)),
    ("NacelleL", (-5.2, -0.9, 8.8), (-3.2, 1.1, 17.2)),
    ("NacelleR", (3.2, -0.9, 8.8), (5.2, 1.1, 17.2)),
    ("WingL", (-7.5, -0.35, 0.4), (-3.4, 0.35, 9.2)),
    ("WingR", (3.4, -0.35, 0.4), (7.5, 0.35, 9.2)),
]
for name, lo, hi in shapes:
    c = [(a + b) / 2 for a, b in zip(lo, hi)]
    sid = sub("BoxShape3D", {"size": vec([b - a for a, b in zip(lo, hi)])})
    ROOT += f'\n[node name="{name}" type="CollisionShape3D" parent="."]\nposition = {vec(c)}\nshape = SubResource("{sid}")\n'

ROOT += '''
[node name="Hull" type="Node3D" parent="." node_paths=PackedStringArray("SpawnPoint")]
script = ExtResource("2_interior")
SpawnPoint = NodePath("SpawnPoint")

[node name="Exterior" type="Node3D" parent="Hull"]

[node name="Interior" type="Node3D" parent="Hull"]
'''


def script_node(name, script, pos, props, rot=None, paths=("Ship",)):
    np = ", ".join(f'"{p}"' for p in paths)
    lines = [f'[node name="{name}" type="Node3D" parent="." node_paths=PackedStringArray({np})]', f"position = {vec(pos)}"]
    if rot:
        lines.append(f"rotation = {vec(rot)}")
    lines.append(f'script = ExtResource("{script}")')
    if "Ship" in paths:
        lines.append('Ship = NodePath("..")')
    for k, v in props.items():
        lines.append(f"{k} = {v}")
    return "\n".join(lines) + "\n"


def light(name, pos, rng, energy=1.1, strips=True):
    return (f'[node name="{name}" type="OmniLight3D" parent="." node_paths=PackedStringArray("Ship")]\nposition = {vec(pos)}\n'
            f'light_color = Color(1, 0.9, 0.78, 1)\nlight_energy = {energy}\nomni_range = {rng}\nscript = ExtResource("8_light")\n'
            f'Ship = NodePath("..")\n' + ('Strips = SubResource("strip_mat")\n' if strips else ""))


Y90 = (0, math.pi / 2, 0)
tail = []
# Crew seats, in seat-index order (0 pilot, 1 co-pilot, 2 turret, 3 engineering; see TD-086)
tail.append(script_node("PilotSeat", "3_seat", (-0.85, 0.25, -12.45), {"EyeOffset": "Vector3(0, 0.85, 0.15)", "ExitOffset": "Vector3(0.75, -0.75, 0.5)", "Role": 0}))
tail.append(script_node("CoPilotSeat", "3_seat", (0.85, 0.25, -12.45), {"EyeOffset": "Vector3(0, 0.85, 0.15)", "ExitOffset": "Vector3(-0.75, -0.75, 0.5)", "Role": 1, "Prompt": '"Sit in co-pilot seat"'}))
tail.append(script_node("TurretSeat", "13_turret_seat", (0, TF + 0.75, -4.4), {"EyeOffset": "Vector3(0, 0.85, 0)", "ExitOffset": "Vector3(0.65, -0.75, 1.2)", "Role": 2,
                                                                               "Prompt": '"Man the turret"', "GripL": "Vector3(-0.28, 0.2, -0.5)", "GripR": "Vector3(0.28, 0.2, -0.5)"}))
tail.append(script_node("EngineerSeat", "3_seat", (-1.3, 0.25, 9.2), {"EyeOffset": "Vector3(0, 0.85, 0.1)", "ExitOffset": "Vector3(0, -0.75, 0.75)", "Role": 3, "Prompt": '"Sit at the engineering station"'}, rot=Y90))
# Displays: pilot (radar, systems), co-pilot (nav, power, radar), engineering (power, damage, systems)
mfds = [
    ("MfdPilotRadar", (-1.25, 0.55, -14.95), (-0.35, 0.25, 0), 1),
    ("MfdPilotSystems", (-0.45, 0.55, -14.95), (-0.35, -0.15, 0), 0),
    ("MfdPilotDamage", (-0.85, 0.2, -14.0), (-0.9, 0, 0), 2),
    ("MfdCoPilotNav", (0.45, 0.55, -14.95), (-0.35, 0.15, 0), 3),
    ("MfdCoPilotPower", (1.25, 0.55, -14.95), (-0.35, -0.25, 0), 4),
    ("MfdCoPilotRadar", (0.85, 0.2, -14.0), (-0.9, 0, 0), 1),
    ("MfdTurretRadar", (-0.62, TF + 0.95, -5.05), (-0.3, 0.45, 0), 1),
    ("MfdEngPower", (-2.2, 0.95, 8.85), (0, math.pi / 2, 0), 4),
    ("MfdEngDamage", (-2.2, 0.95, 9.55), (0, math.pi / 2, 0), 2),
    ("MfdEngSystems", (-2.2, 0.45, 9.2), (-0.5, math.pi / 2, 0), 0),
]
for name, pos, rot, page in mfds:
    tail.append(script_node(name, "5_mfd", pos, {"Page": page, "SizeM": "Vector2(0.42, 0.32)"}, rot=rot))
# Access panels: every component reachable from inside
panels = [
    ("AvionicsPanel", (-2.15, 0.9, -11.6), (0, -math.pi / 2, 0), "Avionics access", ["sensors", "capacitor", "hardpoint_port", "hardpoint_starboard", "weapon_port", "weapon_starboard"]),
    ("CrewEquipmentPanel", (1.72, 0.7, -2.8), (0, -math.pi / 2, 0), "Shield and turret access", ["shield", "turret", "weapon_turret"]),
    ("CargoPanel", (-2.95, 0.9, 0.1), (0, math.pi / 2, 0), "Cargo deck access", ["cargo", "rcs", "missile_bay_port", "missile_bay_starboard"]),
    ("EngineeringPanel", (0.0, 0.9, 11.25), (0, math.pi, 0), "Engineering access", ["reactor", "main_engine_port", "main_engine_starboard", "long_range_drive", "decoy_port", "decoy_starboard"]),
    ("ThermalPanel", (2.35, 0.9, 8.9), (0, -math.pi / 2, 0), "Radiator and life support access", ["radiator_port_fwd", "radiator_port_aft", "radiator_starboard_fwd", "radiator_starboard_aft", "life_support"]),
]
for name, pos, rot, title, slots in panels:
    arr = ", ".join(f'"{s}"' for s in slots)
    tail.append(script_node(name, "6_repair", pos, {"Title": f'"{title}"', "Slots": f"PackedStringArray({arr})"}, rot=rot))
tail.append('[node name="CabinBreaches" type="Node3D" parent="." node_paths=PackedStringArray("Ship")]\nscript = ExtResource("7_breaches")\nShip = NodePath("..")\n')
tail.append('[node name="ExtinguisherStation" type="Node3D" parent="." node_paths=PackedStringArray("Ship", "Mesh")]\nposition = Vector3(-0.78, 0.42, -2.28)\nscript = ExtResource("11_extinguisher")\nShip = NodePath("..")\nMesh = NodePath("../Hull/Interior/Extinguisher")\n')
tail.append('[node name="CabinFires" type="Node3D" parent="." node_paths=PackedStringArray("Ship", "Extinguisher")]\nscript = ExtResource("12_fires")\nShip = NodePath("..")\nExtinguisher = NodePath("../ExtinguisherStation")\n')
for name, pos, rng in (("BridgeLight", (0, 1.6, -12.5), 6.0), ("CrewLight", (0, 1.6, -6.0), 7.0), ("CargoLight", (0, 2.1, 2.5), 8.0),
                       ("EngineeringLight", (0, 1.6, 9.2), 6.0), ("AirlockLight", (-3.1, 1.6, -5.2), 3.0), ("TurretLight", (0, 3.3, -4.0), 2.5)):
    tail.append(light(name, pos, rng))
# Dim practical lamps at the ends of the rooms; the room lights above already drive the shared strip material
for name, pos, rng in (("BridgeLampAft", (0, 1.75, -11.3), 3.5), ("CrewLampFwd", (0, 1.75, -8.4), 3.5), ("CrewLampAft", (0, 1.75, -4.4), 3.5),
                       ("CargoLampFwd", (0, 2.2, -0.5), 4.5), ("CargoLampAft", (0, 2.2, 5.5), 4.5), ("EngineeringLampAft", (0, 1.75, 10.4), 3.0)):
    tail.append(light(name, pos, rng, 0.6, strips=False))
# Airlock: outer hatch handle (EVA), cycle panel, inner pressure door
tail.append(script_node("Airlock", "9_airlock", (-3.72, 0.6, -5.2), {"OuterOffset": "Vector3(-5.3, 0.4, -5.2)", "InnerStandPoint": "Vector3(-3.1, -0.5, -5.2)",
                                                                      "AirlockId": '"port_airlock"', "Prompt": '"Open the outer hatch"',
                                                                      "OpeningCenter": "Vector3(-4.1, 0.65, -5.2)", "OpeningNormal": "Vector3(-1, 0, 0)",
                                                                      "OpeningSize": "Vector2(1.1, 2)"}))
tail.append(script_node("AirlockPanel", "14_airlock_panel", (-3.1, 0.8, -6.15), {"AirlockId": '"port_airlock"'}))
tail.append(script_node("AirlockPanelOutside", "14_airlock_panel", (-2.35, 0.8, -5.9), {"AirlockId": '"port_airlock"'}, rot=(0, -math.pi / 2, 0)))
# Pressure doors (grid colliders, slide into the bulkheads)
doors = [("BridgeDoor", (0, 0.45, -10.0), None, "Vector3(0.9, 1.95, 0.05)", "bridge_door"),
         ("AirlockInnerDoor", (-2.3, 0.45, -5.2), Y90, "Vector3(0.9, 1.95, 0.05)", "airlock_inner"),
         ("CargoDoor", (0, 0.5, -2.0), None, "Vector3(1.4, 2.05, 0.05)", "cargo_door"),
         ("EngineeringDoor", (0, 0.45, 7.0), None, "Vector3(0.9, 1.95, 0.05)", "engineering_door")]
for name, pos, rot, size, did in doors:
    tail.append(script_node(name, "10_door", pos, {"Grid": 'NodePath("../Hull")', "Size": size, "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": f'"{did}"'},
                            rot=rot, paths=("Grid", "Ship")))
# Turret lift: crew deck → turret ring floor, with call buttons at both ends and a ride button on the platform
tail.append(f'[node name="TurretLift" type="Node3D" parent="." node_paths=PackedStringArray("Grid")]\nposition = Vector3(0, {DECK}, -3.225)\nscript = ExtResource("15_lift")\n'
            f'Grid = NodePath("../Hull")\nTopY = {TF - DECK:.3g}\nSpeedMps = 0.8\nPlatformSize = Vector2(0.9, 0.85)\n')
tail.append('[node name="RideButton" type="Node3D" parent="TurretLift" node_paths=PackedStringArray("Lift")]\nposition = Vector3(0.38, 1.05, 0.35)\nscript = ExtResource("16_lift_button")\nLift = NodePath("..")\nLevel = -1\n')
tail.append(f'[node name="LiftCallLow" type="Node3D" parent="." node_paths=PackedStringArray("Lift")]\nposition = Vector3(0.62, 0.7, -3.75)\nscript = ExtResource("16_lift_button")\nLift = NodePath("../TurretLift")\nLevel = 0\n')
tail.append(f'[node name="LiftCallHigh" type="Node3D" parent="." node_paths=PackedStringArray("Lift")]\nposition = Vector3(0.9, {TF + 0.9}, -3.2)\nscript = ExtResource("16_lift_button")\nLift = NodePath("../TurretLift")\nLevel = 1\n')
# Fleet command console on the bridge (TD-097)
tail.append('[node name="FleetConsole" type="Node3D" parent="."]\nposition = Vector3(0.35, 0.25, -14.2)\nrotation = Vector3(-0.35, 0, 0)\nscript = ExtResource("fleet_console")\nSizeM = Vector2(0.4, 0.26)\n')
# Rotating turret head
tail.append(f'[node name="TurretHead" type="Node3D" parent="." node_paths=PackedStringArray("Ship")]\nposition = {vec(TP)}\nscript = ExtResource("17_turret_view")\nShip = NodePath("..")\n')

header_ext = '''[ext_resource type="Script" path="res://Gameplay/Ships/ShipController.cs" id="1_ctrl"]
[ext_resource type="Script" path="res://Gameplay/Ships/ShipInterior.cs" id="2_interior"]
[ext_resource type="Script" path="res://Gameplay/Interaction/PilotSeat.cs" id="3_seat"]
[ext_resource type="Script" path="res://Presentation/Cockpit/CockpitMfd.cs" id="5_mfd"]
[ext_resource type="Script" path="res://Gameplay/Interaction/RepairPanel.cs" id="6_repair"]
[ext_resource type="Script" path="res://Gameplay/Ships/CabinBreaches.cs" id="7_breaches"]
[ext_resource type="Script" path="res://Presentation/Cockpit/CabinLighting.cs" id="8_light"]
[ext_resource type="Script" path="res://Gameplay/Interaction/Airlock.cs" id="9_airlock"]
[ext_resource type="Script" path="res://Gameplay/Interaction/Door.cs" id="10_door"]
[ext_resource type="Script" path="res://Gameplay/Interaction/ExtinguisherStation.cs" id="11_extinguisher"]
[ext_resource type="Script" path="res://Gameplay/Ships/CabinFires.cs" id="12_fires"]
[ext_resource type="Script" path="res://Gameplay/Interaction/TurretSeat.cs" id="13_turret_seat"]
[ext_resource type="Script" path="res://Gameplay/Interaction/AirlockPanel.cs" id="14_airlock_panel"]
[ext_resource type="Script" path="res://Gameplay/Interaction/Elevator.cs" id="15_lift"]
[ext_resource type="Script" path="res://Gameplay/Interaction/ElevatorButton.cs" id="16_lift_button"]
[ext_resource type="Script" path="res://Gameplay/Ships/TurretView.cs" id="17_turret_view"]
[ext_resource type="Material" path="res://Assets/Materials/hull_plates.tres" id="m_hull"]
[ext_resource type="Material" path="res://Assets/Materials/deck_plate.tres" id="m_deck"]
[ext_resource type="Material" path="res://Assets/Materials/interior_panels.tres" id="m_panel"]
[ext_resource type="Script" path="res://Gameplay/Interaction/FleetConsole.cs" id="fleet_console"]
''' + surfaces.ext_resources()
strip = '[sub_resource type="StandardMaterial3D" id="strip_mat"]\nresource_local_to_scene = true\nalbedo_color = Color(0.9, 0.85, 0.7, 1)\nemission_enabled = true\nemission = Color(1, 0.9, 0.75, 1)\nemission_energy_multiplier = 1.5\n'
# Self-check: no exterior part may cut into a walkable compartment (zone boxes from the ship data, shrunk 5 cm).
import json
zones = json.load(open("Data/Ships/petrel_gs1.json"))["cabin"]["zones"]
bad = []
for parent, name, lo, hi in aabbs:
    if parent != X:
        continue
    for z in zones:
        zl = [v + 0.05 for v in z["min"]]
        zh = [v - 0.05 for v in z["max"]]
        if all(lo[i] < zh[i] and hi[i] > zl[i] for i in range(3)):
            bad.append(f"{name} cuts into {z['id']}")
if bad:
    raise SystemExit("exterior parts inside the walkable space:\n  " + "\n  ".join(bad))

fit_ext, fittings = petrel_detail.build(zones, sub)
header_ext += fit_ext
n_ext = header_ext.count("[ext_resource")
with open(OUT, "w") as f:
    f.write(f'[gd_scene load_steps={n_ext + len(subs) + 2} format=3]\n\n')
    f.write(header_ext + "\n")
    f.write(strip + "\n")
    f.write("\n".join(subs) + "\n")
    f.write(ROOT + "\n")
    f.write("\n".join(nodes) + "\n")
    f.write(marker + "\n")
    f.write("\n".join(tail) + "\n")
    f.write(fittings + "\n")
    f.write("\n".join(turret))
print(f"{OUT}: {count['n']} hull meshes, {len(turret)} turret meshes, {len(subs)} sub-resources")
