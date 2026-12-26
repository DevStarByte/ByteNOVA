#!/usr/bin/env python3
"""Generates Scenes/Ships/Drover.tscn: the Tarnholt Drover H-96 ore hauler. Run from the repo root.

Front to back: chisel cab, crew cabin (airlock to port), spine walk between six ore bins in the open load frame,
engineering, reactor block between two drives, radiator sails on top. Main deck top at y = -0.5.
"""
import math

import tarnholt as th
import tarnholt_modules as mod
from tarnholt import ALONG_X, ALONG_Y, ALONG_Z, both, half, hoop, side
from tarnholt_modules import CEIL, DECK, TUN, W, Y90

x, n = th.Model(), th.Model()      # outside, inside
s = th.Scene("Drover", "drover", "Data/Ships/tarnholt_drover.json")
PORTALS = (-3.2, -0.4, 2.4, 5.2, 10.4)

mod.crew_module(x, n, s, "DROVER\nH-96", "THW-0417")
mod.bins_module(x, s, PORTALS[:4], "OB-16   16 m³\nMAX 40 t ORE")
mod.stern_module(x, n, s)
mod.sails_module(x, s, 38)

# ------------------------------------------------------------------------------------------------ load frame
for z in PORTALS:
    th.portal(x, z)


def frame(sx):
    for z0, z1 in zip(PORTALS, PORTALS[1:]):
        x.girder((4.1, 2.45, z0 + 0.15), (4.1, 2.45, z1 - 0.15), 0.26, 0.36)
        x.girder((4.18, -0.98, z0 + 0.15), (4.18, -0.98, z1 - 0.15), 0.26, 0.36)
        for za, zb in ((z0 + 0.14, z0 + 0.85), (z1 - 0.14, z1 - 0.85)):     # knee braces
            x.beam("frame2", (4.5, 1.35, za), (4.25, 2.3, zb), 0.12, 0.12)
            x.beam("frame2", (4.5, -0.1, za), (4.28, -0.8, zb), 0.12, 0.12)
    x.girder((4.1, 2.45, -3.35), (2.5, 2.05, -8.95), 0.26, 0.36)            # jaws closing on the cab collar
    x.girder((4.18, -0.98, -3.35), (2.52, -1.1, -9.0), 0.26, 0.36)
    x.beam("frame2", (3.35, 2.2, -5.9), (2.0, 2.2, -4.3), 0.1, 0.1)
    x.beam("frame2", (3.5, -1.05, -5.6), (2.2, -1.2, -4.3), 0.1, 0.1)
    for z in PORTALS[:4]:                             # spokes from the spine to the ring
        x.girder((0.98, 0.6, z), (4.36, 0.6, z), 0.2, 0.24, holes=False)
        x.beam("frame", (0.85, 1.88, z), (2.0, 2.9, z), 0.16, 0.16)
        x.beam("frame", (0.85, -0.7, z), (2.0, -1.25, z), 0.16, 0.14)
        hoop(x, "frame", half(0, *TUN), z - 0.1, z + 0.1, 0.06)
    for z in (-2.95, 4.95, 10.15):
        th.skid(x, 3.55, z, 1.5, -1.25)
    # service lines along the longerons
    for dy, m, r in ((0.30, "steel", 0.035), (0.24, "copper", 0.022), (0.36, "dark", 0.028)):
        x.tube(m, [(3.86, 2.45 - dy - 0.02, -3.0), (3.86, 2.45 - dy - 0.02, 5.0), (3.5, 2.1, 5.7), (3.3, 1.65, 6.2)], r, 8)


    x.girder((1.9, 3.0, 5.35), (1.9, 3.0, 10.25), 0.26, 0.34)                # radiator root beam
    x.beam("frame2", (1.35, 2.2, 7.4), (1.85, 2.9, 7.4), 0.14, 0.14)
    # nav lights at the frame's widest corners
    x.box("green" if sx > 0 else "redlamp", (4.72, 0.55, -3.3), (4.77, 0.65, -3.1), 0.01)
    x.lathe("frame2", (4.65, 0.6, -3.2), ALONG_X, [(0, 0.12), (0.07, 0.12), (0.07, 0)], 16)


both(x, frame)

