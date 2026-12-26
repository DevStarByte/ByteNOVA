#!/usr/bin/env python3
"""Generates Scenes/Ships/Squall.tscn: Skerrow's Squall SR-1, a single-seat racer (data: Data/Ships/squall_sr1.json).

The Courant (skerrow_courant.py) carries the same nose, cockpit and tail: mount() puts them on another hull.
Run from the repo root: python3 Tools/skerrow_squall.py, then import (godot-mono --headless --path . --import).
Ship frame: +X starboard, +Y up, -Z forward. Deck top at y = -0.95; the pad is at y = -1.66, so nothing hangs lower.
"""
import json
import math

from skerrow import (Hull, both_sides, I, S, Ship, blade, box, cyl, flipped, foil, grown, lathe, mirrored, nacelle, pads, quad_rcs, region, ring, seat, side,
                     outlined, smooth, solid, split, switches, tube)

DATA = "Data/Ships/squall_sr1.json"
DECK, CEIL, WALL = -0.95, 1.05, 0.95
HATCH_Z, HATCH_HALF = 0.72, 0.45                  # port hatch, 0.9 x 1.9 m
ENGINE = (3.35, 0.0, 1.8)
ship = Ship("Squall", "squall")
hull = Hull([(6.6, 0.15, 0.20, 0.36, -0.06, 2.0), (6.2, 0.15, 0.48, 0.62, -0.33, 2.2), (5.2, 0.10, 0.78, 0.92, -0.72, 2.6), (3.6, 0.05, 1.16, 1.22, -1.10, 3.2),
             (1.9, 0.0, 1.40, 1.44, -1.36, 3.9), (-0.5, 0.0, 1.42, 1.46, -1.38, 4.0), (-2.6, -0.05, 1.41, 1.45, -1.37, 3.9), (-3.5, -0.10, 1.36, 1.30, -1.33, 3.5),
             (-4.4, -0.15, 1.24, 0.88, -1.27, 3.1), (-5.0, -0.20, 1.08, 0.47, -1.17, 2.7), (-5.6, -0.26, 0.88, 0.08, -1.04, 2.5), (-6.4, -0.36, 0.58, -0.16, -0.85, 2.3),
             (-7.1, -0.45, 0.32, -0.33, -0.66, 2.1), (-7.6, -0.50, 0.05, -0.46, -0.54, 2.0)], rings=80, segments=64)
GLASS_FWD, GLASS_AFT = -5.65, -2.7


def sill(z):
    return 0.10 + (z - GLASS_FWD) * 0.10


SILL = (0, -1, 0.10, -(0.10 - GLASS_FWD * 0.10))  # y above the sill line, as a split plane


class _Moved:
    """A ship or hull seen from the Squall's frame, dz along the other ship's length."""

    def __init__(self, target, dz):
        self.target, self.dz = target, dz

    def _at(self, p):
        return (p[0], p[1], p[2] + self.dz)

    def add(self, group, material, faces, both=False):
        self.target.add(group, material, [[(self._at(p), n) for p, n in f] for f in smooth(faces)], both)

    def span(self, parent, name, lo, hi, material="liner"):
        self.target.span(parent, name, self._at(lo), self._at(hi), material)

    def script(self, name, script, pos, *args, **kw):
        self.target.script(name, script, self._at(pos), *args, **kw)

    def light(self, name, pos, *args, **kw):
        self.target.light(name, self._at(pos), *args, **kw)

    def x(self, y, z):
        return self.target.x(y, z + self.dz)

    def top(self, z):
        return self.target.top(z + self.dz)

    def section(self, z):
        return [(x, y, w - self.dz) for x, y, w in self.target.section(z + self.dz)]

    @property
    def faces(self):
        return [[((p[0], p[1], p[2] - self.dz), n) for p, n in f] for f in self.target.faces]


def mount(other_ship, other_hull, dz):
    """From here on the parts below are built onto another ship, dz further aft."""
    global ship, hull
    ship, hull = _Moved(other_ship, dz), _Moved(other_hull, dz)


def ext(material, faces, both=False):
    ship.add("ext", material, faces, both)


def inn(material, faces, both=False):
    ship.add("int", material, faces, both)


# --- exterior -------------------------------------------------------------------------------------------------------

def canopy_cut(skin):
    """Glass cut from the hull's own surface, with bows and a sill rail a little proud of it; returns the rest of the skin."""
    canopy, skin = split(skin, [SILL, (0, 0, -1, -GLASS_FWD), (0, 0, 1, GLASS_AFT)])
    bows = []
    for z, lean, w in ((-2.76, 0.0, 0.06), (-3.42, 0.25, 0.035)):
        bow, canopy = split(canopy, [(0, -lean, -1, -(z - w)), (0, lean, 1, z + w)])
        bows += bow
    rail, canopy = split(canopy, [(0, 1, -0.10, 0.10 - GLASS_FWD * 0.10 + 0.045)])
    ext("graphite", grown(bows + rail, 0.014))
    ext("dark", flipped(grown(bows + rail, -0.012)))
    ext("glass", canopy), ext("glass_in", flipped(grown(canopy, -0.02)))
    return skin


