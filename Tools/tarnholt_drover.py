#!/usr/bin/env python3
"""Generates Scenes/Ships/Drover.tscn: the Tarnholt Drover H-96 ore hauler. Run from the repo root.

Front to back: chisel cab, crew cabin (airlock to port), spine walk between six ore bins in the open load frame,
engineering, reactor block between two drives, radiator sails on top. Main deck top at y = -0.5.
"""
import math

import tarnholt as th
from tarnholt import ALONG_X, ALONG_Y, ALONG_Z, add, annulus, both, grow, half, hoop, lerp, side, vec

DECK, CEIL = -0.5, 1.8
x = th.Model()      # outside
s = th.Scene("Drover", "drover", "Data/Ships/tarnholt_drover.json")

# ------------------------------------------------------------------------------------------------ hull rings
CAB_A = half(-9.0, 2.05, 1.6, 1.6, -1.5, -0.8, 1.2, 1.95)
CAB_B = half(-11.0, 1.95, 1.5, 1.5, -1.5, -0.8, 1.2, 1.95)
CAB_C = half(-12.9, 1.25, 1.05, 1.0, -0.739, -0.35, 0.15, 0.483)
HAB = (2.4, 1.75, 1.8, -1.5, -0.95, 1.45, 2.2)
TUN = (1.0, 0.8, 0.8, -0.8, -0.65, 1.75, 1.95)
ENG = (2.15, 1.5, 1.6, -1.3, -0.75, 1.55, 2.25)
PORTALS = (-3.2, -0.4, 2.4, 5.2, 10.4)


def cab(sx):
    # rear section: belly and bilge, a side window, shoulder with a raised plate, skylight
    q = [side(CAB_A, CAB_B, k) for k in range(5)]
    x.skin(q[0]); x.skin(q[1])
    x.windowed(q[2], 0.34, 0.86, 0.50, 0.95)
    x.patch(q[2], 0.05, 0.92, 0.06, 0.42, 0.03)
    x.skin(q[3]); x.patch(q[3], 0.08, 0.92, 0.16, 0.84, 0.035, 0.02)
    x.windowed(q[4], 0.35, 0.80, 0.14, 0.86, 0.06)
    # wedge front: windscreen, corner pane, side quarter light, chin window
    q = [side(CAB_B, CAB_C, k) for k in range(5)]
    x.skin(q[0])
    x.pane(q[1], (0.06, 0.12, 0.06, 0.5))
    lo = [q[2][0], q[2][1], lerp(q[2][1], q[2][2], 0.62), lerp(q[2][0], q[2][3], 0.45)]
    hi = [lo[3], lo[2], q[2][2], q[2][3]]
    x.skin(lo); x.patch(lo, 0.1, 0.8, 0.15, 0.85, 0.03)
    x.pane(hi, (0.06, 0.4, 0.06, 0.08))
    x.pane(q[3], (0.05, 0.10, 0.05, 0.08))
    x.pane(q[4], (0.05, 0.16, 0.045, 0.10))
    # nose plate, brow over the windscreen, belly strakes
    x.quad("ochre", [CAB_C[0], CAB_C[5], CAB_C[4], CAB_C[1]] if sx else [])
    x.quad("ochre", [CAB_C[1], CAB_C[4], CAB_C[3], CAB_C[2]])
    x.beam("frame", (0, 2.03, -11.12), (1.56, 2.03, -11.12), 0.34, 0.07, c=0.02)
    x.beam("frame", (1.54, 2.02, -11.12), (2.03, 1.24, -11.12), 0.34, 0.07, up=(0.8, 0.6, 0), c=0.02)
    for k in range(4):
        x.box("lamp" if k % 3 == 0 else "frame2", (0.25 + 0.34 * k, 2.07, -11.27), (0.47 + 0.34 * k, 2.17, -11.13), 0.015)
        x.box("frame2", (0.22 + 0.34 * k, 2.05, -11.24), (0.50 + 0.34 * k, 2.20, -11.08), 0.02)
    for z in (-9.6, -10.2, -10.8):
        x.beam("frame2", (0.0, -1.52, z), (1.55, -1.52, z), 0.08, 0.05)
    # tusks: the lower load beams run on under the cab to the push bar
    x.girder((2.45, -1.1, -9.1), (1.95, -1.12, -12.95), 0.2, 0.34)
    x.beam("frame", (1.95, -1.12, -12.8), (1.12, -0.45, -12.8), 0.14, 0.14)
    x.box("frame2", (1.72, -1.36, -13.12), (2.2, -0.82, -12.86), 0.04)
    for dy in (-1.2, -0.98):
        x.lathe("dark", (1.96, dy, -13.12), (0, 0, -1), [(0, 0.1), (0.05, 0.1), (0.05, 0.085), (0.02, 0.08)], 18)
        x.lathe("lamp", (1.96, dy, -13.12), (0, 0, -1), [(0.03, 0.08), (0.03, 0)], 18)


both(x, cab)
x.girder((-1.75, -1.12, -13.0), (1.75, -1.12, -13.0), 0.2, 0.3, pitch=0.5)       # push bar
for sx in (-1, 1):
    x.box("rubber", (sx * 0.35, -1.29, -13.2), (sx * 1.15, -0.95, -13.1), 0.03)
# nose instruments
x.box("frame2", (-0.62, -0.42, -13.0), (0.62, 0.22, -12.88), 0.03)
x.lathe("dark", (0, -0.1, -13.0), (0, 0, -1), [(0, 0.27), (0.05, 0.27), (0.12, 0.235), (0.17, 0.15), (0.19, 0.0)], 28, smooth=True)
x.torus("steel", (0, -0.1, -13.0), ALONG_Z, 0.28, 0.025, 28, 8)
for sx in (-1, 1):
    x.box("dark", (sx * 0.38, -0.32, -13.03), (sx * 0.55, 0.12, -12.98), 0.01)
    x.lathe("screen", (sx * 0.465, 0.02, -13.035), (0, 0, -1), [(0.005, 0.05), (0.005, 0)], 16)
    x.lathe("screen", (sx * 0.465, -0.2, -13.035), (0, 0, -1), [(0.005, 0.05), (0.005, 0)], 16)
    x.lathe("steel", (sx * 0.86, -0.12, -12.9), (0, 0, -1), [(0, 0.13), (0.07, 0.13), (0.07, 0.11), (0.03, 0.1)], 20)
    x.lathe("lamp", (sx * 0.86, -0.12, -12.9), (0, 0, -1), [(0.04, 0.1), (0.04, 0)], 20)
    x.tube("steel", [(sx * 0.7, 0.62, -12.72), (sx * 0.35, 0.95, -12.32), (sx * 0.5, 1.45, -11.72)], 0.012, 6)   # wiper
    x.tube("hazard", [(sx * 1.35, -0.45, -12.75), (sx * 1.48, -0.42, -12.72), (sx * 1.92, -0.35, -11.5), (sx * 1.82, -0.38, -11.45)], 0.018, 8)

# ------------------------------------------------------------------------------------------------ crew cabin shell
HAB_Z = (-9.12, -7.3, -4.3, -3.5)


def hab(sx):
    for z1, z0 in zip(HAB_Z[1:], HAB_Z):     # z0 forward of z1
        a, b = half(z1, *HAB), half(z0, *HAB)
        pod = sx < 0 and z0 == -7.3          # the airlock pod takes this bay's side and shoulder to port
        for k in range(5):
            q = side(a, b, k)
            if pod and k in (2, 3):
                continue
            if sx > 0 and z0 == -7.3 and k == 2:
                x.windowed(q, 0.45, 0.78, 0.56, 0.90, 0.07, 0.42)
                x.patch(q, 0.04, 0.96, 0.05, 0.45, 0.04)
                continue
            x.quad("ochre", q)
            if k in (2, 3, 4):
                n = max(1, round((z1 - z0) / 1.0))
                for i in range(n):
                    x.patch(q, (i + 0.06) / n, (i + 0.94) / n, 0.08 if k != 2 else 0.05, 0.92 if k != 4 else 0.7, 0.035, 0.02)
    for z in (-7.3, -4.3):
        r = half(z, *HAB)
        hoop(x, "frame", r, z - 0.09, z + 0.09, 0.09, skip=(2, 3) if sx < 0 else ())
    ring = half(0, *HAB)
    hoop(x, "frame", ring, -9.2, -8.86, 0.14)                    # the collar that carries the cab
    hoop(x, "frame", ring, -3.66, -3.42, 0.13)
    annulus(x, "frame2", grow(ring, 0.1), half(0, *CAB_A_P), -9.16, -1)
    annulus(x, "frame2", ring, half(0, *TUN), -3.46, 1)
    bolts = [p for z in (-9.2,) for a, b in zip(grow(ring, 0.08), grow(ring, 0.08)[1:]) for p in [(*lerp(a, b, t)[:2], z) for t in (0.1, 0.3, 0.5, 0.7, 0.9)]]
    x.bolts("steel", bolts, (0, 0, -1), 0.03, 0.03)


