#!/usr/bin/env python3
"""Shaped hull parts for the scene generators: lofts through cross-sections, written as .obj (Godot imports them as Mesh)."""


def chamfered(half_w, half_h, chamfer, z, cx=0.0, cy=0.0):
    """An octagonal section (a rectangle with cut corners) at depth z, counter-clockwise seen from +Z."""
    w, h, c = half_w, half_h, chamfer
    pts = [(w, -h + c), (w, h - c), (w - c, h), (-w + c, h), (-w, h - c), (-w, -h + c), (-w + c, -h), (w - c, -h)]
    return [(cx + x, cy + y, z) for x, y in pts]


def loft(sections, caps=(True, True)):
    """Flat-shaded faces through sections of equal length, ordered from +Z to -Z; each counter-clockwise seen from +Z."""
    faces = []
    for a, b in zip(sections, sections[1:]):
        n = len(a)
        faces += [(a[i], b[i], b[(i + 1) % n], a[(i + 1) % n]) for i in range(n)]
    if caps[0]:
        faces.append(tuple(sections[0]))
    if caps[1]:
        faces.append(tuple(reversed(sections[-1])))
    return faces


def normal(face):
    """Newell normal: outward for counter-clockwise faces."""
    n = [0.0, 0.0, 0.0]
    for p, q in zip(face, face[1:] + face[:1]):
        for i in range(3):
            j, k = (i + 1) % 3, (i + 2) % 3
            n[i] += (p[j] - q[j]) * (p[k] + q[k])
    size = sum(v * v for v in n) ** 0.5
    return [v / size for v in n] if size > 1e-9 else None


def write_obj(path, faces):
    """Writes convex faces with one flat normal each; collapsed faces are left out."""
    out, v, vn = [], 0, 0
    for f in faces:
        n = normal(tuple(f))
        if n is None:
            continue
        out += ["v {:.5f} {:.5f} {:.5f}".format(*p) for p in f] + ["vn {:.5f} {:.5f} {:.5f}".format(*n)]
        vn += 1
        out.append("f " + " ".join(f"{v + i + 1}//{vn}" for i in range(len(f))))
        v += len(f)
    with open(path, "w") as file:
        file.write("\n".join(out) + "\n")


if __name__ == "__main__":
    # Self-check: every face of a loft points away from its middle.
    for face in loft([chamfered(2, 1, 0.3, 3), chamfered(1, 0.5, 0.1, -3)]):
        mid = [sum(p[i] for p in face) / len(face) for i in range(3)]
        assert sum(a * b for a, b in zip(normal(face), mid)) > 0, face
    print("ok")