def fuselage():
    opening = region(-9, 0, DECK, DECK + 1.9, HATCH_Z - HATCH_HALF, HATCH_Z + HATCH_HALF)
    frame, skin = split(hull.faces, region(-9, 0, DECK - 0.09, DECK + 1.99, HATCH_Z - HATCH_HALF - 0.09, HATCH_Z + HATCH_HALF + 0.09))
    _, frame = split(frame, opening)
    ext("citron", frame)

    skin = canopy_cut(skin)

    # Panel gaps, then livery, all as cuts through the same surface
    for z in (-5.15, -1.05, 1.92, 4.36):
        gap, skin = split(skin, region(z0=z, z1=z + 0.014))
        ext("dark", gap)
    tub, skin = split(skin, region(y1=-0.80, z0=-5.6, z1=5.2))
    gap, tub = split(tub, region(y0=-0.815))
    ext("dark", gap), ext("graphite", tub)
    nose, skin = split(skin, [(0, 0.55, 1, -5.42)])
    line, skin = split(skin, [(0, 0.55, 1, -5.30)])
    ext("white", nose), ext("citron", line)
    tail, skin = split(skin, region(z0=5.55))
    line, skin = split(skin, region(z0=5.47))
    ext("graphite", tail), ext("citron", line)
    # A white blade along each flank, rising forward, edged in citron
    for lo, hi, material in ((-0.62, -0.30, "white"), (-0.30, -0.255, "citron")):
        band, skin = split(skin, [(0, -1, -0.10, -lo), (0, 1, 0.10, hi), (0, 0.8, 1, 1.75), (0, -1, -1, 5.2)])
        ext(material, band)
    # Spine: dark walkway strip with a citron edge, and heat louvres over the reactor
    spine, skin = split(skin, region(-0.36, 0.36, 0.5, 9, -2.66, 4.0))
    edge, spine_in = split(spine, region(-0.33, 0.33))
    ext("citron", spine_in), ext("graphite", edge)
    for i in range(9):
        for s in (-1, 1):
            z = 2.25 + i * 0.17
            slot, skin = split(skin, [(-s, 0, 0, -0.50), (s, 0, 0, 0.95), (0, -1, 0, -0.4), (0, 0, -1, -z), (0, 0, 1, z + 0.10)])
            ext("dark", slot)
            lip, _ = split(slot, region(z1=z + 0.045))
            ext("metal", grown(lip, 0.018))
    # Flush access panels with their joints, latches at the corners
    for z0, z1, y0, y1, material in ((1.98, 3.0, -0.78, -0.32, "graphite"), (3.1, 4.3, -0.02, 0.30, "teal"), (-2.55, -1.75, -0.79, -0.50, "graphite"), (-1.6, -0.6, -0.79, -0.50, "graphite")):
        for s in (-1, 1):
            line, plate, skin = outlined(skin, [(0, -1, 0, -y0), (0, 1, 0, y1), (0, 0, -1, -z0), (0, 0, 1, z1), (-s, 0, 0, 0)])
            ext("dark", line), ext(material, plate)
            for z, y in ((z0 + 0.09, y1 - 0.05), (z1 - 0.09, y1 - 0.05), (z0 + 0.09, y0 + 0.05), (z1 - 0.09, y0 + 0.05)):
                ext("metal", box(s * hull.x(y, z), y, z, 0.012, 0.035, 0.07, 0.004))
    ext("teal", skin)


def nose():
    # Magnetometer boom with its collar; the sensor windows sit in the white nose
    ext("metal", tube([(0, -0.5, -7.55), (0, -0.5, -8.05)], 0.018, 10) + ring(0, -0.5, -7.62, 0.075, 0.05, 0.03, 20))
    ext("citron", cyl(0, -0.5, -8.08, 0.028, 0.07, n=12))
    for s in (-1, 1):
        patch, _ = split(hull.faces, [(-s, 0, 0, -0.06), (0, -1, 0, 0.42), (0, 1, 0, -0.24), (0, 0, -1, 7.05), (0, 0, 1, -6.35)])
        ext("trim", grown(patch, 0.004))
        patch, _ = split(hull.faces, [(-s, 0, 0, -0.10), (0, -1, 0, 0.40), (0, 1, 0, -0.27), (0, 0, -1, 7.0), (0, 0, 1, -6.4)])
        ext("dark", grown(patch, 0.009))
    # Canards: short blades, leaning forward like every Skerrow blade
    ext("citron", blade(((0.62, -0.42, -6.0), (0.62, -0.42, -5.35), 0.07), ((1.42, -0.52, -6.45), (1.42, -0.52, -6.15), 0.025), (0, 1, 0), 5, 0.04), True)
    # Gun in a faired trough under the chin
    ext("graphite", solid([side(-3.7, -0.10, 0.10, -1.34, -1.22, 0.03), side(-4.2, -0.20, 0.20, -1.50, -1.15, 0.07), side(-5.3, -0.19, 0.19, -1.47, -1.0, 0.07),
                           side(-5.95, -0.10, 0.10, -1.40, -1.0, 0.04)]))
    ext("metal", cyl(0, -1.32, -6.25, 0.038, 0.95, n=16) + cyl(0, -1.32, -6.70, 0.06, 0.13, n=16))
    ext("dark", cyl(0, -1.32, -6.77, 0.03, 0.006, n=16))
    for i in range(5):
        ext("dark", box(0.198, -1.32, -4.5 - i * 0.13, 0.012, 0.15, 0.05, 0.003), True)
    quad_rcs(ship, hull.x(-0.52, -4.85) + 0.0, -0.52, -4.85)
    for y, m in ((-0.30, "lamp_white"),):
        ext(m, box(hull.x(y, -6.2) - 0.005, y, -6.2, 0.03, 0.035, 0.22, 0.008), True)