# ------------------------------------------------------------------------------------------------ spine: tunnel shell, tanks, dorsal walkway
def spine(sx):
    a, b = half(5.35, *TUN), half(-3.5, *TUN)
    for k in range(5):
        x.quad("frame2", side(a, b, k))
    for z0, z1 in zip(PORTALS[:3], PORTALS[1:4]):
        x.tank("bone2", (0.46, 2.42, z0 + 0.25), (0.46, 2.42, z1 - 0.25), 0.40, 28)
        for t in (0.3, 0.7):
            z = z0 + (z1 - z0) * t
            x.lathe("frame", (0.46, 2.42, z - 0.05), ALONG_Z, [(0, 0.40), (0, 0.425), (0.1, 0.425), (0.1, 0.40)], 28)
            x.beam("frame", (0.46, 1.95, z), (0.46, 2.06, z), 0.5, 0.1, up=(0, 0, 1))
        x.tube("copper", [(0.12, 2.12, z1 - 0.42), (0.08, 2.05, z1 - 0.1), (0.08, 2.05, z1 + 0.1), (0.12, 2.12, z1 + 0.42)], 0.03, 8)
    # walkway over the tanks
    x.box("frame2", (0.44, 3.17, -3.3), (0.52, 3.25, 5.3), 0.012)
    for k in range(5):
        z = -3.2 + 2.1 * k
        x.tube("hazard", [(0.5, 3.22, z), (0.5, 3.75, z)], 0.02, 8)
    x.tube("hazard", [(0.5, 3.22, -3.25), (0.5, 3.77, -3.2), (0.5, 3.77, 5.2), (0.5, 3.22, 5.25)], 0.022, 8)
    x.tube("hazard", [(0.5, 3.5, -3.2), (0.5, 3.5, 5.2)], 0.014, 6)


both(x, spine)
x.box("grating", (-0.46, 3.2, -3.3), (0.46, 3.235, 5.3), 0)

# name boards on the upper longerons, crane fashion
for sx in (-1, 1):
    x.box("bone2", (sx * 4.56, 2.18, -2.7), (sx * 4.61, 2.72, 4.7), 0.012)
    for z in (-2.0, -0.95, 0.9, 2.95, 4.2):          # stand-offs, clear of the portal corners
        x.beam("frame", (sx * 4.2, 2.45, z), (sx * 4.57, 2.45, z), 0.06, 0.1)
    s.text("TARNHOLT", (sx * 4.615, 2.44, 1.0), (sx, 0, 0), 0.5, (0.045, 0.045, 0.048))
    th.emblem(x, (sx * 4.613, 2.45, -2.25), (0, 0, -sx), ALONG_Y, 0.46, "black")
    th.emblem(x, (sx * 4.613, 2.45, 4.25), (0, 0, -sx), ALONG_Y, 0.46, "black")

for sx, side_name in ((-1, "Port"), (1, "Stbd")):
    s.lamp(f"BinLight{side_name}", (sx * 5.2, 3.4, 1.0), 6.5, 1.2)

# ------------------------------------------------------------------------------------------------ spine walk, inside
s.solid("FloorSpine", (-0.8, DECK - 0.1, -3.6), (0.8, DECK, 5.4), "deck")
s.solid("CeilingSpine", (-0.83, CEIL, -3.5), (0.83, CEIL + 0.06, 5.3), W)
for sx, side_name in ((-1, "Port"), (1, "Stbd")):
    s.solid(f"SpineWall{side_name}", (sx * 0.75, DECK, -3.5), (sx * 0.83, CEIL, 5.3), W)
for z in (-2.45, -1.05, 0.35, 1.75, 3.15, 4.55):
    th.rib(n, 0.75, z, d=0.06, w=0.1)
for sx in (-1, 1):
    for z0, z1 in ((-3.45, -2.5), (-2.4, -1.1), (-1.0, 0.3), (0.4, 1.7), (1.8, 3.1), (3.2, 4.5), (4.6, 5.25)):
        th.wall_dress(n, sx * 0.75, -sx, z0, z1, pitch=1.3, rail=False)
    for k, z in enumerate((-1.75, 1.05, 3.85)):              # hatches into the ore bins
        mod.bin_hatch(n, s, sx, z, 2 * k + (1 if sx < 0 else 2), 3)
n.box("grating", (-0.36, DECK, -3.4), (0.36, DECK + 0.008, 5.25), 0)
for z in (-3.0, -0.35, 2.45, 5.0):
    n.box("frame2", (-0.2, CEIL - 0.05, z - 0.14), (0.2, CEIL, z + 0.14), 0.012)
    n.box("strip", (-0.16, CEIL - 0.056, z - 0.1), (0.16, CEIL - 0.049, z + 0.1), 0)
s.panel("SpinePanel", (0.69, 0.72, 2.45), -Y90, "Bin and thruster access", ["cargo", "rcs"])

s.node("CargoAccess", "cargo", (0.6, 0.55, 1.05), {})
s.node("CargoAccessPort", "cargo", (-0.6, 0.55, 1.05), {})
s.cabin_light("SpineLight", (0, 1.4, -1.7), 4.0, 0.9)
s.cabin_light("SpineLightAft", (0, 1.4, 3.5), 4.0, 0.9)
s.probe("ProbeSpine", (-0.8, -0.6, -3.6), (0.8, 1.86, 5.4))
s.hull_shape("Frame", (-4.65, -1.66, -3.4), (4.65, 3.2, 5.4))
s.hull_shape("Stern", (-4.65, -1.66, 5.4), (4.65, 3.2, 10.6))

if __name__ == "__main__":
    s.write({"ext_": x, "int_": n}, (0, DECK, -6.3))
