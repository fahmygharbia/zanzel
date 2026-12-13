#!/usr/bin/env python3
"""Generates the Nazzel icons (PNG + Windows .ico) with no external libraries.

Run from the repo root:  python3 scripts/make-icons.py
Outputs: extension/icons/*.png, src/Nazzel.Tray/app.ico, src/Nazzel.Api/wwwroot/icon-32.png
"""
import math
import os
import struct
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

BG_TOP = (34, 211, 238)      # cyan
BG_BOTTOM = (8, 120, 145)    # deep teal
INK = (4, 34, 42)            # near-black teal
SS = 4                       # supersampling factor


def rounded_rect_alpha(x, y, w, h, r):
    """Coverage of a rounded rectangle for a point, 0..1 (crisp inside test)."""
    cx = min(max(x, r), w - r)
    cy = min(max(y, r), h - r)
    dx = x - cx
    dy = y - cy
    return 1.0 if dx * dx + dy * dy <= r * r else 0.0


def segment_distance(px, py, ax, ay, bx, by):
    vx, vy = bx - ax, by - ay
    wx, wy = px - ax, py - ay
    length2 = vx * vx + vy * vy
    t = 0.0 if length2 == 0 else max(0.0, min(1.0, (wx * vx + wy * vy) / length2))
    dx, dy = px - (ax + t * vx), py - (ay + t * vy)
    return math.hypot(dx, dy)


def render(size):
    w = h = size * SS
    pixels = bytearray(w * h * 4)
    radius = 0.24 * w

    # Arrow geometry, in fractions of the canvas.
    stem_top = 0.26 * h
    stem_bottom = 0.50 * h
    stem_half = 0.062 * w
    chevron = [(0.31 * w, 0.455 * h), (0.5 * w, 0.655 * h), (0.69 * w, 0.455 * h)]
    line_half = 0.062 * w
    shelf_y = 0.795 * h
    shelf_from, shelf_to = 0.29 * w, 0.71 * w

    for y in range(h):
        blend = y / max(1, h - 1)
        base = (
            int(BG_TOP[0] + (BG_BOTTOM[0] - BG_TOP[0]) * blend),
            int(BG_TOP[1] + (BG_BOTTOM[1] - BG_TOP[1]) * blend),
            int(BG_TOP[2] + (BG_BOTTOM[2] - BG_TOP[2]) * blend),
        )
        for x in range(w):
            alpha = rounded_rect_alpha(x + 0.5, y + 0.5, w, h, radius)
            if alpha <= 0:
                continue

            ink = 0.0
            # Stem of the arrow.
            if abs(x + 0.5 - w / 2) <= stem_half and stem_top <= y + 0.5 <= stem_bottom:
                ink = 1.0
            # Chevron head.
            for i in range(len(chevron) - 1):
                ax, ay = chevron[i]
                bx, by = chevron[i + 1]
                if segment_distance(x + 0.5, y + 0.5, ax, ay, bx, by) <= line_half:
                    ink = 1.0
            # Shelf line under the arrow.
            if abs(y + 0.5 - shelf_y) <= line_half * 0.62 and shelf_from <= x + 0.5 <= shelf_to:
                ink = 1.0

            r = int(base[0] + (INK[0] - base[0]) * ink)
            g = int(base[1] + (INK[1] - base[1]) * ink)
            b = int(base[2] + (INK[2] - base[2]) * ink)

            index = (y * w + x) * 4
            pixels[index] = r
            pixels[index + 1] = g
            pixels[index + 2] = b
            pixels[index + 3] = int(255 * alpha)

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
                out[out_index:out_index + 4] = b"\x00\x00\x00\x00"
            else:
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
    """images: list of (size, png bytes). PNG-compressed entries, Vista and later."""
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
    sizes = [16, 24, 32, 48, 64, 128, 256, 512]
    rendered = {}
    for size in sizes:
        w, h, data = render(size)
        rendered[size] = png_bytes(w, h, data)

    icon_dir = os.path.join(ROOT, "extension", "icons")
    os.makedirs(icon_dir, exist_ok=True)
    for size in (16, 32, 48, 128):
        with open(os.path.join(icon_dir, f"{size}.png"), "wb") as handle:
            handle.write(rendered[size])

    wwwroot = os.path.join(ROOT, "src", "Nazzel.Api", "wwwroot")
    os.makedirs(wwwroot, exist_ok=True)
    with open(os.path.join(wwwroot, "icon-32.png"), "wb") as handle:
        handle.write(rendered[32])
    with open(os.path.join(wwwroot, "icon-128.png"), "wb") as handle:
        handle.write(rendered[128])

    tray = os.path.join(ROOT, "src", "Nazzel.Tray")
    os.makedirs(tray, exist_ok=True)
    with open(os.path.join(tray, "app.ico"), "wb") as handle:
        handle.write(ico_bytes([(s, rendered[s]) for s in (16, 24, 32, 48, 64, 128, 256)]))

    print("icons written:", ", ".join(f"{s}px" for s in sizes))


if __name__ == "__main__":
    main()