def hatch(centre=HATCH_Z, wall=0.0):
    """What shows in the port doorway between the pressure wall and the skin: jambs, with the slot the panel slides into."""
    z0, z1, y1 = centre - HATCH_HALF, centre + HATCH_HALF, DECK + 1.9
    ext("graphite", box(-1.27 - wall, DECK + 0.95, z0 - 0.03, 0.22, 1.94, 0.06, 0.006))
    ext("graphite", box(-1.18 - wall, DECK + 0.95, z1 + 0.03, 0.055, 1.94, 0.06, 0.006) + box(-1.335 - wall, DECK + 0.95, z1 + 0.02, 0.06, 1.90, 0.04, 0.006))
    ext("graphite", box(-1.22 - wall, y1 + 0.03, centre, 0.18, 0.06, 0.98, 0.006))
    rail = [(-hull.x(y, z1 + 0.22) - 0.07, y, z1 + 0.22) for y in (-0.35, 0.0, 0.35, 0.6)]
    ext("citron", tube(rail, 0.017, 10))
    for p in (rail[0], rail[-1]):
        ext("trim", tube([p, (p[0] + 0.09, p[1], p[2])], 0.014, 8))
    ext("lamp_green", box(-hull.x(1.12, centre) - 0.0, 1.12, centre, 0.05, 0.03, 0.4, 0.008))


def wishbone(root, tip, cuff_x, cap_x, middle):
    """One arm from hull to pod: graphite cuffs inside cuff_x and outside cap_x, a citron line at the pod."""
    arm = smooth(blade(root, tip, (0, 1, 0), 8))
    cuff, arm = split(arm, region(x1=cuff_x))
    cap, arm = split(arm, region(x0=cap_x))
    line, arm = split(arm, region(x0=cap_x - 0.07))
    ext("graphite", cuff + cap, True), ext("citron", line, True), ext(middle, arm, True)


def outriggers():
    ex, ey, ez = ENGINE
    nacelle(ship, ex, ey, ez)
    arms = [(((0.75, 0.80, 3.05), (0.75, 0.80, 4.35), 0.17), ((2.78, 0.36, 2.75), (2.78, 0.36, 3.65), 0.13)),
            (((0.75, -0.68, 3.05), (0.75, -0.68, 4.25), 0.15), ((2.78, -0.34, 2.75), (2.78, -0.34, 3.55), 0.12)),
            (((0.45, 0.10, 5.0), (0.45, 0.10, 5.75), 0.14), ((2.62, 0.02, 4.7), (2.62, 0.02, 5.35), 0.11))]
    for k, (root, tip) in enumerate(arms):
        wishbone(root, tip, 1.45 if k < 2 else 1.05, 2.40, "white" if k == 0 else "graphite")
    # Services along the lower arm: propellant, coolant, bus bar, clamped every 30 cm
    for dz, r, m in ((0.0, 0.032, "foil"), (0.09, 0.024, "metal"), (0.16, 0.018, "rubber"), (0.21, 0.018, "copper")):
        ext(m, tube([(0.9, -0.70, 4.32 + dz), (1.25, -0.62, 4.27 + dz), (2.35, -0.39, 3.76 + dz), (2.62, -0.30, 3.75 + dz)], r, 10), True)
    for i in range(4):
        t = 0.1 + i * 0.27
        ext("trim", box(1.25 + 1.1 * t, -0.62 + 0.23 * t, 4.36 - 0.51 * t, 0.045, 0.10, 0.34, 0.012), True)

    pod_blades(ex, ey, ez)


def pod_blades(ex, ey, ez, k=1.0):
    """Radiator blades on a pod at ex, ey whose ogive starts at ez, scaled with it: up and out, down and out, raked forward."""
    for deg, reach, chord in ((52, 2.62, (3.35, 5.55, 2.55, 3.6)), (-42, 1.75, (3.7, 5.35, 3.25, 4.1))):
        a = math.radians(deg)
        d, n = (math.cos(a), math.sin(a), 0), (-math.sin(a), math.cos(a), 0)

        def at(r, z, off=0.0):
            return (ex + k * (d[0] * r + n[0] * off), ey + k * (d[1] * r + n[1] * off), ez + k * (z - 1.8))
        lead0, trail0, lead1, trail1 = (c + 0.0 for c in chord)
        fin = smooth(blade((at(0.82, lead0), at(0.82, trail0), 0.15), (at(reach, lead1), at(reach, trail1), 0.05), n, 10, 0.12))
        base = ex * d[0] + ey * d[1]

        def beyond(r):
            return [(-d[0], -d[1], 0, -(base + k * r))]
        tip, fin = split(fin, beyond(reach - 0.32))
        line, fin = split(fin, beyond(reach - 0.38))
        panel, root = split(fin, beyond(1.12))
        ext("white", tip, True), ext("citron", line, True), ext("radiator", panel, True), ext("graphite", root, True)
        for i in range(9 if deg > 0 else 5):      # heat pipes proud of both faces
            t = (i + 1) / (10 if deg > 0 else 6)
            r0, r1 = 1.16, reach - 0.42
            for s in (-1, 1):
                pts = []
                for r in (r0, (r0 + r1) / 2, r1):
                    q = (r - 0.82) / (reach - 0.82)
                    lead, trail = lead0 + (lead1 - lead0) * q, trail0 + (trail1 - trail0) * q
                    bow = -0.12 * 4 * q * (1 - q)
                    half = (0.15 + (0.05 - 0.15) * q) / 2
                    f = 5 * (0.2969 * math.sqrt(t) - 0.126 * t - 0.3516 * t * t + 0.2843 * t**3 - 0.1036 * t**4) * 2
                    pts.append(at(r, lead + (trail - lead) * t + bow, s * (half * f + 0.004)))
                ext("copper", tube(pts, 0.011, 6), True)
        for s, m in ((1, "lamp_green"), (-1, "lamp_red")):
            if deg > 0:
                p = at(reach + 0.01, lead1 + 0.35)
                ext(m, box(s * p[0], p[1], p[2], 0.05, 0.05, 0.26, 0.015))


