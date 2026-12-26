#!/usr/bin/env python3
"""The parts every Ruddock Yard ship shares, drawn where the Tinker carries them; other ships move and scale them with Ship.at()."""
import math

from ruddock import add3, lerp

PI = math.pi
D = -0.65      # deck top


def outline(cx=-1.2, half=1.4, tuck=-1.85):
    """The pod's plan: x, z from its port root round the nose to its starboard root; tuck: x of the cabin's side."""
    return [(tuck, -0.35)] + [(cx + side * half * w, z) for side, w, z in ((-1, 1, -1.5), (-1, 1, -2.9), (-1, 1, -4.7), (-1, 0.75 / 1.4, -5.4), (1, 0.75 / 1.4, -5.4), (1, 1, -4.7), (1, 1, -2.9), (1, 1, -1.72))]


def ring(plan, y, grow=0.0, nose=0.0):
    """The pod's outline at height y, grown outward and its nose pushed forward."""
    cx, out = (plan[1][0] + plan[6][0]) / 2, []
    for i, (x, z) in enumerate(plan):
        side = -1 if x < cx else 1
        out.append((x + side * grow * (i > 0), y, z - (nose if i in (4, 5) else nose * 0.35 if i in (3, 6) else 0) - (grow if 3 <= i <= 6 else 0)))
    return out


def cockpit_pod(s, cx=-1.2, half=1.4, tuck=-1.85):
    """The offset wheelhouse with its windows, brow, bumper and lights."""
    pod = lambda *a: ring(outline(cx, half, tuck), *a)
    X = lambda x: cx + (x + 1.2) * half / 1.4
    belt = pod(0.2)
    brow = [(tuck, 1.5, -0.35)] + [(cx + side * (half - lean), 1.5, z) for side, lean, z in ((-1, 0.08, -1.5), (-1, 0.08, -2.9), (-1, 0.08, -4.4), (-1, half - half * 0.68 / 1.4, -4.78), (1, half - half * 0.68 / 1.4, -4.78), (1, 0.08, -4.4), (1, 0.08, -2.9), (1, 0.08, -1.72))]
    s.loft("putty", [pod(-1.15, -0.45, -0.1), pod(-0.95, -0.12, 0.2), pod(-0.55, 0.0, 0.42)], (True, False), closed=False, smooth=25)
    s.loft("robin", [pod(-0.55, 0.0, 0.42), pod(-0.2, 0.0, 0.42)], (False, False), closed=False)      # the robin's breast: Ruddock's red band round the nose
    s.loft("putty", [pod(-0.2, 0.0, 0.42), pod(0.08, 0.0, 0.16), belt], (False, False), closed=False, smooth=25)
    panes = {(0, k) for k in (2, 3, 4, 5, 6)}
    s.loft("putty", [belt, brow], (False, False), closed=False, skip=panes)
    for k in (2, 3, 4, 5, 6):
        s.add("glass", [(brow[k], brow[k + 1], belt[k + 1], belt[k])], outward=False)
    roof = brow + [(tuck, 1.5, -1.66)]      # stays out of the cabin behind the bulkhead
    s.loft("putty", [[add3(p, (0, -0.02, 0)) for p in roof], *[[(cx + (x - cx) * f, y, -2.6 + (z + 2.6) * g) for x, _, z in roof] for y, f, g in ((1.5, 1.05, 1.07), (1.6, 1.05, 1.07), (1.74, 0.94, 0.95), (1.82, 0.7, 0.8))]], (True, True), smooth=20)
    for k in range(2, 8):      # window frame, seals and corner castings
        s.tube("umber", [belt[k], brow[k]], 0.05, n=8)
        s.ball("umber", belt[k], 0.065, 8)
    for k in range(2, 7):
        s.tube("umber", [belt[k], belt[k + 1]], 0.045, n=8)
        s.tube("umber", [brow[k], brow[k + 1]], 0.045, n=8)
    for t in (0.33, 0.67):      # bar guard on the big pane
        s.tube("umber", [add3(lerp(belt[4], belt[5], t), (0, 0, -0.03)), add3(lerp(brow[4], brow[5], t), (0, 0, -0.03))], 0.014, n=6)
    # nose: bumper, tow eyes, floodlights, handrails
    s.tube("umber", [(X(-2.2), -1.0, -4.3), (X(-2.55), -0.9, -4.5), (X(-2.4), -0.8, -5.5), (X(-1.95), -0.75, -6.1), (X(-0.45), -0.75, -6.1), (X(0.05), -0.8, -5.5), (X(0.15), -0.9, -4.5), (X(-0.2), -1.0, -4.3)], 0.055, 0.15, 10)
    for x in (X(-1.75), X(-0.65)):
        s.tube("umber", [(x, -0.75, -6.1), (x, -0.9, -5.4)], 0.04)
        s.ring("hazard", (x, -0.86, -6.14), (1, 0, 0), 0.07, 0.022, 14, 6)
        s.cyl("dark", (x, -0.36, -5.72), (x, -0.36, -5.92), 0.11, 0.13, 16, 0.01)
        s.cyl("flood", (x, -0.36, -5.915), (x, -0.36, -5.925), 0.105, n=16)
    s.box("umber", (cx - 0.55, 1.62, -4.95), (cx + 0.55, 1.7, -4.75))      # light bar on the brow
    for k in range(4):
        x = cx - 0.42 + k * 0.28
        s.box("dark", (x - 0.11, 1.69, -4.98), (x + 0.11, 1.86, -4.8), 0.02)
        s.box("flood" if k != 2 else "dark", (x - 0.09, 1.71, -4.99), (x + 0.09, 1.84, -4.975), 0)     # one lamp is dead


