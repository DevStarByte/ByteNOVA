#!/usr/bin/env python3
"""Skerrow's painted lettering: writes the wordmarks and race numbers as .svg, and them and logo.svg as transparent .png.

Run from the repo root: python3 Tools/skerrow_brand.py (needs rsvg-convert)
"""
import subprocess

OUT = "Assets/Branding/Manufacturers/skerrow"
# Letters as strokes on a 4 x 6 grid (y down)
LETTERS = {
    "S": ["4,0 0,0 0,3 4,3 4,6 0,6"], "K": ["0,0 0,6", "4,0 0.6,3.1 4,6"], "E": ["4,0 0,0 0,6 4,6", "0,3 3.4,3"], "R": ["0,6 0,0 4,0 4,3 0,3", "2,3 4,6"],
    "O": ["0,0 4,0 4,6 0,6 0,0 1,0"], "W": ["0,0 0,6 4,6 4,0", "2,1.8 2,6"], "Q": ["0,0 4,0 4,6 0,6 0,0 1,0", "2.6,4.4 4.6,6.8"], "U": ["0,0 0,6 4,6 4,0"],
    "A": ["0,6 0,0 4,0 4,6", "0,3.6 4,3.6"], "L": ["0,0 0,6 4,6"], "C": ["4,0 0,0 0,6 4,6"], "N": ["0,6 0,0 4,6 4,0"], "T": ["0,0 4,0", "2,0 2,6"],
    "-": ["0.6,3 3.4,3"], "1": ["0.8,0 2.2,0 2.2,6"], "2": ["0,0 4,0 4,3 0,3 0,6 4,6"], "0": ["0,0 4,0 4,6 0,6 0,0 1,0"], "7": ["0,0 4,0 1.6,6"], "4": ["0.6,0 0,3.8 4,3.8", "3,1.6 3,6"], " ": [],
}
WHITE, CITRON = "#E9EAE6", "#D8E021"


def lettering(name, text, color, height, weight=1.15):
    """height: picture height in pixels; the letters lean forward by the brand's 25 degrees."""
    paths = []
    for i, c in enumerate(text):
        paths += [f'<polyline transform="translate({i * 5.9:.2f} 0)" points="{p}"/>' for p in LETTERS[c]]
    w, h = len(text) * 5.9 - 1.9 + 6.2, 9.2
    with open(f"{OUT}/{name}.svg", "w") as f:
        f.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w:.2f} {h}" width="{w * height / h:.0f}" height="{height}">\n'
                f'<g transform="translate(1.2 1.4) translate(2.8 0) skewX(-25)" fill="none" stroke="{color}" stroke-width="{weight}" stroke-linecap="square" stroke-linejoin="miter">\n'
                + "\n".join(paths) + "\n</g>\n</svg>\n")
    png(name, height)
    return w / h


def png(name, height):
    subprocess.run(["rsvg-convert", "-h", str(height), f"{OUT}/{name}.svg", "-o", f"{OUT}/{name}.png"], check=True)


if __name__ == "__main__":
    png("logo", 1024)
    for name, text, color, height, weight in (("wordmark", "SKERROW", WHITE, 256, 1.15), ("squall", "SQUALL SR-1", CITRON, 128, 0.95),
                                              ("courant", "COURANT SC-2", CITRON, 128, 0.95), ("number_07", "07", WHITE, 512, 1.5), ("number_24", "24", WHITE, 512, 1.5)):
        print(f"{name}: {lettering(name, text, color, height, weight):.2f} wide per unit of height")