def tail():
    quad_rcs(ship, hull.x(0.12, 4.95) + 0.01, 0.12, 4.95)
    fin = smooth(blade(((0, 0.75, 4.05), (0, 0.45, 6.05), 0.17), ((0, 2.28, 3.25), (0, 2.28, 4.35), 0.05), (1, 0, 0), 10, 0.10))
    tip, fin = split(fin, region(y0=1.98))
    line, fin = split(fin, region(y0=1.92))
    ext("white", tip), ext("citron", line), ext("teal", fin)
    ext("lamp_white", box(0, 2.29, 4.1, 0.03, 0.04, 0.2, 0.01))
    # Long-range drive emitter in the tail cone, decoy tubes under it
    ext("trim", ring(0, 0.15, 6.62, 0.33, 0.12, 0.07, 32))
    ext("heat", lathe([(6.50, 0.05), (6.56, 0.22), (6.70, 0.27)], 0, 0.15, 32))
    ext("plume", cyl(0, 0.15, 6.53, 0.13, 0.02, n=24))
    for i in range(8):
        a = math.tau * i / 8
        ext("copper", box(0.30 * math.cos(a), 0.15 + 0.30 * math.sin(a), 6.68, 0.05, 0.05, 0.12, 0.01))
    for i in range(4):
        x = -0.21 + i * 0.14
        ext("trim", cyl(x, -0.42, 5.98, 0.055, 0.34, n=16))
        ext("dark", cyl(x, -0.42, 6.152, 0.043, 0.006, n=16))


def shoes(*zs):
    """Docking shoes: the pad's clamps take the ship by these."""
    for z in zs:
        ext("trim", solid([side(z + 0.55, 0.52, 0.72, -1.42, -1.2, 0.03), side(z + 0.40, 0.50, 0.74, -1.60, -1.2, 0.03), side(z - 0.40, 0.50, 0.74, -1.60, -1.2, 0.03),
                           side(z - 0.55, 0.52, 0.72, -1.42, -1.2, 0.03)]), True)
        ext("citron", box(0.745, -1.53, z, 0.008, 0.06, 0.6, 0.002), True)


def whips():
    ext("metal", tube([(0.62, 1.30, 0.9), (0.62, 1.95, 1.02)], 0.011, 8) + tube([(-0.62, 1.30, 0.6), (-0.62, 1.75, 0.69)], 0.011, 8))
    ext("trim", cyl(0.62, 1.40, 0.92, 0.035, 0.10, "y", 12) + cyl(-0.62, 1.40, 0.62, 0.035, 0.10, "y", 12))


# --- interior -------------------------------------------------------------------------------------------------------

def cockpit_structure():
    ship.span(S, "FloorCockpit", (-0.90, DECK - 0.1, -4.5), (0.90, DECK, -3.9), "deck")
    ship.span(S, "FloorFootwell", (-0.60, DECK - 0.1, -5.15), (0.60, DECK, -4.5), "deck")
    ship.span(S, "CanopyGuardTop", (-1.0, 1.05, -3.9), (1.0, 1.13, -2.75), None)
    ship.span(S, "FootwellFront", (-0.67, DECK, -5.2), (0.67, -0.05, -5.15), "graphite")
    ship.span(I, "Dash", (-0.86, -0.42, -5.10), (0.86, -0.02, -4.78), "graphite")
    ship.span(I, "SeatBase", (-0.33, -0.66, -4.30), (0.33, -0.54, -3.62), None)
    ship.span(I, "SeatBack", (-0.35, -0.62, -3.70), (0.35, 0.44, -3.54), None)
    ship.span(I, "SeatPlinth", (-0.20, DECK, -4.15), (0.20, -0.72, -3.72), "graphite")
    for s in (-1, 1):
        ship.span(S, "CockpitWall", (s * WALL, DECK, -4.0), (s * 1.07, sill(-3.95), -2.75), "graphite")
        ship.span(S, "CockpitWallFwd", (s * 0.88, DECK, -4.55), (s * 0.94, 0.12, -4.0), "graphite")
        ship.span(S, "FootwellStep", (s * 0.62, DECK, -4.55), (s * 0.88, -0.02, -4.5), "graphite")
        ship.span(S, "FootwellWall", (s * 0.62, DECK, -5.2), (s * 0.67, -0.10, -4.55), "graphite")
        ship.span(S, "CanopyGuard", (s * 1.0, sill(-3.95), -4.6), (s * 1.1, 1.05, -2.75), None)     # the glass, for whoever leans on it
        ship.span(I, "SideConsole", (s * 0.62, DECK, -4.40), (s * 0.94, -0.44, -3.62), "graphite")