CAB_A_P = (2.05, 1.6, 1.6, -1.5, -0.8, 1.2, 1.95)
both(x, hab)

# starboard: equipment boxes, ladder up the side, vents
for k in range(6):
    x.tube("hazard", [(2.42, -0.7 + 0.42 * k, -8.5), (2.56, -0.7 + 0.42 * k, -8.5), (2.56, -0.7 + 0.42 * k, -8.05), (2.42, -0.7 + 0.42 * k, -8.05)], 0.018, 8)
x.box("frame2", (2.4, -0.85, -6.9), (2.62, -0.3, -5.8), 0.04)
for k in range(4):
    x.box("dark", (2.6, -0.78 + 0.12 * k, -6.8), (2.63, -0.72 + 0.12 * k, -5.9), 0.004)
# roof: antenna farm, mast, dish, beacon, hatch, EVA rails
x.lathe("frame2", (0.75, 2.22, -6.2), ALONG_Y, [(0, 0.42), (0.1, 0.42), (0.14, 0.38), (0.14, 0)], 28)
x.torus("steel", (0.75, 2.36, -6.2), ALONG_Y, 0.2, 0.02, 20, 6)
x.lathe("steel", (-0.7, 2.22, -5.4), ALONG_Y, [(0, 0.12), (0.35, 0.08), (0.35, 0)], 14)
x.lathe("bone2", (-0.7, 2.55, -5.4), th.unit((-0.35, 1, -0.55)), [(0.0, 0.06), (0.05, 0.3), (0.16, 0.52), (0.165, 0.5), (0.07, 0.28), (0.03, 0.0)], 30, smooth=True)
x.tube("steel", [(-0.7, 2.6, -5.4), (-0.86, 3.02, -5.64)], 0.015, 6)
for px, pz, h in ((0.35, -8.2, 1.3), (-0.2, -8.35, 0.8), (1.1, -8.3, 0.6)):
    x.lathe("dark", (px, 2.2, pz), ALONG_Y, [(0, 0.06), (0.08, 0.05), (0.1, 0.018), (h, 0.008), (h, 0)], 8)
x.lathe("frame2", (-0.6, 2.22, -7.9), ALONG_Y, [(0, 0.11), (0.06, 0.11), (0.06, 0.08)], 16)
x.lathe("redlamp", (-0.6, 2.28, -7.9), ALONG_Y, [(0, 0.075), (0.07, 0.07), (0.11, 0.04), (0.11, 0)], 16)
both(x, lambda sx: x.tube("hazard", [(1.55, 2.2, -8.6), (1.55, 2.4, -8.6), (1.55, 2.4, -4.0), (1.55, 2.2, -4.0)], 0.022, 8))

# ------------------------------------------------------------------------------------------------ airlock pod (built to starboard, mirrored to port)
PZ0, PZ1, PC = -7.22, -4.22, -5.9        # pod ends, hatch centre
with x.mirrored():
    yz = [(PZ0, -0.55), (PZ0, 1.72), (PZ0 + 0.33, 2.05), (PZ1 - 0.33, 2.05), (PZ1, 1.72), (PZ1, -0.55), (PZ1 - 0.33, -0.88), (PZ0 + 0.33, -0.88)]
    mid = (sum(p[0] for p in yz) / 8, sum(p[1] for p in yz) / 8)
    for i in range(8):
        (za, ya), (zb, yb) = yz[i], yz[(i + 1) % 8]
        inner = 1.92 if min(ya, yb) > 1.6 else 2.3
        q = [(inner, ya, za), (inner, yb, zb), (3.72, yb, zb), (3.72, ya, za)]
        n = th.normal(tuple(q))
        if n[1] * ((ya + yb) / 2 - mid[1]) + n[2] * ((za + zb) / 2 - mid[0]) < 0:
            q = q[::-1]
        x.quad("ochre", q)
        k = 0.9
        c = [(3.82, mid[1] + (y - mid[1]) * 0.965, mid[0] + (z - mid[0]) * 0.965) for z, y in ((za, ya), (zb, yb))]
        e = [(3.72, ya, za), (3.72, yb, zb), c[1], c[0]]
        if th.normal(tuple(e))[0] < 0:
            e = e[::-1]
        x.quad("frame", e)
    zz = [mid[0] + (z - mid[0]) * 0.965 for z, _ in yz]; yy = [mid[1] + (y - mid[1]) * 0.965 for _, y in yz]
    h0, h1, y0, y1 = PC - 0.55, PC + 0.55, -0.35, 1.65         # hatch opening
    X = 3.82
    for poly in ([(zz[7], yy[7]), (h0, yy[7]), (h0, yy[2]), (zz[2], yy[2]), (zz[1], yy[1]), (zz[0], yy[0])],
                 [(h1, yy[7]), (zz[6], yy[6]), (zz[5], yy[5]), (zz[4], yy[4]), (zz[3], yy[3]), (h1, yy[2])],
                 [(h0, yy[7]), (h1, yy[7]), (h1, y0), (h0, y0)], [(h0, y1), (h1, y1), (h1, yy[2]), (h0, yy[2])]):
        p = [(X, y, z) for z, y in poly]
        x.face("ochre", p if th.normal(tuple(p))[0] > 0 else p[::-1])
    # hatch surround, sliding-door rail, grab rails, lamps, step
    for lo, hi in (((h0 - 0.14, y0 - 0.14), (h0, y1 + 0.14)), ((h1, y0 - 0.14), (h1 + 0.06, y1 + 0.14)), ((h0, y1), (h1, y1 + 0.14)), ((h0, y0 - 0.14), (h1, y0))):
        x.box("frame", (X - 0.12, lo[1], lo[0]), (X + 0.02, hi[1], hi[0]), 0.012)
    x.stripes((X + 0.021, y1 + 0.02, h1), (0, 0, -1), (0, 1, 0), 1.1, 0.1, 9)
    x.stripes((X + 0.021, y0 - 0.12, h1), (0, 0, -1), (0, 1, 0), 1.1, 0.1, 9)
    for y in (y0 - 0.1, y1 + 0.1):
        x.box("steel", (X + 0.0, y - 0.035, h1 + 0.06), (X + 0.09, y + 0.035, PZ1 + 0.02), 0.01)
    x.tube("hazard", [(X, 0.0, h0 - 0.3), (X + 0.12, 0.0, h0 - 0.3), (X + 0.12, 1.45, h0 - 0.3), (X, 1.45, h0 - 0.3)], 0.02, 8)
    x.box("green", (X, 1.86, PC - 0.18), (X + 0.04, 1.92, PC + 0.18), 0.008)
    x.box("frame2", (X, 1.82, PC - 0.24), (X + 0.03, 1.96, PC + 0.24), 0.01)
    x.box("lamp", (X - 0.02, 1.80, h0 - 0.45), (X + 0.05, 1.88, h0 - 0.2), 0.01)
    for k in range(3):
        x.patch([(2.5, 2.05, PZ1 - 0.35), (2.5, 2.05, PZ0 + 0.35), (3.7, 2.05, PZ0 + 0.35), (3.7, 2.05, PZ1 - 0.35)][::-1], 0.08, 0.92, (k + 0.06) / 3, (k + 0.94) / 3, 0.03)

# ------------------------------------------------------------------------------------------------ load frame
for z in PORTALS:
    th.portal(x, z)


def frame(sx):
    for z0, z1 in zip(PORTALS, PORTALS[1:]):
        n = 2 if z0 > 5 else 1                       # longerons, portal to portal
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

# ------------------------------------------------------------------------------------------------ ore bins
BIN = [(1.22, -0.42), (1.9, -1.08), (3.0, -1.08), (4.0, -0.2), (4.0, 1.82), (3.28, 2.66), (1.22, 2.66)]


