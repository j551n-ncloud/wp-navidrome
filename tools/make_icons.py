#!/usr/bin/env python3
"""Draw the app's icons as white-on-transparent PNGs, standard library only.

Application bar icons are 76x76 with the glyph in the middle; the phone draws
the circle around them. The app icon and tiles are transparent too, so the
phone fills them with the user's accent colour.

Run from the repo root: python3 tools/make_icons.py
"""
import math
import os
import struct
import zlib

ASSETS = os.path.join(os.path.dirname(__file__), "..", "src", "WpNavidrome", "Assets")
W = 0.1  # stroke width, in glyph units


def seg(x1, y1, x2, y2, w=W):
    def inside(x, y):
        dx, dy = x2 - x1, y2 - y1
        t = max(0.0, min(1.0, ((x - x1) * dx + (y - y1) * dy) / (dx * dx + dy * dy)))
        px, py = x1 + t * dx, y1 + t * dy
        return (x - px) ** 2 + (y - py) ** 2 <= (w / 2) ** 2
    return inside


def poly(*pts):
    def inside(x, y):
        hit = False
        j = len(pts) - 1
        for i in range(len(pts)):
            xi, yi = pts[i]
            xj, yj = pts[j]
            if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
                hit = not hit
            j = i
        return hit
    return inside


def rect(x0, y0, x1, y1):
    return lambda x, y: x0 <= x <= x1 and y0 <= y <= y1


def circle(cx, cy, r):
    return lambda x, y: (x - cx) ** 2 + (y - cy) ** 2 <= r * r


def arc(cx, cy, r, w=W, gap=None):
    """Ring; gap = (a0, a1) in degrees (y points down) is left out."""
    def inside(x, y):
        d = math.hypot(x - cx, y - cy)
        if abs(d - r) > w / 2:
            return False
        if gap:
            a = math.degrees(math.atan2(y - cy, x - cx))
            if gap[0] < a < gap[1]:
                return False
        return True
    return inside


def gear():
    parts = [arc(0.5, 0.5, 0.27, 0.13)]
    for k in range(8):
        a = math.radians(k * 45)
        parts.append(seg(0.5 + 0.3 * math.cos(a), 0.5 + 0.3 * math.sin(a),
                         0.5 + 0.45 * math.cos(a), 0.5 + 0.45 * math.sin(a), 0.15))
    return parts


