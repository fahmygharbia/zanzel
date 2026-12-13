#!/usr/bin/env python3
"""Draws the Zanzel mark: an amber funnel on a deep indigo tile.

A funnel says "everything goes in, sorted by type" and it stays readable at 16 px,
unlike a letter or a generic download arrow. No external libraries.

Run from the repo root: python3 scripts/make-icons.py
"""
import math
import os
import struct
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

BG_TOP = (23, 31, 52)
BG_BOTTOM = (9, 14, 26)
FUNNEL_TOP = (255, 191, 92)
FUNNEL_BOTTOM = (240, 140, 20)
DOT = (248, 250, 252)
RIM = (255, 214, 138)
SS = 4

ICO_SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
PNG_SIZES = [16, 32, 48, 128]

# Funnel outline in fractions of the canvas.
BODY = [
    (0.205, 0.300), (0.795, 0.300),      # mouth
    (0.552, 0.610), (0.552, 0.780),      # right side down to the stem
    (0.448, 0.780), (0.448, 0.610),      # stem and left side
]
RIM_BAR = (0.170, 0.240, 0.830, 0.310)   # x0, y0, x1, y1 of the mouth bar
DOT_CENTER = (0.500, 0.150)
DOT_RADIUS = 0.062


def inside_polygon(px, py, polygon):
    inside = False
    n = len(polygon)
    for i in range(n):
        x1, y1 = polygon[i]
        x2, y2 = polygon[(i + 1) % n]
        if (y1 > py) != (y2 > py):
            x_cross = (x2 - x1) * (py - y1) / (y2 - y1) + x1
            if px < x_cross:
                inside = not inside
    return inside


def rounded_rect(x, y, w, h, r):
    cx = min(max(x, r), w - r)
    cy = min(max(y, r), h - r)
    dx, dy = x - cx, y - cy
    return dx * dx + dy * dy <= r * r


def render(size):
    w = h = size * SS
    pixels = bytearray(w * h * 4)
    radius = 0.22 * w

    body = [(x * w, y * h) for x, y in BODY]
    rim = (RIM_BAR[0] * w, RIM_BAR[1] * h, RIM_BAR[2] * w, RIM_BAR[3] * h)
    dot_cx, dot_cy = DOT_CENTER[0] * w, DOT_CENTER[1] * h
    dot_r = DOT_RADIUS * w

    for y in range(h):
        blend = y / max(1, h - 1)
        base = tuple(int(BG_TOP[i] + (BG_BOTTOM[i] - BG_TOP[i]) * blend) for i in range(3))
        for x in range(w):
            px, py = x + 0.5, y + 0.5
            if not rounded_rect(px, py, w, h, radius):
                continue

            colour = base
            # The funnel itself, shaded from top to bottom.
            if inside_polygon(px, py, body):
                shade = min(1.0, max(0.0, (py / h - 0.28) / 0.52))
                colour = tuple(int(FUNNEL_TOP[i] + (FUNNEL_BOTTOM[i] - FUNNEL_TOP[i]) * shade) for i in range(3))
            # A brighter lip at the mouth keeps the shape readable when it is tiny.
            if rim[0] <= px <= rim[2] and rim[1] <= py <= rim[3]:
                colour = RIM
            # The item dropping in.
            if (px - dot_cx) ** 2 + (py - dot_cy) ** 2 <= dot_r * dot_r:
                colour = DOT

            index = (y * w + x) * 4
            pixels[index] = colour[0]
            pixels[index + 1] = colour[1]
            pixels[index + 2] = colour[2]
            pixels[index + 3] = 255

    return downsample(pixels, w, h, SS)


def downsample(pixels, w, h, factor):
    out_w, out_h = w // factor, h // factor
    out = bytearray(out_w * out_h * 4)
    area = factor * factor
    for y in range(out_h):
        for x in range(out_w):
            r = g = b = a = 0
            for dy in range(factor):
                row = ((y * factor + dy) * w + x * factor) * 4
                for dx in range(factor):
                    index = row + dx * 4
                    alpha = pixels[index + 3]
                    r += pixels[index] * alpha
                    g += pixels[index + 1] * alpha
                    b += pixels[index + 2] * alpha
                    a += alpha
            out_index = (y * out_w + x) * 4
            if a == 0:
                continue
            out[out_index] = min(255, r // a)
            out[out_index + 1] = min(255, g // a)
            out[out_index + 2] = min(255, b // a)
            out[out_index + 3] = min(255, a // area)
    return out_w, out_h, bytes(out)


def png_bytes(width, height, rgba):
    raw = bytearray()
    stride = width * 4
    for y in range(height):
        raw.append(0)
        raw.extend(rgba[y * stride:(y + 1) * stride])

    def chunk(tag, data):
        return (struct.pack(">I", len(data)) + tag + data +
                struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF))

    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) +
            chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b""))


def ico_bytes(images):
    """PNG-compressed entries: every Windows version from Vista on reads these."""
    count = len(images)
    header = struct.pack("<HHH", 0, 1, count)
    entries = b""
    payload = b""
    offset = 6 + 16 * count
    for size, data in images:
        dim = 0 if size >= 256 else size
        entries += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(data), offset)
        payload += data
        offset += len(data)
    return header + entries + payload


def main():
    rendered = {}
    for size in sorted(set(ICO_SIZES + PNG_SIZES)):
        w, h, data = render(size)
        rendered[size] = png_bytes(w, h, data)

    icon_dir = os.path.join(ROOT, "extension", "icons")
    os.makedirs(icon_dir, exist_ok=True)
    for size in PNG_SIZES:
        open(os.path.join(icon_dir, f"{size}.png"), "wb").write(rendered[size])

    wwwroot = os.path.join(ROOT, "src", "Zanzel.Api", "wwwroot")
    os.makedirs(wwwroot, exist_ok=True)
    open(os.path.join(wwwroot, "icon-32.png"), "wb").write(rendered[32])
    open(os.path.join(wwwroot, "icon-128.png"), "wb").write(rendered[128])

    ico = ico_bytes([(size, rendered[size]) for size in ICO_SIZES])

    api_dir = os.path.join(ROOT, "src", "Zanzel.Api")
    open(os.path.join(api_dir, "app.ico"), "wb").write(ico)

    tray_dir = os.path.join(ROOT, "src", "Zanzel.Tray")
    os.makedirs(tray_dir, exist_ok=True)
    open(os.path.join(tray_dir, "app.ico"), "wb").write(ico)

    print("icon.ico sizes:", ", ".join(str(s) for s in ICO_SIZES))
    print("png sizes:", ", ".join(str(s) for s in PNG_SIZES))


if __name__ == "__main__":
    main()