def bins(sx):
    for n, (p0, p1) in enumerate(zip(PORTALS[:3], PORTALS[1:4])):
        z0, z1 = p0 + 0.24, p1 - 0.24
        mid = (2.6, 0.8)
        def ring(z, k=1.0): return [(mid[0] + (u - mid[0]) * k, mid[1] + (v - mid[1]) * k, z) for u, v in BIN]
        x.loft("bone", [ring(z1, 0.95), ring(z1 - 0.1), ring(z0 + 0.1), ring(z0, 0.95)])
        q = [side(ring(z1 - 0.1), ring(z0 + 0.1), k) for k in range(7)]
        for i in range(7):      # pressed ribs down the outer side, open in the middle for the number board
            u = 0.03 + 0.94 * i / 6
            for k, v0, v1 in ((2, 0.02, 0.98), (3, 0.0, 1.0), (4, 0.03, 0.97)):
                if k == 3 and i in (2, 3, 4):
                    x.patch(q[k], u - 0.022, u + 0.022, 0.0, 0.2, 0.075, 0.02, m="bone2")
                    x.patch(q[k], u - 0.022, u + 0.022, 0.76, 1.0, 0.075, 0.02, m="bone2")
                else:
                    x.patch(q[k], u - 0.022, u + 0.022, v0, v1, 0.075, 0.02, m="bone2")
        x.patch(q[3], 0.24, 0.76, 0.2, 0.76, 0.05, 0.02)                    # number board
        for k, v in ((3, 0.02), (3, 0.98), (2, 0.5)):
            x.patch(q[k], 0.0, 1.0, v - 0.025, v + 0.025, 0.09, 0.02, m="bone2")
        # lid: two leaves with ribs, hinges, latches and rams
        for a, b in ((0.01, 0.49), (0.51, 0.99)):
            x.patch(q[5], a, b, 0.05, 0.94, 0.09, 0.03)
            for t in (0.2, 0.5, 0.8):
                x.patch(q[5], a + (b - a) * t - 0.012, a + (b - a) * t + 0.012, 0.08, 0.9, 0.05, 0.015, lift=0.088)
        for z in (z0 + 0.35, z1 - 0.35):
            x.drum("steel", (1.3, 2.74, z - 0.12), (1.3, 2.74, z + 0.12), 0.055, 12)
            x.drum("frame2", (1.35, 2.86, z + 0.2), (2.0, 2.80, z + 0.2), 0.05, 12)
            x.rod("steel", (2.0, 2.80, z + 0.2), (2.6, 2.79, z + 0.2), 0.026)
            x.box("hazard", (3.12, 2.66, z - 0.07), (3.3, 2.80, z + 0.07), 0.015)
        # discharge gate under the bin
        x.box("frame2", (1.95, -1.2, z0 + 0.35), (2.95, -1.05, z1 - 0.35), 0.02)
        x.box("steel", (2.05, -1.25, z0 + 0.45), (2.85, -1.18, z1 - 0.45), 0.01)
        x.drum("frame2", (1.65, -1.2, (z0 + z1) / 2), (2.1, -1.2, (z0 + z1) / 2), 0.055, 12)
        # level gauge: a column of lamps beside the number board
        gz = z0 + 0.1 + (z1 - z0 - 0.2) * 0.13
        x.box("dark", (4.0, 0.05, gz - 0.05), (4.07, 1.4, gz + 0.05), 0.01)
        fill = (7, 5, 8)[n]
        for i in range(10):
            x.box("amber" if i < fill else "frame2", (4.06, 0.11 + 0.128 * i, gz - 0.03), (4.082, 0.17 + 0.128 * i, gz + 0.03), 0.004)
        s.text(f"{2 * n + (1 if sx < 0 else 2)}", (sx * 4.056, 1.0, (z0 + z1) / 2), (sx, 0, 0), 0.62, (0.05, 0.05, 0.05))
        s.text("OB-16   16 m³\nMAX 40 t ORE", (sx * 4.056, 0.5, (z0 + z1) / 2), (sx, 0, 0), 0.1, (0.05, 0.05, 0.05))


both(x, bins)
# name boards on the upper longerons, crane fashion
for sx in (-1, 1):
    x.box("bone2", (sx * 4.24, 2.18, -2.7), (sx * 4.29, 2.72, 4.7), 0.012)
    s.text("TARNHOLT", (sx * 4.295, 2.44, 1.0), (sx, 0, 0), 0.5, (0.045, 0.045, 0.048))
    th.emblem(x, (sx * 4.293, 2.45, -2.25), (0, 0, -sx), ALONG_Y, 0.46, "black")
    th.emblem(x, (sx * 4.293, 2.45, 4.25), (0, 0, -sx), ALONG_Y, 0.46, "black")

# ------------------------------------------------------------------------------------------------ engineering shell and reactor block
TAIL = (1.7, 1.15, 1.2, -1.0, -0.5, 1.2, 1.8)