def flank_tank(s, m, band, x, y, z0, z1, cradles, r=0.45):
    """A propellant tank in cradles on the starboard side, valve wheel forward."""
    s.tank(m, (x, y, z0), (x, y, z1), r, 28)
    for z in cradles:
        s.ring("steel", (x, y, z), (0, 0, 1), r + 0.005, 0.016, 28, 6)
        s.box("steel", (x - r - 0.09, y - 0.09, z - 0.05), (x - r + 0.09, y + 0.09, z + 0.05))
    s.turned(band, (x, y, 0), (x, y, 0.4), [(0, r), (0.002, r + 0.004), (0.398, r + 0.004), (0.4, r)], 28)
    s.cyl("steel", (x, y, z0 - 0.1), (x, y, z0 + 0.06), 0.07, n=12, c=0.01)      # valve head and wheel
    s.ring("robin", (x, y, z0 - 0.14), (0, 0, 1), 0.09, 0.012, 16, 6)
    s.bars("steel", [((x - 0.09, y, z0 - 0.14), (x + 0.09, y, z0 - 0.14)), ((x, y - 0.09, z0 - 0.14), (x, y + 0.09, z0 - 0.14))], 0.008)


def fin(s):
    """The one radiator: root along Z at y = 0, 2.5 m tall."""
    trap = lambda x, i: [(x, 0.2 + i, -1.55 + i), (x, 2.5 - i, -0.75 + i), (x, 2.5 - i, 1.55 - i), (x, 0.2 + i, 1.55 - i)]
    s.loft("fin", [trap(-0.035, 0.05), trap(-0.02, 0.0), trap(0.02, 0.0), trap(0.035, 0.05)])
    edge = trap(0, -0.01)
    for a, b in zip(edge, edge[1:] + edge[:1]):
        s.tube("umber", [a, b], 0.05, n=8)
        s.ball("umber", a, 0.055, 8)
    for x in (-0.06, 0.06):
        for y in (0.45, 0.95, 1.45, 1.95, 2.3):      # coolant runs
            z0 = -1.55 + 0.8 * (y - 0.2) / 2.3
            s.tube("copper", [(x, y, z0 + 0.08), (x, y, 1.45)], 0.018, n=6)
        s.tube("copper", [(x, 0.0, 1.4), (x, 2.3, 1.4)], 0.028)
        s.tube("copper", [(x, 0.0, -1.35), (x, 0.45, -1.38), (x, 2.3, -0.68)], 0.028, 0.06)
    with s.at((0.036, 1.2, 0.55), (0, PI / 2, 0)):      # a patched leak
        s.plate("bare", [(-0.35, -0.3, 0), (0.33, -0.28, 0), (0.35, 0.3, 0), (-0.33, 0.27, 0)], 0.012, "steel", 0.16)
    for z in (-1.1, 0.0, 1.1):
        s.box("umber", (-0.09, -0.12, z - 0.12), (0.09, 0.26, z + 0.12), 0.02)


