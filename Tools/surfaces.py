#!/usr/bin/env python3
"""The built-surface materials (surface.gdshader): one definition for the scene generators and Assets/Materials.

Run from the repo root to rewrite the shared .tres files: python3 Tools/surfaces.py
"""
T = "res://Assets/Textures"
SHADER = "res://Assets/Materials/surface.gdshader"
# Tiled maps by name: ambientCG set (CC0), tile size in metres, normal strength
MAPS = {
    "tread": ("DiamondPlate008C", 0.9, 0.8), "grating": ("MetalWalkway010", 0.8, 1.0), "fabric": ("Fabric030", 0.35, 0.8),
    "leather": ("Leather026", 0.5, 0.8), "rubber": ("Rubber004", 0.5, 0.6), "solar": ("SolarPanel003", 2.4, 0.5),
    "foil": ("Foil002", 0.7, 1.0),
}
SHARED = {   # file: parameters
    "hull_plates": dict(rgb=(0.52, 0.53, 0.54), metallic=0.15, rough=0.48, plate=(1.6, 0.9), fasteners=True, wear=0.45, grime=0.55),
    "interior_panels": dict(rgb=(0.50, 0.51, 0.51), metallic=0.0, rough=0.55, plate=(1.1, 0.75), fasteners=True, wear=0.25, grime=0.35, seam=0.004),
    "deck_plate": dict(rgb=(0.62, 0.63, 0.65), metallic=0.55, rough=0.85, plate=(1.5, 1.5), wear=0.2, grime=0.6, tile="tread"),
}


def textures(tile=None):
    """Shader texture parameter -> resource path."""
    t = {"scratch_map": f"{T}/Scratches003/Scratches003_Color.jpg", "grime_map": f"{T}/SurfaceImperfections015/SurfaceImperfections015_Color.jpg"}
    if tile:
        s = MAPS[tile][0]
        t |= {"map_color": f"{T}/{s}/{s}_Color.jpg", "map_normal": f"{T}/{s}/{s}_NormalGL.jpg", "map_rough": f"{T}/{s}/{s}_Roughness.jpg"}
    return t


def tex_id(path):
    return "t_" + path.rsplit("/", 1)[1].split(".")[0].lower()


def ext_resources():
    """The [ext_resource] lines a scene needs to use params()."""
    paths = sorted({p for tile in (None, *MAPS) for p in textures(tile).values()})
    return "".join([f'[ext_resource type="Shader" path="{SHADER}" id="surface"]\n'] +
                   [f'[ext_resource type="Texture2D" path="{p}" id="{tex_id(p)}"]\n' for p in paths])


def params(rgb, metallic=0.0, rough=0.5, plate=None, seam=0.006, fasteners=False, bevel=0.012, wear=0.4, grime=0.4, tile=None, round_part=False, free_form=False):
    """ShaderMaterial properties for a surface; round_part for cylinders, free_form for meshes from meshes.py."""
    p = {"shader": 'ExtResource("surface")', "base_color": "Color({}, {}, {}, 1)".format(*rgb), "metallic": metallic, "roughness": rough,
         "bevel_m": bevel, "wear": wear, "grime": grime}
    if plate:
        p |= {"plate_m": f"Vector2({plate[0]}, {plate[1]})", "seam_m": seam, "fasteners": str(fasteners).lower()}
    if round_part:
        p["round_part"] = "true"
    if free_form:
        p["free_form"] = "true"
    if tile:
        p |= {"map_m": MAPS[tile][1], "map_depth": MAPS[tile][2]}
    p |= {k: f'ExtResource("{tex_id(v)}")' for k, v in textures(tile).items()}
    return {(k if k == "shader" else f"shader_parameter/{k}"): v for k, v in p.items()}


if __name__ == "__main__":
    for name, spec in SHARED.items():
        body = params(**spec)
        used = "".join(line + "\n" for line in ext_resources().splitlines() if any(line.split('id="')[1].split('"')[0] in str(v) for v in body.values()))
        with open(f"Assets/Materials/{name}.tres", "w") as f:
            f.write(f'[gd_resource type="ShaderMaterial" load_steps={used.count(chr(10)) + 1} format=3]\n\n{used}\n[resource]\n'
                    + "\n".join(f"{k} = {v}" for k, v in body.items()) + "\n")
        print(f"Assets/Materials/{name}.tres")