def structure():
    z0, z1 = HATCH_Z - HATCH_HALF, HATCH_Z + HATCH_HALF
    ship.span(S, "Floor", (-1.05, DECK - 0.1, -3.9), (1.05, DECK, 1.55), "deck")
    ship.span(S, "FloorSill", (-1.32, DECK - 0.06, z0), (-1.05, DECK, z1), "graphite")
    ship.span(S, "Ceiling", (-1.07, CEIL, -2.75), (1.07, CEIL + 0.08, 1.55), "liner")
    ship.span(S, "WallStbd", (WALL, DECK, -2.75), (1.07, CEIL, 1.55), "liner")
    ship.span(S, "WallPort", (-1.07, DECK, -2.75), (-WALL, CEIL, z0), "liner")
    ship.span(S, "WallPortAft", (-1.07, DECK, z1), (-WALL, CEIL, 1.55), "liner")
    ship.span(S, "WallPortHeader", (-1.07, DECK + 1.9, z0), (-WALL, CEIL, z1), "liner")
    for s in (-1, 1):
        ship.span(S, "BulkheadLock", (s * 0.42, DECK, -0.05), (s * 1.07, CEIL, 0.05), "liner")
        ship.span(I, "LightStrip", (s * 0.50, CEIL - 0.02, -2.55), (s * 0.58, CEIL, -0.2), "strip")
        ship.span(I, "LockLightStrip", (s * 0.50, CEIL - 0.02, 0.2), (s * 0.58, CEIL, 1.3), "strip")
    ship.span(S, "BulkheadLockHeader", (-0.42, DECK + 1.9, -0.05), (0.42, CEIL, 0.05), "liner")
    ship.span(S, "BulkheadAft", (-1.07, DECK, 1.45), (1.07, CEIL, 1.55), "liner")
    ship.span(I, "SuitCabinet", (0.52, DECK, -1.30), (WALL, 0.92, -0.42), "graphite")
    ship.span(I, "LifeSupportBench", (-WALL, DECK, -1.55), (-0.58, -0.42, -0.35), "graphite")
    ext_mesh = ship.sub("CylinderMesh", {"material": f'SubResource("{ship.material("red", False)}")', "top_radius": "0.055", "bottom_radius": "0.055", "height": "0.36"})
    ship.nodes.append(f'[node name="Extinguisher" type="MeshInstance3D" parent="Hull/Interior"]\nposition = Vector3(0.86, -0.55, -1.52)\nmesh = SubResource("{ext_mesh}")\n')


def canopy_lining():
    """Closes the gap between the pressure walls and the skin under and behind the glass."""
    zs = [GLASS_FWD + (GLASS_AFT - GLASS_FWD) * i / 60 for i in range(61)]

    def inner(z):       # the cockpit opening, closing to the middle ahead of the panel
        return 0.93 if z > -4.55 else max(0.0, 0.93 * (1 - ((-4.55 - z) / 0.42) ** 2)) if z > -4.97 else 0.0
    shelf = []
    for a, b in zip(zs[1:], zs):
        oa, ob = hull.x(sill(a) + 0.01, a) - 0.004, hull.x(sill(b) + 0.01, b) - 0.004 if sill(b) + 0.01 < hull.top(b) else 0.0
        ya, yb = sill(a) + 0.004, sill(b) + 0.004
        shelf.append(((inner(a), ya, a), (oa, ya, a), (ob, yb, b), (inner(b), yb, b)))
    inn("leather", both_sides(shelf), True)
    lip = [((inner(a), sill(a) + 0.004, a), (inner(b), sill(b) + 0.004, b), (inner(b), sill(b) - 0.20, b), (inner(a), sill(a) - 0.20, a)) for a, b in zip(zs[1:], zs) if a > -5.0]
    inn("graphite", both_sides(lip), True)
    piping = [(inner(z) - 0.004, sill(z) + 0.006, z) for z in zs if z > -4.6]
    inn("citron", tube(piping, 0.007, 6), True)
    # The bulkhead behind the glass: from the skin's outline in to the cabin opening
    outline = [p for p in hull.section(GLASS_AFT) if p[1] >= sill(GLASS_AFT) - 0.02]
    outline.sort(key=lambda p: math.atan2(p[1], p[0]))

    def opening(p):
        k = min(0.93 / max(abs(p[0]), 1e-6), (CEIL - 0.02) / max(p[1], 1e-6))
        return (p[0] * k, p[1] * k, p[2])
    ring_faces = [(q, p, opening(p), opening(q)) for p, q in zip(outline, outline[1:])]
    inn("graphite", ring_faces)
    inn("graphite", [tuple(reversed(f)) for f in ring_faces])


def rib(z, w=0.07, WALL=WALL):
    """A structural hoop round the cabin."""
    path = [(WALL, DECK), (WALL, 0.74), (0.66, CEIL), (-0.66, CEIL), (-WALL, 0.74), (-WALL, DECK)]
    d = 0.06
    deep = [(WALL - d, DECK), (WALL - d, 0.74 - d * 0.45), (0.66 - d * 0.45, CEIL - d), (-0.66 + d * 0.45, CEIL - d), (-WALL + d, 0.74 - d * 0.45), (-WALL + d, DECK)]
    for i in range(5):
        a, b, c, e = path[i], path[i + 1], deep[i + 1], deep[i]
        inn("trim", solid([[(*p, z + w / 2) for p in (a, b, c, e)], [(*p, z - w / 2) for p in (a, b, c, e)]]))
    for y in (-0.7, -0.2, 0.3):
        inn("metal", cyl(WALL - d - 0.002, y, z, 0.011, 0.01, "x", 6), True)