def engine(s):
    """Open thrust frame, potbelly reactor, long-range drive and the one bell; the frame starts at z = 3.65 round (0, 0.35)."""
    Y = 0.35
    corners = [(-1.15, -0.75), (1.15, -0.75), (1.15, 1.45), (-1.15, 1.45)]
    a4, b4 = [(x, y, 3.65) for x, y in corners], [(x * 0.72, Y + (y - Y) * 0.72, 5.35) for x, y in corners]
    s.bars("umber", [(a4[k], b4[k]) for k in range(4)] + [(b4[k], b4[(k + 1) % 4]) for k in range(4)] + [(a4[k], b4[(k + 1) % 4]) for k in range(4)], 0.055, 8)
    for p in a4 + b4:
        s.ball("umber", p, 0.085, 8)
    s.turned("steel", (0, Y, 3.75), (0, Y, 5.3), [(0, 0.35), (0.1, 0.55), (0.3, 0.74), (0.6, 0.8), (0.95, 0.76), (1.25, 0.6), (1.5, 0.4)], 32)
    for t, r in ((0.35, 0.77), (0.65, 0.81), (0.95, 0.78)):
        s.ring("copper", (0, Y, 3.75 + t), (0, 0, 1), r, 0.035, 36, 8)
    for k in range(8):
        a = k * PI / 4 + 0.2
        s.tube("burnt", [(0.5 * math.cos(a), Y + 0.5 * math.sin(a), 3.8), (0.86 * math.cos(a), Y + 0.86 * math.sin(a), 4.2), (0.86 * math.cos(a), Y + 0.86 * math.sin(a), 4.6), (0.42 * math.cos(a), Y + 0.42 * math.sin(a), 5.3)], 0.022, 0.12, 6)
    s.box("dark", (-0.35, -0.75, 3.95), (0.35, -0.4, 5.0), 0.03)      # long-range drive core
    s.box("hazard", (-0.36, -0.62, 4.2), (0.36, -0.56, 4.3), 0)
    s.box("primer", (-1.45, -0.75, 3.7), (-1.1, -0.42, 4.15), 0.02)      # decoy dispenser
    for k in range(4):
        s.cyl("dark", (-1.37 + k * 0.065, -0.58, 4.14), (-1.37 + k * 0.065, -0.58, 4.19), 0.024, n=10)
    s.cyl("umber", (0, Y, 5.25), (0, Y, 5.45), 1.0, n=36, c=0.04)      # thrust plate
    for k in range(12):
        a = k * math.tau / 12
        s.cyl("steel", (0.9 * math.cos(a), Y + 0.9 * math.sin(a), 5.44), (0.9 * math.cos(a), Y + 0.9 * math.sin(a), 5.49), 0.035, n=6)
    s.turned("burnt", (0, Y, 5.45), (0, Y, 7.1), [(0, 0.42), (0.15, 0.36), (0.35, 0.44), (0.7, 0.68), (1.1, 0.86), (1.6, 0.97), (1.63, 0.97), (1.63, 0.92), (1.1, 0.80), (0.7, 0.62), (0.4, 0.4), (0.38, 0.0)], 40)
    s.cyl("plume", (0, Y, 5.86), (0, Y, 5.88), 0.38, n=28)
    for z, r in ((5.95, 0.66), (6.35, 0.89), (6.8, 1.02)):      # magnetic nozzle coils on stand-offs
        s.ring("copper" if z != 6.35 else "teal", (0, Y, z), (0, 0, 1), r + 0.06, 0.06, 40, 8)
    for k in range(6):
        a = k * math.tau / 6 + 0.26
        p = lambda r, z: (r * math.cos(a), Y + r * math.sin(a), z)
        s.tube("umber", [p(0.9, 5.4), p(0.98, 5.9), p(1.17, 6.8)], 0.032, 0.1)
    s.tube("copper", [(-0.85, 0.9, 3.7), (-1.05, 0.95, 4.2), (-1.0, 0.8, 5.2), (-0.62, 0.6, 5.65)], 0.05, 0.15, 10)
    s.tube("foil", [(-0.6, 1.3, 3.7), (-0.75, 1.3, 4.6), (-0.6, 1.0, 5.3)], 0.07, 0.2, 10)
    s.hose("rubber", (0.9, 1.2, 3.7), (0.75, 1.0, 5.3), 0.12, 0.022)
    s.hose("rubber", (1.0, 1.0, 3.7), (0.85, 0.75, 5.3), 0.16, 0.018)