GLYPHS = {
    "play": [poly((0.2, 0.05), (0.2, 0.95), (0.92, 0.5))],
    "pause": [rect(0.18, 0.08, 0.4, 0.92), rect(0.6, 0.08, 0.82, 0.92)],
    "next": [poly((0.08, 0.1), (0.08, 0.9), (0.7, 0.5)), rect(0.76, 0.1, 0.9, 0.9)],
    "prev": [poly((0.92, 0.1), (0.92, 0.9), (0.3, 0.5)), rect(0.1, 0.1, 0.24, 0.9)],
    "download": [seg(0.5, 0.02, 0.5, 0.7), seg(0.2, 0.42, 0.5, 0.72), seg(0.8, 0.42, 0.5, 0.72),
                 seg(0.1, 0.95, 0.9, 0.95)],
    "check": [seg(0.06, 0.52, 0.38, 0.84), seg(0.38, 0.84, 0.95, 0.16)],
    "refresh": [arc(0.5, 0.5, 0.4, gap=(-90, -35)), poly((0.44, -0.02), (0.68, 0.1), (0.44, 0.22))],
    "settings": gear(),
    "shuffle": [seg(0.03, 0.25, 0.3, 0.25), seg(0.3, 0.25, 0.68, 0.75), seg(0.68, 0.75, 0.84, 0.75),
                seg(0.03, 0.75, 0.3, 0.75), seg(0.3, 0.75, 0.68, 0.25), seg(0.68, 0.25, 0.84, 0.25),
                poly((0.8, 0.11), (0.98, 0.25), (0.8, 0.39)), poly((0.8, 0.61), (0.98, 0.75), (0.8, 0.89))],
    "repeat": [seg(0.12, 0.3, 0.78, 0.3), poly((0.74, 0.14), (0.94, 0.3), (0.74, 0.46)),
               seg(0.88, 0.7, 0.22, 0.7), poly((0.26, 0.54), (0.06, 0.7), (0.26, 0.86)),
               seg(0.08, 0.3, 0.08, 0.56), seg(0.92, 0.44, 0.92, 0.7)],
    "repeatone": [seg(0.12, 0.3, 0.78, 0.3), poly((0.74, 0.14), (0.94, 0.3), (0.74, 0.46)),
                  seg(0.88, 0.7, 0.22, 0.7), poly((0.26, 0.54), (0.06, 0.7), (0.26, 0.86)),
                  seg(0.08, 0.3, 0.08, 0.56), seg(0.92, 0.44, 0.92, 0.7),
                  seg(0.52, 0.4, 0.52, 0.6, 0.08), seg(0.44, 0.46, 0.52, 0.4, 0.08)],
    "delete": [seg(0.08, 0.18, 0.92, 0.18), seg(0.38, 0.05, 0.62, 0.05), seg(0.38, 0.05, 0.38, 0.18),
               seg(0.62, 0.05, 0.62, 0.18), seg(0.2, 0.18, 0.27, 0.95), seg(0.27, 0.95, 0.73, 0.95),
               seg(0.73, 0.95, 0.8, 0.18), seg(0.42, 0.36, 0.42, 0.78), seg(0.58, 0.36, 0.58, 0.78)],
    "note": [circle(0.26, 0.8, 0.15), circle(0.76, 0.7, 0.15), seg(0.37, 0.8, 0.37, 0.16, 0.09),
             seg(0.87, 0.7, 0.87, 0.06, 0.09), poly((0.325, 0.1), (0.915, 0.0), (0.915, 0.15), (0.325, 0.25))],
}


def render(name, size, glyph_size, path, ss=4):
    parts = GLYPHS[name]
    off = (size - glyph_size) / 2
    rows = []
    for py in range(size):
        row = bytearray([0])
        for px in range(size):
            hits = 0
            for sy in range(ss):
                for sx in range(ss):
                    x = (px + (sx + 0.5) / ss - off) / glyph_size
                    y = (py + (sy + 0.5) / ss - off) / glyph_size
                    if any(p(x, y) for p in parts):
                        hits += 1
            row += bytes((255, 255, 255, round(255 * hits / (ss * ss))))
        rows.append(bytes(row))
    data = zlib.compress(b"".join(rows), 9)

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)

    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n")
        f.write(chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)))
        f.write(chunk(b"IDAT", data))
        f.write(chunk(b"IEND", b""))


def blank(width, height, path):
    """Fully transparent PNG; the phone shows the background colour instead."""
    row = b"\x00" + b"\x00\x00\x00\x00" * width
    data = zlib.compress(row * height, 9)

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n")
        f.write(chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)))
        f.write(chunk(b"IDAT", data))
        f.write(chunk(b"IEND", b""))


def main():
    for name in GLYPHS:
        if name != "note":
            render(name, 76, 28, os.path.join(ASSETS, "Icons", name + ".png"))
    render("note", 100, 52, os.path.join(ASSETS, "ApplicationIcon.png"))
    render("note", 159, 72, os.path.join(ASSETS, "Tiles", "FlipCycleTileSmall.png"))
    render("note", 336, 150, os.path.join(ASSETS, "Tiles", "FlipCycleTileMedium.png"))
    # Windows Phone 8.1 package images (Package.appxmanifest), scale 240.
    render("note", 106, 56, os.path.join(ASSETS, "Logo.scale-240.png"))
    render("note", 120, 64, os.path.join(ASSETS, "StoreLogo.scale-240.png"))
    render("note", 170, 80, os.path.join(ASSETS, "SquareTile71x71.scale-240.png"))
    render("note", 360, 160, os.path.join(ASSETS, "SquareTile150x150.scale-240.png"))
    blank(1152, 1920, os.path.join(ASSETS, "SplashScreen.scale-240.png"))


if __name__ == "__main__":
    main()