def cabin():
    rows = ((-0.86, -0.30), (-0.28, 0.26), (0.28, 0.72))
    pads(ship, 1, WALL, -2.62, -1.66, rows, 2)
    pads(ship, -1, WALL, -2.62, -2.30, rows, 1)
    pads(ship, -1, WALL, -1.55, -0.12, ((-0.36, 0.14), (0.16, 0.66)), 3)
    pads(ship, 1, WALL, 0.14, 1.36, rows, 3)
    for z in (-2.70, -1.60, -0.10, 0.10, 1.41):
        rib(z)
    # Overhead services between the light strips
    for x, r, m in ((-0.20, 0.03, "rubber"), (-0.13, 0.02, "metal"), (-0.07, 0.022, "citron"), (0.0, 0.034, "foil"), (0.08, 0.024, "rubber"), (0.15, 0.02, "copper"), (0.21, 0.026, "rubber")):
        for a, b in ((-2.66, -0.06), (0.06, 1.44)):
            inn(m, tube([(x, 1.005, a), (x, 1.005, b)], r, 10))
    for z in (-2.35, -1.95, -1.2, -0.8, -0.4, 0.45, 0.9, 1.2):
        inn("trim", box(0, 0.965, z, 0.52, 0.014, 0.045, 0.004) + box(0.255, 1.0, z, 0.014, 0.08, 0.045, 0.004) + box(-0.255, 1.0, z, 0.014, 0.08, 0.045, 0.004))
    # Deck: a dark runner between citron lines
    for a, b in ((-3.4, -0.08), (0.08, 1.42)):
        inn("rubber", box(0, DECK + 0.004, (a + b) / 2, 0.66, 0.010, b - a, 0.003))
        inn("citron", box(0.35, DECK + 0.003, (a + b) / 2, 0.025, 0.009, b - a, 0.002), True)
    # Suit cabinet: two doors, louvres, pulls
    for z in (-1.08, -0.64):
        inn("dark", box(0.516, 0.0, z, 0.010, 1.76, 0.425, 0.003))
        inn("teal", box(0.510, 0.0, z, 0.014, 1.73, 0.40, 0.006))
        for i in range(6):
            inn("dark", box(0.502, 0.66 - i * 0.03, z, 0.006, 0.012, 0.26, 0.002) + box(0.502, -0.60 - i * 0.03, z, 0.006, 0.012, 0.26, 0.002))
    for z in (-0.90, -0.82):
        inn("citron", tube([(0.505, -0.12, z), (0.475, -0.10, z), (0.475, 0.10, z), (0.505, 0.12, z)], 0.008, 8))
    # Life-support bench with a cushion: the only other place to sit
    inn("leather", box(-0.765, -0.395, -1.25, 0.35, 0.06, 0.55, 0.025) + box(-0.765, -0.395, -0.67, 0.35, 0.06, 0.55, 0.025))
    inn("dark", box(-0.578, -0.70, -0.95, 0.008, 0.38, 1.05, 0.003))
    for i in range(9):
        inn("trim", box(-0.572, -0.86 + i * 0.04, -0.95, 0.010, 0.014, 1.0, 0.003))
    inn("lamp_citron", box(-0.574, -0.475, -0.95, 0.008, 0.012, 1.1, 0.002))
    # Grab rails
    inn("citron", tube([(0.90, 0.275, -2.55), (0.855, 0.275, -2.5), (0.855, 0.275, -1.8), (0.90, 0.275, -1.75)], 0.013, 10))
    inn("citron", tube([(-0.90, 0.15, -1.45), (-0.855, 0.15, -1.4), (-0.855, 0.15, -0.35), (-0.90, 0.15, -0.3)], 0.013, 10))
    # Lock door trim on both faces, and the reactor access on the aft bulkhead
    for z in (-0.066, 0.066):
        inn("trim", box(0.455, DECK + 0.95, z, 0.06, 1.9, 0.03, 0.008), True)
        inn("trim", box(0, DECK + 1.93, z, 0.97, 0.06, 0.03, 0.008))
        inn("citron", box(0.432, DECK + 0.95, z * 1.28, 0.012, 1.8, 0.006, 0.002), True)
    inn("trim", box(-0.42, -0.15, 1.44, 0.72, 1.35, 0.03, 0.012))
    inn("graphite", box(-0.42, -0.15, 1.43, 0.64, 1.27, 0.03, 0.012))
    for y in (-0.62, -0.15, 0.32):
        inn("metal", box(-0.72, y, 1.415, 0.10, 0.05, 0.03, 0.008) + box(-0.12, y, 1.415, 0.10, 0.05, 0.03, 0.008))
    inn("citron", ring(-0.42, -0.15, 1.375, 0.13, 0.02, 0.02, 24) + cyl(-0.42, -0.15, 1.395, 0.025, 0.06) + box(-0.42, -0.15, 1.375, 0.24, 0.018, 0.014, 0.004))
    # Floor locker plate for the hold
    inn("trim", box(0, DECK + 0.010, -2.35, 0.62, 0.014, 0.46, 0.005))
    inn("graphite", box(0, DECK + 0.016, -2.35, 0.56, 0.012, 0.40, 0.004))
    inn("citron", tube([(-0.09, DECK + 0.022, -2.2), (-0.08, DECK + 0.045, -2.2), (0.08, DECK + 0.045, -2.2), (0.09, DECK + 0.022, -2.2)], 0.008, 8))
    # Extinguisher bracket
    inn("trim", box(0.93, -0.42, -1.52, 0.05, 0.05, 0.14, 0.008) + box(0.93, -0.66, -1.52, 0.05, 0.05, 0.14, 0.008))