def thrusters(s, at, base):
    """An RCS quad on an outrigger from base."""
    x, y, z = at
    side = 1 if x > 0 else -1
    s.tube("umber", [base, (x, y, z)], 0.045)
    s.box("umber", (x - 0.1, y - 0.12, z - 0.14), (x + 0.1, y + 0.12, z + 0.14), 0.025)
    for d in ((side, 0, 0), (0, 1, 0), (0, 0, 1), (0, 0, -1)):
        p = add3((x, y, z), tuple(v * h for v, h in zip(d, (0.09, 0.11, 0.13))))
        s.cyl("burnt", p, add3(p, tuple(v * 0.1 for v in d)), 0.03, 0.055, 12)


def leg(s, x, z, hx, hy):
    """A landing leg: round pad at (x, z), hinge at (hx, hy)."""
    s.cyl("bare", (x, -1.45, z), (hx, hy, z), 0.05, n=12)
    s.cyl("umber", lerp((x, -1.45, z), (hx, hy, z), 0.45), (hx, hy + 0.05, z), 0.085, n=12)
    s.tube("umber", [(x, -1.42, z), (hx, hy - 0.02, z + 0.65)], 0.032)
    s.turned("umber", (x, -1.62, z), (x, -1.42, z), [(0, 0.24), (0.04, 0.27), (0.08, 0.24), (0.14, 0.1), (0.2, 0.07)], 20)