def stern(sx):
    r = [half(5.3, *ENG), half(7.4, *ENG), half(9.6, *ENG), half(11.3, *TAIL)]
    for i, (b, a) in enumerate(zip(r, r[1:])):
        for k in range(5):
            q = side(a, b, k)
            x.quad("ochre" if i < 2 else "frame2", q)
            if k in (2, 3, 4) and i < 2:
                for j in range(2):
                    x.patch(q, (j + 0.06) / 2, (j + 0.94) / 2, 0.1, 0.9, 0.035, 0.02)
            if i == 2 and k in (2, 3):
                for j in range(7):      # reactor cooling fins
                    x.patch(q, 0.08 + 0.12 * j, 0.115 + 0.12 * j, 0.08, 0.92, 0.12, 0.015, m="bell")
    ring = half(0, *ENG)
    annulus(x, "frame2", ring, half(0, *TUN), 5.32, -1)
    for z in (5.45, 7.4, 9.55):
        hoop(x, "frame", ring, z - 0.09, z + 0.09, 0.08)
    tail = half(0, *TAIL)
    hoop(x, "frame", tail, 11.1, 11.4, 0.12)
    annulus(x, "dark", grow(tail, 0.1), [(0, 0.35, 0), (0.12, 0.38, 0), (0.15, 0.45, 0), (0.15, 0.55, 0), (0.12, 0.62, 0), (0, 0.65, 0)], 11.36, 1)
    # drive cradle: collars tied to the portals
    for z in (5.55, 10.1):
        x.lathe("frame", (3.3, 0.6, z - 0.12), ALONG_Z, [(0, 0.85), (0, 1.03), (0.24, 1.03), (0.24, 0.85)] if z > 6 else [(0, 0.3), (0, 0.5), (0.24, 0.5), (0.24, 0.3)], 32)
        k = 1.0 if z > 6 else 0.48
        for a in (20, 70, 200, 290, 340):
            c, d = math.cos(math.radians(a)), math.sin(math.radians(a))
            reach = {20: 1.24, 70: 2.3, 200: 1.15, 290: 1.95, 340: 1.24}[a]
            x.beam("frame", (3.3 + c * k, 0.6 + d * k, z), (3.3 + c * reach, 0.6 + d * reach, z + 0.12), 0.16, 0.2)
    th.drive(x, 3.3, 0.6, 6.25)
    x.girder((1.9, 3.0, 5.35), (1.9, 3.0, 10.25), 0.26, 0.34)                # radiator root beam
    x.beam("frame2", (1.35, 2.2, 7.4), (1.85, 2.9, 7.4), 0.14, 0.14)
    # decoy tubes and stern lamps
    x.box("frame2", (1.25, -0.85, 11.0), (1.95, -0.3, 11.5), 0.04)
    for i in range(6):
        x.lathe("dark", (1.38 + 0.22 * (i % 3), -0.7 + 0.26 * (i // 3), 11.5), ALONG_Z, [(0, 0.085), (0.04, 0.085), (0.04, 0.07), (-0.1, 0.07), (-0.1, 0)], 12)
    x.box("lamp", (1.5, 1.05, 11.35), (1.7, 1.13, 11.44), 0.01)
    th.thruster_block(x, (4.82, 1.55, 10.4), 1, 1)
    th.thruster_block(x, (4.82, -0.25, 10.4), 1, 1)
    th.thruster_block(x, (2.78, 1.05, -9.02), 1, -1)
    th.thruster_block(x, (2.78, -0.55, -9.02), 1, -1)
    # nav lights at the frame's widest corners
    x.box("green" if sx > 0 else "redlamp", (4.72, 0.55, -3.3), (4.77, 0.65, -3.1), 0.01)
    x.lathe("frame2", (4.65, 0.6, -3.2), ALONG_X, [(0, 0.12), (0.07, 0.12), (0.07, 0)], 16)


both(x, stern)
# long-range drive emitter
at = (0, 0.5, 11.3)
x.lathe("bell", at, ALONG_Z, [(0, 0.85), (0.35, 0.80), (0.5, 0.86), (0.75, 0.86), (0.85, 0.74), (0.6, 0.6), (0.6, 0)], 36)
for t, R in ((0.12, 0.86), (0.27, 0.84)):
    x.torus("copper", (0, 0.5, 11.3 + t), ALONG_Z, R, 0.05, 36, 8)
for i in range(12):
    a = 2 * math.pi * i / 12
    c, d = math.cos(a), math.sin(a)
    x.beam("frame2", (c * 0.9, 0.5 + d * 0.9, 11.4), (c * 0.9, 0.5 + d * 0.9, 12.15), 0.06, 0.1, up=(c, d, 0))
    x.beam("copper", (c * 0.2, 0.5 + d * 0.2, 11.93), (c * 0.56, 0.5 + d * 0.56, 11.93), 0.05, 0.05)
x.lathe("plasma", (0, 0.5, 11.9), ALONG_Z, [(0.02, 0.17), (0.05, 0.12), (0.05, 0)], 20)

# ------------------------------------------------------------------------------------------------ radiator sails
CANT = math.radians(38)


def sails(sx):
    c, d = math.cos(CANT), math.sin(CANT)
    with x.at((1.9, 3.24, 0), (d, c, 0), (-c, d, 0), ALONG_Z):
        th.radiator(x, 4.35, 7.55, 1.3)
        th.radiator(x, 7.8, 11.0, 0.0)
        x.beam("steel", (3.2, 0.0, 7.5), (3.2, 0.0, 7.85), 0.08, 0.08)
    for z in (5.3, 7.68, 10.3):      # stays from the frame's shoulder to the sails
        x.rod("steel", (3.9, 2.55, z), (1.9 + d * 2.3, 3.24 + c * 2.3 - 0.03, z), 0.035)
        with x.at((1.9 + d * 2.3, 3.24 + c * 2.3, z), (d, c, 0), (-c, d, 0), ALONG_Z):
            x.box("frame", (-0.14, -0.13, -0.11), (0.14, -0.02, 0.11), 0.03)
        x.box("frame", (3.8, 2.5, z - 0.09), (4.0, 2.68, z + 0.09), 0.03)
    x.tube("copper", [(1.75, 3.2, 10.95), (1.6, 2.9, 11.0), (1.4, 2.4, 10.6), (1.3, 2.1, 10.2)], 0.055, 10)
    x.tube("steel", [(1.75, 3.2, 4.4), (1.5, 2.95, 4.7), (1.35, 2.5, 5.2), (1.3, 2.2, 5.7)], 0.055, 10)


both(x, sails)

# ------------------------------------------------------------------------------------------------ gun pod (starboard tusk), search light (port tusk)
x.box("ochre2", (2.36, -0.88, -11.6), (2.88, -0.36, -9.75), 0.09)
x.beam("frame", (2.25, -1.05, -10.7), (2.55, -0.8, -10.7), 0.5, 0.12)
x.drum("frame2", (2.62, -0.62, -12.0), (2.62, -0.62, -11.55), 0.17, 20)
x.lathe("dark", (2.62, -0.62, -11.95), (0, 0, -1), [(0, 0.09), (0.55, 0.075), (0.55, 0.05), (1.0, 0.045), (1.0, 0.07), (1.15, 0.07), (1.15, 0.03), (1.0, 0.03)], 16)
for k in range(5):
    x.box("dark", (2.87, -0.8 + 0.08 * k, -11.3), (2.895, -0.76 + 0.08 * k, -10.6), 0.004)
x.beam("frame", (-2.25, -1.05, -10.7), (-2.6, -0.75, -10.7), 0.3, 0.12)
x.drum("frame2", (-2.62, -0.6, -10.9), (-2.62, -0.6, -10.4), 0.24, 24)
x.lathe("steel", (-2.62, -0.6, -10.9), (0, 0, -1), [(0, 0.26), (0.12, 0.27), (0.12, 0.24), (0.04, 0.22)], 24)
x.lathe("lamp", (-2.62, -0.6, -10.9), (0, 0, -1), [(0.05, 0.22), (0.05, 0)], 24)
# lettering and marks on the cab and cabin
for sx in (-1, 1):
    s.text("DROVER\nH-96", (sx * 2.445, -0.05 if sx > 0 else 1.28, -4.95 if sx > 0 else -8.1), (sx, 0, 0), 0.17)
    th.emblem(x, (-2.452, 0.45, -8.1) if sx < 0 else (2.452, 0.75, -5.0), (0, 0, -sx), ALONG_Y, 0.8)
s.text("THW-0417", (0.95, -0.55, -12.93), (0, 0, -1), 0.13)
s.text("RESCUE", (-3.835, 1.3, -4.75), (-1, 0, 0), 0.12)

# ------------------------------------------------------------------------------------------------ work lights
for sx, n in ((-1, "Port"), (1, "Stbd")):
    s.lamp(f"BinLight{n}", (sx * 5.2, 3.4, 1.0), 6.5, 1.2)
    s.lamp(f"DriveGlow{n}", (sx * 3.3, 0.6, 11.8), 3.0, 1.6, (0.45, 0.72, 1))
s.lamp("HatchLight", (-4.5, 1.9, -6.6), 3.5, 0.8)

# ================================================================================================ interior
n = th.Model()
Y90, PI = math.pi / 2, math.pi
W = "liner"
# ---- walkable boxes
s.solid("FloorCockpit", (-1.66, DECK - 0.1, -11.5), (1.66, DECK, -9.0), "deck")
s.solid("FloorPedals", (-1.2, DECK - 0.1, -12.3), (1.2, DECK, -11.5), "deck")
s.solid("FloorCabin", (-1.98, DECK - 0.1, -9.0), (1.98, DECK, -3.6), "deck")
s.solid("FloorAirlock", (-3.72, DECK - 0.1, -7.0), (-1.98, DECK, -4.8), "deck")
s.solid("FloorSpine", (-0.8, DECK - 0.1, -3.6), (0.8, DECK, 5.4), "deck")
s.solid("FloorEngineering", (-1.83, DECK - 0.1, 5.4), (1.83, DECK, 9.5), "deck")
s.solid("CeilingCockpit", (-1.5, CEIL + 0.03, -11.0), (1.5, CEIL + 0.08, -9.1))
s.solid("CeilingCabin", (-1.98, CEIL, -9.1), (1.98, CEIL + 0.06, -3.5), W)
s.solid("CeilingAirlock", (-3.72, CEIL, -7.0), (-1.98, CEIL + 0.08, -4.8), W)
s.solid("CeilingSpine", (-0.83, CEIL, -3.5), (0.83, CEIL + 0.06, 5.3), W)
s.solid("CeilingEngineering", (-1.83, CEIL, 5.3), (1.83, CEIL + 0.06, 9.5), W)
for sx, side_name in ((-1, "Port"), (1, "Stbd")):
    s.solid(f"CockpitSide{side_name}", (sx * 1.62, DECK, -11.6), (sx * 1.72, CEIL, -9.1))
    s.solid(f"CockpitFront{side_name}", (sx * 1.25, DECK, -12.4), (sx * 1.62, CEIL, -11.6))
    s.solid(f"SpineWall{side_name}", (sx * 0.75, DECK, -3.5), (sx * 0.83, CEIL, 5.3), W)
    s.solid(f"EngWall{side_name}", (sx * 1.75, DECK, 5.4), (sx * 1.83, CEIL, 9.5), W)
WZ0, WZ1, WY0, WY1 = -6.58, -5.71, 0.45, 1.15         # cabin window (starboard)
s.solid("CabinWallStbdFwd", (1.9, DECK, -9.0), (1.98, CEIL, WZ0), W)
s.solid("CabinWallStbdAft", (1.9, DECK, WZ1), (1.98, CEIL, -3.6), W)
s.solid("CabinWallStbdLow", (1.9, DECK, WZ0), (1.98, WY0, WZ1), W)
s.solid("CabinWallStbdHigh", (1.9, WY1, WZ0), (1.98, CEIL, WZ1), W)
s.solid("CabinWallPortFwd", (-1.98, DECK, -9.0), (-1.9, CEIL, -7.3), W)
s.solid("CabinWallPortLock", (-2.1, DECK, -7.3), (-1.9, CEIL, PC - 0.45), W)
s.solid("CabinWallPortLockAft", (-2.1, DECK, PC + 0.45), (-1.9, CEIL, -4.35), W)
s.solid("CabinWallPortHeader", (-2.1, 1.5, PC - 0.45), (-1.9, CEIL, PC + 0.45), W)
s.solid("CabinWallPortAft", (-1.98, DECK, -4.35), (-1.9, CEIL, -3.6), W)
s.solid("LockWallFwd", (-3.72, DECK, -7.0), (-2.1, CEIL, -6.9), W)
s.solid("LockWallAft", (-3.72, DECK, -4.9), (-2.1, CEIL, -4.8), W)
s.solid("LockOuterFwd", (-3.72, DECK, -6.9), (-3.5, CEIL, PC - 0.55), W)
s.solid("LockOuterAft", (-3.72, DECK, PC + 0.55), (-3.5, CEIL, -4.9), W)
s.solid("LockOuterHeader", (-3.72, 1.65, PC - 0.55), (-3.5, CEIL, PC + 0.55), W)
s.solid("LockOuterSill", (-3.72, DECK, PC - 0.55), (-3.5, -0.35, PC + 0.55), "frame2")
for name, z, w in (("Cab", -9.0, 1.98), ("Spine", -3.6, 1.98), ("Eng", 5.4, 1.83)):
    s.solid(f"Bulkhead{name}L", (-w, DECK, z - 0.1), (-0.45, CEIL, z + 0.1), W)
    s.solid(f"Bulkhead{name}R", (0.45, DECK, z - 0.1), (w, CEIL, z + 0.1), W)
    s.solid(f"Bulkhead{name}Header", (-0.45, 1.5, z - 0.1), (0.45, CEIL, z + 0.1), W)
s.solid("EngAftWall", (-1.83, DECK, 9.4), (1.83, CEIL, 9.5), W)
th.doorway(n, s, -9.0, ("CREW", "COCKPIT"))
th.doorway(n, s, -3.6, ("SPINE WALK", "CREW"))
th.doorway(n, s, 5.4, ("ENGINEERING", "SPINE WALK"))

# ---- cockpit
SEAT_Z = -10.3
for cx, name in ((-0.72, "Pilot"), (0.72, "CoPilot")):
    th.crew_seat(n, s, name, cx, SEAT_Z)
dash = [(-11.12, 0.10), (-11.12, 0.19), (-11.60, 0.56), (-12.15, 0.47), (-12.25, 0.05), (-11.75, -0.05)]      # (z, y) profile
with n.at((0, 0, 0)):
    ends = [[(sx * (1.5 if z > -11.7 else 1.27), y, z) for z, y in dash] for sx in (-1, 1)]
    n.convex("frame2", [ends[0], ends[1]] + [[ends[0][i], ends[0][(i + 1) % 6], ends[1][(i + 1) % 6], ends[1][i]] for i in range(6)])
s.solid("Dash", (-1.5, 0.0, -12.3), (1.5, 0.45, -11.35))
s.solid("DashFoot", (-1.25, DECK, -12.35), (1.25, 0.1, -12.1))
n.box("frame2", (-1.2, DECK, -12.3), (1.2, 0.1, -12.12), 0.02)
FACE_Y, FACE_Z = (0, 0.61, -0.792), (0, 0.792, 0.61)      # up along the sloped face, its normal
def on_dash(u, v, h=0.0): return add(add((u, 0.19, -11.12), th.mul(FACE_Y, v)), th.mul(FACE_Z, h))
for k in range(5):
    u = -0.98 + 0.49 * k
    with n.at(on_dash(u, 0.31), ALONG_X, FACE_Y, FACE_Z):
        n.box("frame", (-0.235, -0.185, 0), (0.235, 0.185, 0.02), 0.012)
        n.box("screen", (-0.21, -0.16, 0.018), (0.21, 0.16, 0.022), 0)
    th.switches(n, on_dash(u - 0.19, 0.045), ALONG_X, FACE_Y, 9, 1, 0.047, 0.05, k)
    th.switches(n, on_dash(u - 0.19, 0.55), ALONG_X, FACE_Y, 9, 1, 0.047, 0.05, k + 2)
n.beam("rubber", (-1.5, 0.57, -11.68), (1.5, 0.57, -11.68), 0.26, 0.07, c=0.03)        # glare shield
n.tube("hazard", [(-1.42, 0.12, -11.1), (-1.42, 0.10, -11.02), (1.42, 0.10, -11.02), (1.42, 0.12, -11.1)], 0.016, 8)
n.lathe("frame2", (0, 0.6, -11.72), ALONG_Y, [(0, 0.075), (0.05, 0.07), (0.06, 0.0)], 18)
n.lathe("dark", (0, 0.68, -11.72), th.unit((0, 0.25, 1)), [(-0.05, 0), (-0.05, 0.06), (0.04, 0.065), (0.04, 0.055), (0.035, 0)], 20)    # standby compass
n.lathe("amber", (0, 0.691, -11.676), th.unit((0, 0.25, 1)), [(0, 0.012), (0.003, 0)], 12)
# centre pedestal, side consoles
for lo, hi in (((-0.17, DECK, -11.15), (0.17, 0.02, -9.85)), ((-1.62, DECK, -11.1), (-1.2, 0.06, -9.7)), ((1.2, DECK, -11.1), (1.62, 0.06, -9.7))):
    n.box("liner2", lo, hi, 0.03)
    n.box("frame2", (lo[0] + 0.02, hi[1], lo[2] + 0.03), (hi[0] - 0.02, hi[1] + 0.012, hi[2] - 0.03), 0.004)
    s.solid("Console", lo, hi)
for k in range(3):
    th.switches(n, (-0.115, 0.034, -10.72 + 0.32 * k), ALONG_X, (0, 0, -1), 6, 4, 0.045, 0.05, k)
    for sx in (-1, 1):
        th.switches(n, (sx * 1.41 - 0.12, 0.074, -10.62 + 0.36 * k), ALONG_X, (0, 0, -1), 6, 4, 0.05, 0.055, k + 3)
for k, m in enumerate(("ochre2", "bone2", "red")):
    n.beam("steel", (-0.08 + 0.08 * k, 0.03, -11.03), (-0.08 + 0.08 * k, 0.14, -11.0 + 0.02 * k), 0.012, 0.02)
    n.box(m, (-0.108 + 0.08 * k, 0.13, -11.03 + 0.02 * k), (-0.052 + 0.08 * k, 0.17, -10.98 + 0.02 * k), 0.008)
# overhead panel aft of the windscreen, grab handles, frames, sill trims
n.box("frame2", (-0.62, 1.70, -11.05), (0.62, 1.84, -10.72), 0.03)
for k in range(2):
    th.switches(n, (-0.5 + 0.56 * k, 1.699, -10.95), ALONG_X, (0, 0, 1), 10, 3, 0.048, 0.06, k)      # faces down
for sx in (-1, 1):
    n.tube("hazard", [(sx * 1.36, 1.72, -10.9), (sx * 1.30, 1.62, -10.9), (sx * 1.30, 1.62, -10.5), (sx * 1.36, 1.72, -10.5)], 0.014, 8)
    n.box("strip", (sx * 0.95, 1.785, -10.6), (sx * 1.15, 1.80, -9.3), 0)
    n.box("frame2", (sx * 0.92, 1.795, -10.65), (sx * 1.18, 1.83, -9.25), 0.01)
    n.box("liner2", (sx * 1.66, -0.45, -9.75), (sx * 1.6, 1.2, -9.12), 0.02)
n.box("liner2", (-1.05, -0.5, -9.13), (-0.62, 1.3, -9.1), 0.01)
th.emblem(n, (-0.88, 0.95, -9.135), (-1, 0, 0), ALONG_Y, 0.34, "hazard")
s.panel("AvionicsPanel", (1.08, 0.75, -9.13), PI, "Avionics access", ["sensors", "capacitor", "hardpoint_chin", "weapon_chin"])

# ---- crew cabin
th.wall_dress(n, 1.9, -1, -8.9, -3.7, skip=((WZ0 - 0.1, WZ1 + 0.1, 0.36, 1.45),))
th.wall_dress(n, -1.9, 1, -8.9, PC - 0.6)
th.wall_dress(n, -1.9, 1, PC + 0.6, -3.7)
for z, sides in ((-7.05, (1,)), (-5.12, (-1, 1))):
    th.rib(n, 1.9, z, sides=sides)
for z in (-8.0, -6.0, -4.3):       # ceiling lamps and air ducts
    n.box("frame2", (-0.32, CEIL - 0.05, z - 0.16), (0.32, CEIL, z + 0.16), 0.015)
    n.box("strip", (-0.27, CEIL - 0.056, z - 0.11), (0.27, CEIL - 0.049, z + 0.11), 0)
for sx in (-1, 1):
    n.box("liner2", (sx * 0.62, CEIL - 0.1, -8.85), (sx * 0.98, CEIL, -3.75), 0.03)
    for k in range(9):
        n.box("black", (sx * 0.68, CEIL - 0.102, -8.6 + 0.56 * k), (sx * 0.92, CEIL - 0.0995, -8.42 + 0.56 * k), 0)
# window frame inside
for lo, hi in (((WY0 - 0.08, WZ0 - 0.08), (WY0, WZ1 + 0.08)), ((WY1, WZ0 - 0.08), (WY1 + 0.08, WZ1 + 0.08)), ((WY0, WZ0 - 0.08), (WY1, WZ0)), ((WY0, WZ1), (WY1, WZ1 + 0.08))):
    n.box("frame", (1.86, lo[0], lo[1]), (1.99, hi[0], hi[1]), 0.012)
# bunks (port, forward)
BZ0, BZ1 = -8.86, -6.92
for y, tag in ((-0.12, "Low"), (0.86, "High")):
    n.box("frame2", (-1.9, y - 0.09, BZ0), (-1.08, y, BZ1), 0.015)
    n.box("fabric", (-1.87, y, BZ0 + 0.06), (-1.13, y + 0.13, BZ1 - 0.06), 0.05)
    n.box("bone2", (-1.80, y + 0.12, BZ0 + 0.1), (-1.25, y + 0.21, BZ0 + 0.46), 0.04)                    # pillow
    n.box("leather", (-1.86, y + 0.125, BZ1 - 0.95), (-1.115, y + 0.165, BZ1 - 0.07), 0.02)               # folded blanket
    n.box("ochre2", (-1.10, y - 0.02, BZ0 + 0.5), (-1.07, y + 0.22, BZ1 - 0.5), 0.012)                    # lee board
    n.box("frame2", (-1.89, y + 0.5, BZ0 + 0.1), (-1.79, y + 0.56, BZ0 + 0.45), 0.01)
    n.box("lamp", (-1.85, y + 0.492, BZ0 + 0.14), (-1.81, y + 0.5, BZ0 + 0.4), 0)
    th.switches(n, (-1.868, y + 0.4, BZ0 + 0.75), (0, 0, -1), ALONG_Y, 4, 2, 0.04, 0.045, 1)
    s.solid(f"Bunk{tag}", (-1.9, y - 0.09, BZ0), (-1.08, y + 0.13, BZ1))
for z in (BZ0, BZ1 - 0.05):
    n.box("liner2", (-1.9, DECK, z), (-1.06, 1.76, z + 0.05), 0.012)
    s.solid("BunkEnd", (-1.9, DECK, z), (-1.06, 1.76, z + 0.05))
for k in range(5):
    n.tube("steel", [(-1.06, -0.25 + 0.27 * k, BZ1 - 0.34), (-1.02, -0.25 + 0.27 * k, BZ1 - 0.34), (-1.02, -0.25 + 0.27 * k, BZ1 - 0.1), (-1.06, -0.25 + 0.27 * k, BZ1 - 0.1)], 0.012, 7)
th.cabinet(n, s, "BunkDrawers", (-1.9, DECK, BZ0 + 0.05), (-1.12, -0.22, BZ1 - 0.05), "x+", 3)
# galley (starboard, forward)
GZ0, GZ1 = -8.86, -7.2
th.cabinet(n, s, "Galley", (1.32, DECK, GZ0), (1.9, 0.36, GZ1), "x-", 3)
n.box("steel", (1.28, 0.36, GZ0), (1.9, 0.40, GZ1), 0.012)
n.box("dark", (1.42, 0.385, GZ0 + 0.15), (1.78, 0.403, GZ0 + 0.6), 0.004)                   # sink
n.tube("steel", [(1.82, 0.4, GZ0 + 0.38), (1.82, 0.66, GZ0 + 0.38), (1.68, 0.70, GZ0 + 0.38), (1.62, 0.62, GZ0 + 0.38)], 0.013, 8)
n.box("frame2", (1.5, 0.40, GZ1 - 0.62), (1.86, 0.70, GZ1 - 0.12), 0.02)                    # oven
n.box("black", (1.49, 0.44, GZ1 - 0.56), (1.5, 0.66, GZ1 - 0.28), 0.002)
th.switches(n, (1.498, 0.46, GZ1 - 0.22), (0, 0, 1), ALONG_Y, 2, 4, 0.035, 0.045, 2)
for k in range(3):
    n.lathe("bone2" if k else "ochre2", (1.6 + 0.02 * k, 0.40, GZ0 + 0.72 + 0.1 * k), ALONG_Y, [(0, 0.034), (0.09, 0.038), (0.09, 0.033), (0.01, 0.03), (0.01, 0)], 14)
th.cabinet(n, s, "GalleyTop", (1.55, 0.95, GZ0), (1.9, 1.52, GZ1), "x-", 3)
n.box("strip", (1.6, 0.94, GZ0 + 0.1), (1.66, 0.95, GZ1 - 0.1), 0)
# mess table under the window, two benches
TZ = (WZ0 + WZ1) / 2
n.box("steel", (1.02, 0.18, TZ - 0.42), (1.86, 0.215, TZ + 0.42), 0.012)
n.box("liner2", (1.05, 0.212, TZ - 0.39), (1.84, 0.222, TZ + 0.39), 0.004)
n.beam("frame", (1.4, DECK, TZ), (1.4, 0.18, TZ), 0.1, 0.1)
n.box("frame2", (1.2, DECK, TZ - 0.16), (1.6, DECK + 0.03, TZ + 0.16), 0.01)
n.lathe("ochre2", (1.25, 0.222, TZ + 0.2), ALONG_Y, [(0, 0.034), (0.09, 0.038), (0.09, 0.033), (0.01, 0.03), (0.01, 0)], 14)
n.box("dark", (1.45, 0.222, TZ - 0.28), (1.62, 0.232, TZ - 0.04), 0.004)
n.box("screen", (1.46, 0.232, TZ - 0.27), (1.61, 0.2325, TZ - 0.05), 0)
s.solid("Table", (1.02, 0.14, TZ - 0.42), (1.86, 0.22, TZ + 0.42))
for z0, z1 in ((TZ - 0.95, TZ - 0.52), (TZ + 0.52, TZ + 0.95)):
    n.box("liner2", (1.1, DECK, z0 + 0.04), (1.88, -0.14, z1 - 0.04), 0.015)
    n.box("leather", (1.05, -0.14, z0), (1.88, -0.03, z1), 0.04)
    s.solid("Bench", (1.05, DECK, z0), (1.88, -0.04, z1))
# lockers (starboard, aft), shield access on the bulkhead
th.cabinet(n, s, "Lockers", (1.4, DECK, -4.93), (1.9, 1.5, -4.02), "x-", 2, "ochre2")
s.text("SUIT 1", (1.374, 1.05, -4.7), (-1, 0, 0), 0.06)
s.text("SUIT 2", (1.374, 1.05, -4.24), (-1, 0, 0), 0.06)
s.panel("ShieldPanel", (1.05, 0.7, -3.73), PI, "Shield access", ["shield"])
# wash cell (port, aft)
n.box("liner", (-1.9, DECK, -5.02), (-1.02, 1.78, -3.72), 0.03)
n.box("liner2", (-1.03, DECK + 0.04, -4.86), (-1.0, 1.5, -4.2), 0.02)
n.tube("steel", [(-1.0, 0.45, -4.3), (-0.95, 0.45, -4.3), (-0.95, 0.65, -4.3), (-1.0, 0.65, -4.3)], 0.01, 7)
for k in range(5):
    n.box("black", (-1.001, -0.36 + 0.035 * k, -4.7), (-0.9985, -0.345 + 0.035 * k, -4.36), 0)
s.text("WASH", (-0.997, 1.2, -4.53), (1, 0, 0), 0.075)
s.solid("WashCell", (-1.9, DECK, -5.02), (-1.02, 1.78, -3.72))
th.emblem(n, (-1.46, 0.95, -5.025), (-1, 0, 0), ALONG_Y, 0.42, "hazard")
n.box("red", (-1.015, 0.55, -4.12), (-0.985, 0.95, -3.82), 0.012)                             # first aid
for a, b in ((0.03, 0.1), (0.1, 0.03)):
    n.box("white", (-0.986, 0.75 - a, -3.97 - b), (-0.983, 0.75 + a, -3.97 + b), 0)

# ---- airlock (inner door frame, benches, suit hooks, warning stripes)
for f, X in ((1, -1.9), (-1, -2.1)):
    for z in (PC - 0.45, PC + 0.45):
        o = -1 if z < PC else 1
        n.box("frame", (X, DECK, z), (X + f * 0.05, 1.63, z + o * 0.13), 0.012)
    n.box("frame", (X, 1.5, PC - 0.45), (X + f * 0.05, 1.63, PC + 0.45), 0.012)
    n.stripes((X + f * 0.05, 1.52, PC + f * 0.45), (0, 0, -f), ALONG_Y, 0.9, 0.05, 8, 0.003)
s.text("AIRLOCK", (-1.893, 1.72, PC), (1, 0, 0), 0.075)
for z, f in ((-6.9, 1), (-4.9, -1)):
    for k in range(2):
        n.box("liner2", (-3.45 + 0.67 * k, 0.5, z), (-2.83 + 0.67 * k, 1.45, z + f * 0.03), 0.015)
    n.box("frame2", (-3.5, DECK, z), (-2.1, DECK + 0.12, z + f * 0.035), 0.01)
    n.tube("hazard", [(-3.4, 0.4, z + f * 0.01), (-3.4, 0.4, z + f * 0.07), (-2.2, 0.4, z + f * 0.07), (-2.2, 0.4, z + f * 0.01)], 0.016, 8)
n.box("frame2", (-3.42, -0.12, -5.22), (-2.2, -0.05, -4.9), 0.015)
s.solid("LockBench", (-3.42, -0.12, -5.22), (-2.2, -0.05, -4.9))
for k in range(4):
    n.tube("steel", [(-3.25 + 0.3 * k, 1.5, -4.92), (-3.25 + 0.3 * k, 1.47, -5.0), (-3.25 + 0.3 * k, 1.53, -5.03)], 0.01, 7)
n.box("frame2", (-3.0, CEIL - 0.05, PC - 0.2), (-2.6, CEIL, PC + 0.2), 0.015)
n.box("strip", (-2.95, CEIL - 0.056, PC - 0.15), (-2.65, CEIL - 0.049, PC + 0.15), 0)
for z in (-6.75, -5.05):
    n.lathe("redlamp", (-3.3, CEIL, z), (0, -1, 0), [(0, 0.05), (0.05, 0.045), (0.07, 0)], 14)
n.stripes((-3.42, DECK + 0.002, PC + 0.55), (0, 0, -1), (1, 0, 0), 1.1, 0.12, 9, 0.002)

# ---- spine walk
for z in (-2.45, -1.05, 0.35, 1.75, 3.15, 4.55):
    th.rib(n, 0.75, z, d=0.06, w=0.1)
for sx in (-1, 1):
    for z0, z1 in ((-3.45, -2.5), (-2.4, -1.1), (-1.0, 0.3), (0.4, 1.7), (1.8, 3.1), (3.2, 4.5), (4.6, 5.25)):
        th.wall_dress(n, sx * 0.75, -sx, z0, z1, pitch=1.3, rail=False)
    for k, z in enumerate((-1.75, 1.05, 3.85)):              # hatches into the ore bins
        X = sx * 0.72
        n.box("frame", (X, -0.02, z - 0.36), (X - sx * 0.03, 1.12, z + 0.36), 0.03)
        n.box("ochre2", (X - sx * 0.02, 0.05, z - 0.29), (X - sx * 0.055, 1.05, z + 0.29), 0.03)
        n.lathe("steel", (X - sx * 0.055, 0.55, z), (-sx, 0, 0), [(0, 0.05), (0.03, 0.045), (0.03, 0)], 16)
        n.torus("steel", (X - sx * 0.085, 0.55, z), ALONG_X, 0.13, 0.013, 24, 7)
        for a in (0, 1, 2):
            c, d = math.cos(a * 2.094), math.sin(a * 2.094)
            n.rod("steel", (X - sx * 0.07, 0.55, z), (X - sx * 0.085, 0.55 + 0.13 * d, z + 0.13 * c), 0.008, 6)
        for y in (0.15, 0.95):
            for q in (-0.31, 0.31):
                n.box("steel", (X - sx * 0.02, y - 0.05, z + q - 0.03), (X - sx * 0.07, y + 0.05, z + q + 0.03), 0.008)
        s.text(f"BIN {2 * k + (1 if sx < 0 else 2)}", (X - sx * 0.058, 0.86, z), (-sx, 0, 0), 0.11, (0.05, 0.05, 0.05))
        for i in range(6):
            n.box("amber" if i < 4 + k % 2 else "frame2", (X - sx * 0.03, 1.2, z - 0.2 + 0.07 * i), (X - sx * 0.045, 1.23, z - 0.15 + 0.07 * i), 0.002)
n.box("grating", (-0.36, DECK, -3.4), (0.36, DECK + 0.008, 5.25), 0)
for z in (-3.0, -0.35, 2.45, 5.0):
    n.box("frame2", (-0.2, CEIL - 0.05, z - 0.14), (0.2, CEIL, z + 0.14), 0.012)
    n.box("strip", (-0.16, CEIL - 0.056, z - 0.1), (0.16, CEIL - 0.049, z + 0.1), 0)
s.panel("SpinePanel", (0.69, 0.72, 2.45), -Y90, "Bin and thruster access", ["cargo", "rcs"])

# ---- engineering
th.wall_dress(n, 1.75, -1, 5.55, 9.35)
th.wall_dress(n, -1.75, 1, 5.55, 9.35)
for z in (7.42,):
    th.rib(n, 1.75, z)
for z in (6.5, 8.4):
    n.box("frame2", (-0.32, CEIL - 0.05, z - 0.16), (0.32, CEIL, z + 0.16), 0.015)
    n.box("strip", (-0.27, CEIL - 0.056, z - 0.11), (0.27, CEIL - 0.049, z + 0.11), 0)
# reactor face: bolted flange, sight glass, feed pipes
R = (0, 0.55, 9.4)
n.lathe("frame2", R, (0, 0, -1), [(0, 0.78), (0.05, 0.78), (0.07, 0.74), (0.07, 0.6), (0.16, 0.52), (0.16, 0.3)], 40)
n.lathe("bell", R, (0, 0, -1), [(0.16, 0.3), (0.2, 0.29), (0.2, 0.2), (0.14, 0.18)], 32)
n.lathe("plasma", R, (0, 0, -1), [(0.13, 0.18), (0.13, 0)], 28)
n.lathe("glass", R, (0, 0, -1), [(0.19, 0.2), (0.19, 0)], 28)
n.bolts("steel", [(0.68 * math.cos(a), 0.55 + 0.68 * math.sin(a), 9.33) for a in (2 * math.pi * k / 20 for k in range(20))], (0, 0, -1), 0.026, 0.025)
for k in range(6):
    a = 2 * math.pi * (k + 0.5) / 6
    n.torus("copper", (0.42 * math.cos(a), 0.55 + 0.42 * math.sin(a), 9.27), (0, 0, 1), 0.055, 0.014, 16, 6)
for sx in (-1, 1):
    n.tube("copper", [(sx * 0.6, 0.95, 9.36), (sx * 0.6, 0.95, 9.2), (sx * 0.6, 1.5, 9.2), (sx * 0.6, 1.8, 9.2)], 0.04, 10)
    n.tube("steel", [(sx * 0.62, 0.15, 9.36), (sx * 0.62, 0.15, 9.22), (sx * 0.62, -0.5, 9.22)], 0.045, 10)
    n.torus("ochre2", (sx * 0.6, 1.3, 9.2), ALONG_Y, 0.075, 0.012, 18, 6)
n.stripes((0.8, DECK + 0.003, 8.95), (-1, 0, 0), (0, 0, 1), 1.6, 0.1, 12, 0.002)
s.text("REACTOR  FR-5", (0, 1.45, 9.393), (0, 0, -1), 0.08)
s.solid("ReactorFace", (-0.78, DECK, 9.24), (0.78, 1.33, 9.4))
# starboard: power cabinets with breakers and screens; life support
th.cabinet(n, s, "PowerCabinet", (1.22, DECK, 5.7), (1.75, 1.5, 7.2), "x-", 2, handle=False)
for k, z in enumerate((6.075, 6.825)):
    n.box("frame", (1.2, 0.62, z - 0.25), (1.18, 1.1, z + 0.25), 0.008)
    th.switches(n, (1.196, -0.3, z - 0.2), (0, 0, 1), ALONG_Y, 9, 5, 0.05, 0.14, k)
s.mfd("MfdEngPower", (1.165, 0.86, 6.075), (0, -Y90, 0), 4)
s.mfd("MfdEngDamage", (1.165, 0.86, 6.825), (0, -Y90, 0), 2)
n.box("liner2", (1.3, DECK, 7.65), (1.75, 0.35, 9.2), 0.03)
for z in (7.95, 8.42, 8.89):
    n.tank("bone2", (1.52, 0.35, z), (1.52, 1.35, z), 0.19, 20)
    n.lathe("ochre2", (1.52, 0.8, z), ALONG_Y, [(0, 0.19), (0, 0.197), (0.06, 0.197), (0.06, 0.19)], 20)
    n.tube("steel", [(1.52, 1.33, z), (1.52, 1.46, z), (1.68, 1.5, z)], 0.018, 8)
n.tube("copper", [(1.33, 0.45, 7.7), (1.33, 0.45, 9.15)], 0.025, 8)
th.switches(n, (1.298, -0.1, 8.2), (0, 0, 1), ALONG_Y, 7, 3, 0.06, 0.07, 1)
s.text("LIFE SUPPORT", (1.297, 0.2, 8.42), (-1, 0, 0), 0.07)
s.solid("LifeSupport", (1.3, DECK, 7.65), (1.75, 1.35, 9.2))
# port: workbench with vice and tool board; heat exchangers
th.cabinet(n, s, "Workbench", (-1.75, DECK, 5.7), (-1.15, 0.36, 7.0), "x+", 3, "ochre2")
n.box("steel", (-1.75, 0.36, 5.68), (-1.12, 0.41, 7.02), 0.012)
n.box("frame2", (-1.36, 0.41, 5.86), (-1.2, 0.53, 6.0), 0.015); n.box("frame2", (-1.36, 0.41, 6.05), (-1.2, 0.53, 6.12), 0.015)
n.rod("steel", (-1.28, 0.46, 5.8), (-1.28, 0.46, 6.25), 0.014, 8)
n.box("dark", (-1.72, 0.55, 5.75), (-1.70, 1.35, 6.95), 0.006)
for k in range(8):
    z, h = 5.86 + 0.14 * k, 0.18 + 0.05 * (k * 3 % 4)
    n.box("steel" if k % 2 else "ochre2", (-1.70, 1.2 - h, z - 0.014), (-1.68, 1.22, z + 0.014), 0.004)
    n.box("steel", (-1.70, 1.2 - h - 0.05, z - 0.03), (-1.685, 1.2 - h, z + 0.03), 0.006)
n.box("hazard", (-1.6, 0.41, 6.5), (-1.3, 0.58, 6.88), 0.02); n.tube("steel", [(-1.45, 0.58, 6.58), (-1.45, 0.64, 6.6), (-1.45, 0.64, 6.78), (-1.45, 0.58, 6.8)], 0.01, 7)
s.panel("ThermalPanel", (-1.69, 0.85, 7.72), Y90, "Radiator and life support access", ["radiator_port_fwd", "radiator_port_aft", "radiator_starboard_fwd", "radiator_starboard_aft", "life_support"])
for z in (8.3, 8.85):
    n.drum("foil", (-1.48, DECK + 0.08, z), (-1.48, 1.2, z), 0.21, 24)
    for y in (DECK + 0.05, 0.35, 1.15):
        n.lathe("frame2", (-1.48, y, z), ALONG_Y, [(0, 0.2), (0, 0.235), (0.06, 0.235), (0.06, 0.2)], 24)
    n.tube("copper", [(-1.48, 1.2, z), (-1.48, 1.42, z), (-1.3, 1.52, z), (-1.3, 1.8, z)], 0.035, 10)
s.solid("Exchangers", (-1.75, DECK, 8.05), (-1.24, 1.25, 9.1))
s.panel("EnginePanel", (0.98, 0.75, 9.37), PI, "Drive and reactor access", ["reactor", "main_engine_port", "main_engine_starboard", "long_range_drive", "decoy_port", "decoy_starboard"])
th.emblem(n, (-1.2, 1.35, 9.39), (-1, 0, 0), ALONG_Y, 0.3, "hazard")

# ================================================================================================ scripted nodes
s.seat("PilotSeat", (-0.72, 0.25, SEAT_Z), 0, exit=(0.45, -0.75, 0.85))
s.seat("CoPilotSeat", (0.72, 0.25, SEAT_Z), 1, "Sit in the second seat", exit=(-0.45, -0.75, 0.85))
TILT = (-math.atan2(0.792, 0.61), 0, 0)
for k, (name, page) in enumerate((("MfdRadar", 1), ("MfdSystems", 0), ("MfdNav", 3), ("MfdDamage", 2), ("MfdPower", 4))):
    s.mfd(name, on_dash(-0.98 + 0.49 * k, 0.31, 0.045), TILT, page, (0.40, 0.31))
s.node("Airlock", "airlock", (-3.48, 0.6, PC), {"OuterOffset": vec((-5.1, 0.4, PC)), "InnerStandPoint": vec((-2.8, DECK, PC)), "AirlockId": '"port_airlock"',
                                               "Prompt": '"Open the outer hatch"', "OpeningCenter": vec((-3.875, 0.65, PC)), "OpeningNormal": "Vector3(-1, 0, 0)", "OpeningSize": "Vector2(1.1, 2)"})
s.node("AirlockPanel", "airlock_panel", (-2.5, 0.85, -6.84), {"AirlockId": '"port_airlock"'})
s.node("AirlockPanelInside", "airlock_panel", (-1.84, 0.85, -6.62), {"AirlockId": '"port_airlock"'}, (0, Y90, 0))
s.door("CockpitDoor", (0, 0.48, -9.0), "cockpit_door")
s.door("AirlockInnerDoor", (-2.0, 0.48, PC), "airlock_inner", yaw=Y90)
s.door("SpineDoor", (0, 0.48, -3.6), "spine_door")
s.door("EngineeringDoor", (0, 0.48, 5.4), "engineering_door")
s.node("CargoAccess", "cargo", (0.6, 0.55, 1.05), {})
s.node("CargoAccessPort", "cargo", (-0.6, 0.55, 1.05), {})
s.cabin_systems((-0.82, 0.35, -8.82))
for name, pos, rng, e in (("CockpitLight", (0, 1.5, -9.9), 3.8, 0.8), ("CabinLight", (0, 1.45, -7.6), 5.0, 1.3), ("CabinLightAft", (0.2, 1.45, -4.9), 4.5, 1.1), ("LockLight", (-2.8, 1.45, PC), 3.0, 1.0),
                          ("SpineLight", (0, 1.4, -1.7), 4.0, 0.9), ("SpineLightAft", (0, 1.4, 3.5), 4.0, 0.9), ("EngineeringLight", (0, 1.45, 7.3), 5.0, 1.3)):
    s.cabin_light(name, pos, rng, e)
s.probe("ProbeCockpit", (-1.9, -0.7, -12.9), (1.9, 1.95, -9.0))
s.probe("ProbeCabin", (-2.0, -0.6, -9.0), (2.0, 1.86, -3.6))
s.probe("ProbeSpine", (-0.8, -0.6, -3.6), (0.8, 1.86, 5.4))
s.probe("ProbeEngineering", (-1.8, -0.6, 5.4), (1.8, 1.86, 9.45))
# what the ship hits things with
for name, lo, hi in (("Cab", (-2.0, -1.5, -12.2), (2.0, 2.05, -9.0)), ("Nose", (-1.3, -1.3, -13.2), (1.3, 0.5, -12.2)), ("Cabin", (-2.5, -1.55, -9.2), (2.5, 2.3, -3.4)),
                     ("LockPod", (-3.86, -0.9, -7.22), (-2.4, 2.06, -4.22)), ("Frame", (-4.65, -1.66, -3.4), (4.65, 3.2, 5.4)), ("Stern", (-4.65, -1.66, 5.4), (4.65, 3.2, 10.6)),
                     ("Emitter", (-1.8, -1.0, 10.6), (1.8, 1.8, 12.3)), ("NozzlePort", (-4.35, -0.45, 10.6), (-2.3, 1.65, 13.0)), ("NozzleStbd", (2.3, -0.45, 10.6), (4.35, 1.65, 13.0))):
    s.hull_shape(name, lo, hi)
for sx, name in ((-1, "SailPort"), (1, "SailStbd")):
    s.hull_shape(name, (sx * 3.4 - 1.7, 3.2, 4.3), (sx * 3.4 + 1.7, 7.0, 11.1))

if __name__ == "__main__":
    s.write({"ext_": x, "int_": n}, (0, DECK, -6.3))