def cockpit():
    seat(ship, 0, -0.52, -4.0)
    inn("trim", box(0.15, -0.70, -3.95, 0.05, 0.06, 0.75, 0.01), True)
    # Glare shield, panel face, vents
    inn("leather", solid([side(-4.70, -0.80, 0.80, -0.03, 0.035, 0.02), side(-4.80, -0.84, 0.84, -0.03, 0.055, 0.025), side(-5.05, -0.80, 0.80, -0.03, 0.05, 0.02)]))
    inn("citron", tube([(-0.79, 0.004, -4.697), (0.79, 0.004, -4.697)], 0.005, 6))
    for s in (-1, 1):
        for i in range(5):
            inn("metal", box(s * 0.76, -0.12 - i * 0.03, -4.772, 0.13, 0.010, 0.02, 0.003))
        inn("leather", box(s * 0.80, -0.012, -4.74, 0.36, 0.03, 0.50, 0.01))      # cowls between the dash and the walls
        inn("dark", box(s * 0.76, -0.18, -4.777, 0.15, 0.17, 0.012, 0.003))
        inn("trim", tube([(s * 0.47, -0.42, -4.80), (s * 0.47, -0.52, -4.95)], 0.02, 8))
    for i in range(14):     # a row of guarded keys under the displays
        inn("trim" if i % 4 else "citron", box(-0.29 + i * 0.045, -0.395, -4.772, 0.034, 0.024, 0.02, 0.004))
    # Side consoles: keypads by the hands, throttle quadrant and stick boot
    for s in (-1, 1):
        x = s * 0.78
        inn("trim", box(x, -0.436, -4.01, 0.30, 0.014, 0.74, 0.006))
        inn("screen", box(x, -0.430, -4.27, 0.20, 0.010, 0.14, 0.003))
        for i in range(4):
            for j in range(3):
                inn("dark", box(x - 0.072 + i * 0.048, -0.426, -4.312 + j * 0.042, 0.040, 0.014, 0.034, 0.004))
        switches(ship, x - s * 0.02, -0.428, -3.74, 4, 3, 0.05, 0.055)
        inn("rubber", solid([[(s * 0.85 + r * math.cos(t), y, -4.05 + r * math.sin(t)) for t in (math.tau * k / 16 for k in range(16))]
                             for y, r in ((-0.43, 0.065), (-0.40, 0.05), (-0.37, 0.055), (-0.34, 0.035), (-0.30, 0.025))]))
        inn("trim", tube([(s * 0.85, -0.34, -4.05), (s * 0.85, -0.10, -4.05)], 0.014, 10))
        inn("rubber", solid([side(-4.02, s * 0.85 - 0.022, s * 0.85 + 0.022, -0.13, -0.01, 0.012), side(-4.08, s * 0.85 - 0.022, s * 0.85 + 0.022, -0.13, -0.01, 0.012)]))
        inn("citron", box(s * 0.85, 0.0, -4.05, 0.03, 0.014, 0.04, 0.004))
        # Conduits along the cockpit walls
        inn("copper", tube([(s * 0.925, 0.05, -3.95), (s * 0.925, 0.05, -2.8)], 0.012, 8))
        inn("rubber", tube([(s * 0.925, 0.0, -3.95), (s * 0.925, 0.0, -2.8)], 0.018, 8))
        for z in (-3.8, -3.35, -2.9):
            inn("trim", box(s * 0.93, 0.025, z, 0.05, 0.12, 0.03, 0.006))


def cockpit_scripts():
    ship.script("PilotSeat", "seat", (0, -0.5, -4.0), {"EyeOffset": "Vector3(0, 0.85, 0.1)", "ExitOffset": "Vector3(0, -0.45, 1.05)"})
    for name, pos, rot, page, size in (("MfdCenter", (0, -0.222, -4.755), (-0.20, 0, 0), 2, (0.335, 0.268)), ("MfdLeft", (-0.425, -0.215, -4.675), (-0.20, 0.30, 0), 0, (0.335, 0.268)),
                                       ("MfdRight", (0.425, -0.215, -4.675), (-0.20, -0.30, 0), 1, (0.335, 0.268))):
        ship.script(name, "mfd", pos, {"Page": page, "SizeM": "Vector2({}, {})".format(*size)}, rot)
    ship.script("MfdPower", "mfd", (0.735, -0.255, -4.385), {"Page": 4, "SizeM": "Vector2(0.24, 0.19)"}, (-0.35, -0.35, 0))
    ship.script("MfdCaution", "mfd", (0.03, 0.106, -4.80), {"Page": 5, "SizeM": "Vector2(0.26, 0.10)", "Resolution": "Vector2i(640, 256)"}, (-0.25, 0, 0))
    ship.script("MasterCaution", "caution", (-0.16, 0.095, -4.80), rot=(-0.25, 0, 0))
    ship.script("SplitBoard", "splits", (0.352, 0.112, -4.80), rot=(-0.25, -0.12, 0))
    ship.script("CanopyHud", "hud", (0, 0.36, -4.55), rot=(0.1, 0, 0))
    ship.script("FleetConsole", "fleet", (-0.735, -0.255, -4.385), {"SizeM": "Vector2(0.24, 0.17)"}, (-0.35, 0.35, 0), {})
    ship.light("CockpitLight", (0, 0.92, -3.15), 3.6, 1.3)
    ship.light("DashLight", (0, -0.10, -4.35), 1.5, 0.35)