def seat(s, SX=-1.2):
    """The sprung leather pilot's seat."""
    s.turned("umber", (SX, D, -3.12), (SX, -0.2, -3.12), [(0, 0.2), (0.03, 0.2), (0.05, 0.09), (0.45, 0.075)], 20)
    s.box("umber", (SX - 0.24, -0.23, -3.38), (SX + 0.24, -0.17, -2.86), 0.015)
    cushion = lambda y, i: [(SX + x * (1 - i), y, -3.12 + z * (1 - i)) for x, z in ((0.26, -0.26), (0.28, 0.1), (0.24, 0.27), (-0.24, 0.27), (-0.28, 0.1), (-0.26, -0.26), (-0.18, -0.31), (0.18, -0.31))]
    s.loft("leather", [cushion(-0.17, 0.06), cushion(-0.13, 0), cushion(-0.08, 0.01), cushion(-0.045, 0.14)], smooth=60)
    with s.at((SX, -0.06, -2.87), (0.14, 0, 0)):
        back = lambda z, i: [(x * (1 - i), 0.42 + (y - 0.42) * (1 - i), z) for x, y in ((0.25, 0.02), (0.27, 0.4), (0.2, 0.74), (0.12, 0.8), (-0.12, 0.8), (-0.2, 0.74), (-0.27, 0.4), (-0.25, 0.02))]
        s.loft("leather", [back(0.02, 0.0), back(-0.05, 0.02), back(-0.09, 0.14)], smooth=60)
        s.loft("umber", [back(0.02, 0.02), back(0.05, 0.05)])
        s.tank("leather", (-0.13, 0.92, -0.02), (0.13, 0.92, -0.02), 0.075, 14)
        s.bars("steel", [((x, 0.72, 0.0), (x, 0.92, 0.0)) for x in (-0.07, 0.07)], 0.01)
        s.cbox("robin", (0.1, 0.3, -0.093), (0.14, 0.12, 0.006), 0.002, (0.0, 0, 0.2))      # patch
        for x in (-0.13, 0.13):      # harness
            s.tube("canvas", [(x, 0.78, -0.02), (x, 0.6, -0.1), (x * 0.6, 0.1, -0.13)], 0.016, 0.05, 6)
    s.box("canvas", (SX - 0.17, 0.02, -2.83), (SX + 0.17, 0.27, -2.79), 0.015)      # pocket with a rolled chart
    s.cyl("paper", (SX - 0.08, 0.1, -2.795), (SX - 0.05, 0.42, -2.79), 0.02, n=10)


GAUGES = ("FUEL", "AIR", "HEAT", "CHARGE", "HOLD")      # NeedleGauge.Reading


def gauge(s, pos, rot, reads):
    """A steam gauge on a panel facing local +Z, with a live needle."""
    with s.at(pos, rot):
        s.cyl("dark", (0, 0, 0), (0, 0, 0.02), 0.058, n=18, c=0.004)
        s.cyl("dial", (0, 0, 0.018), (0, 0, 0.022), 0.047, n=18)
        for k in range(7):      # ticks over the needle's 270 degrees
            a = PI * (1.25 - 1.5 * k / 6)
            s.cbox("dark", (0.04 * math.cos(a), 0.04 * math.sin(a), 0.0225), (0.009, 0.0025, 0.001), 0, (0, 0, a))
    s.node(s.uniq("Gauge"), "gauge", pos, rot, Reads=GAUGES.index(reads))
    down, out = -0.027, 0.0235      # the label, low on the dial
    tilt, turn = rot[0], rot[1]
    y, z = down * math.cos(tilt) - out * math.sin(tilt), down * math.sin(tilt) + out * math.cos(tilt)
    s.text(reads, (pos[0] + z * math.sin(turn), pos[1] + y, pos[2] + z * math.cos(turn)), 0.0075, rot)


def throttle(s):
    """Where the seated pilot's left hand rests (seat at x = -1.2)."""
    s.box("dark", (-2.14, 0.05, -3.62), (-1.96, 0.075, -3.42))
    s.tube("steel", [(-2.05, 0.07, -3.5), (-2.05, 0.2, -3.36)], 0.012)
    s.cyl("robin", (-2.12, 0.22, -3.345), (-1.98, 0.22, -3.345), 0.026, n=12, c=0.008)


def stick(s):
    """Where the seated pilot's right hand rests."""
    s.turned("rubber", (-0.35, 0.05, -3.32), (-0.35, 0.13, -3.32), [(0, 0.06), (0.02, 0.05), (0.04, 0.055), (0.06, 0.035), (0.08, 0.03)], 14)
    s.tube("dark", [(-0.35, 0.12, -3.32), (-0.35, 0.2, -3.31), (-0.35, 0.33, -3.34)], 0.021, 0.03, 10)