def scripted():
    half = math.pi / 2
    ship.script("AvionicsPanel", "repair", (-0.92, -0.05, -1.95), {"Title": '"Avionics access"', "Slots": 'PackedStringArray("sensors", "capacitor", "hardpoint_nose", "weapon_nose", "cargo")'}, (0, half, 0))
    ship.script("EngineeringPanel", "repair", (0.45, 0.0, 1.42), {"Title": '"Engineering access"', "Slots": 'PackedStringArray("reactor", "main_engine_port", "main_engine_starboard", "rcs", '
                '"radiator_port", "radiator_starboard", "shield", "decoy_dispenser", "life_support", "long_range_drive")'}, (0, math.pi, 0))
    ship.script("CabinBreaches", "breaches", (0, 0, 0))
    ship.script("ExtinguisherStation", "extinguisher", (0.86, -0.55, -1.52), paths={"Ship": "..", "Mesh": "../Hull/Interior/Extinguisher"})
    ship.script("CabinFires", "fires", (0, 0, 0), paths={"Ship": "..", "Extinguisher": "../ExtinguisherStation"})
    ship.script("Airlock", "airlock", (-0.93, 0.15, 1.30), {"OuterOffset": "Vector3(-2.4, -0.1, 0.72)", "InnerStandPoint": "Vector3(0, -0.95, 0.72)", "AirlockId": '"port_airlock"',
                "Prompt": '"Open the outer hatch"', "OpeningCenter": "Vector3(-1.25, 0, 0.72)", "OpeningNormal": "Vector3(-1, 0, 0)", "OpeningSize": "Vector2(0.9, 1.9)"})
    ship.script("AirlockInnerDoor", "door", (0, 0, 0), {"Size": "Vector3(0.84, 1.9, 0.05)", "SlideAxis": "Vector3(1, 0, 0)", "PressureDoorId": '"airlock_inner"'}, paths={"Grid": "../Hull", "Ship": ".."})
    ship.script("AirlockPanel", "lockpanel", (0.885, 0.25, 0.72), {"AirlockId": '"port_airlock"'}, (0, -half, 0))
    ship.script("AirlockPanelCabin", "lockpanel", (-0.70, 0.30, -0.075), {"AirlockId": '"port_airlock"'}, (0, math.pi, 0))
    ship.script("SuitLocker", "locker", (0.52, 0.1, -0.86), paths={})
    ship.script("CargoAccess", "cargo", (0, -0.88, -2.35), {"Prompt": '"Cabin locker"'})
    ship.light("CabinLight", (0, 0.80, -1.6), 3.6, 0.8, strips=True)
    ship.light("AirlockLight", (0, 0.80, 0.75), 2.4, 0.7)
    ship.probe("CabinProbe", (-1.0, -1.0, -5.0), (1.0, 1.1, 0.0))
    ship.probe("AirlockProbe", (-1.2, -1.0, 0.0), (1.0, 1.1, 1.5))


def paint():
    up = (0, 1, 0)
    for s in (-1, 1):
        out = (s, 0, 0)
        ship.decal("wordmark", (s * 1.42, 0.52, -1.30 if s > 0 else -1.42), out, up, 2.35, 0.474)
        ship.decal("squall", (s * 1.42, 0.10, -1.30 if s > 0 else -1.42), out, up, 1.50, 0.20, far=60)
        ship.decal("logo", (s * 1.40, 0.42, 1.58), out, up, 0.62, 0.62)
        ship.decal("number_07", (s * (ENGINE[0] + 1.0), 0.06, 4.95), out, up, 1.10, 0.63, 0.6)
        ship.decal("logo", (s * 0.08, 1.42, 4.35), out, up, 0.62, 0.62, 0.16)
        ship.label("RESCUE", (s * 1.435, 0.86 if s > 0 else 0.86, -0.42), 90 * s, 0.07, far=30)
    ship.decal("number_07", (0, hull.top(-6.2) + 0.02, -6.0), (0, 0.93, -0.36), (0, 0.36, 0.93), 0.72, 0.41, 0.5)
    ship.label("REACTOR\nNO ENTRY UNDER POWER", (-0.42, 0.14, 1.413), 180, 0.045)
    ship.label("SUIT", (0.500, 0.28, -1.08), -90, 0.06)
    ship.label("LOCKER 1 M3", (0, DECK + 0.024, -2.40), 0, 0.04, pitch=-math.pi / 2)
    ship.label("SR-1  HULL 007  NO STEP ON GLASS", (0, 0.975, -0.105 - 0.036), 180, 0.028)


def main():
    fuselage(), nose(), hatch(), outriggers(), tail(), shoes(-2.6, 2.3), whips()
    cockpit_structure(), structure(), canopy_lining(), cabin(), cockpit(), cockpit_scripts(), scripted(), paint()
    with open(DATA) as f:
        zones = json.load(f)["cabin"]["zones"]
    ship.check(zones, lambda p: p[2] < GLASS_AFT + 0.01 and p[1] > sill(p[2]) - 0.02)
    low = min(p[1] for (g, _), faces in ship.parts.items() if g == "ext" for f in faces for p, _ in f)
    assert low > -1.64, f"below the pad: {low}"
    ship.write(DATA, (0, DECK, -1.9), [
        ("Fuselage", (-1.42, -1.40, -4.6), (1.42, 1.46, 3.0)), ("Tail", (-0.9, -0.95, 3.0), (0.9, 1.15, 6.7)), ("Nose", (-0.85, -1.15, -7.5), (0.85, 0.1, -4.6)),
        ("NacellePort", (-4.35, -1.0, 1.9), (-2.35, 1.0, 7.8)), ("NacelleStarboard", (2.35, -1.0, 1.9), (4.35, 1.0, 7.8)),
        ("ArmsPort", (-2.35, -0.75, 2.8), (-0.9, 0.85, 5.7)), ("ArmsStarboard", (0.9, -0.75, 2.8), (2.35, 0.85, 5.7)), ("Fin", (-0.08, 1.15, 3.3), (0.08, 2.28, 5.2))])


if __name__ == "__main__":
    main()
