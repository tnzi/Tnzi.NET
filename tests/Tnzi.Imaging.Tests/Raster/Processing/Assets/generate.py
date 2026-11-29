#!/usr/bin/env python3
"""Generates the reference fixtures for the resize and blur conformance tests.

Inputs (raw RGBA, 48x40):

  input-48x40.rgba        fully opaque: smooth gradients, a hard-edged disc, a one-pixel
                          checkerboard patch and a block of deterministic noise
  input-alpha-48x40.rgba  the same picture with a varying alpha channel, including a fully
                          transparent band whose (invisible) colour is saturated magenta

ImageMagick 6 references (opaque input only):

  catrom-down-20x17.rgba   -filter Catrom -resize 20x17!
  catrom-up-100x90.rgba    -filter Catrom -resize 100x90!
  gaussian-sigma2.rgba     -gaussian-blur 0x2   (edge virtual pixels, the default)
  gaussian-sigma4.rgba     -gaussian-blur 0x4
  gaussian-sigma12.rgba    -gaussian-blur 0x12

ImageMagick 6 (Q16, non-HDRI) clamps the intermediate image between the two resize passes and
renormalises the weights at the border instead of replicating edge pixels, so next to hard edges
and at the border its resize output legitimately differs from an unclamped separable filter by
several levels. The exact references below are therefore computed here, in double precision,
straight from the definition: Catmull-Rom (B = 0, C = 0.5), support scaled by the downscale
factor, pixel-centre alignment, edge pixels replicated, premultiplied alpha, no clamping between
passes, results rounded half up and clamped.

  exact-catrom-down-20x17.rgba / exact-catrom-up-100x90.rgba             (opaque input)
  exact-alpha-catrom-down-20x17.rgba / exact-alpha-catrom-up-100x90.rgba (alpha input)

Run from this directory: python3 generate.py
"""
import math
import random
import subprocess

WIDTH, HEIGHT = 48, 40


def make_input(with_alpha):
    rng = random.Random(20261122)
    data = bytearray()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            r = int(255 * x / (WIDTH - 1))
            g = int(255 * y / (HEIGHT - 1))
            b = (x * 3 + y * 2) % 256
            if (x - 30) ** 2 + (y - 14) ** 2 <= 64:
                r, g, b = 250, 240, 20
            if 4 <= x < 14 and 24 <= y < 34:
                v = 255 if (x + y) % 2 == 0 else 0
                r = g = b = v
            if x >= 38 and y >= 28:
                n = rng.randrange(256)
                r, g, b = n, 255 - n, (n * 3) % 256
            a = 255
            if with_alpha:
                a = (x * 5 + y * 3) % 256
                if 18 <= x < 24:
                    r, g, b, a = 255, 0, 255, 0
            data += bytes((r, g, b, a))
    return bytes(data)


def magick(args, out):
    subprocess.run(
        ["convert", "-size", f"{WIDTH}x{HEIGHT}", "-depth", "8", "rgba:input-48x40.rgba", *args, "-depth", "8", f"rgba:{out}"],
        check=True,
    )


def catmull_rom(x):
    x = abs(x)
    if x < 1:
        return 1.5 * x ** 3 - 2.5 * x ** 2 + 1
    if x < 2:
        return -0.5 * x ** 3 + 2.5 * x ** 2 - 4 * x + 2
    return 0.0


def taps(i, source_length, output_length):
    scale = source_length / output_length
    filter_scale = max(scale, 1.0)
    support = 2.0 * filter_scale
    center = (i + 0.5) * scale - 0.5
    result = {}
    for j in range(math.floor(center - support) + 1, math.ceil(center + support)):
        clamped = min(max(j, 0), source_length - 1)
        result[clamped] = result.get(clamped, 0.0) + catmull_rom((j - center) / filter_scale)
    total = sum(result.values())
    return [(j, w / total) for j, w in result.items()]


def channel(v):
    if not v > 0:
        return 0
    return 255 if v >= 255 else int(v + 0.5)


def exact_resize(pixels, out_w, out_h):
    pre = [[(p[0] * p[3] / 255, p[1] * p[3] / 255, p[2] * p[3] / 255, float(p[3])) for p in row] for row in pixels]
    horizontal = []
    for row in pre:
        out_row = []
        for x in range(out_w):
            acc = [0.0] * 4
            for j, w in taps(x, WIDTH, out_w):
                for c in range(4):
                    acc[c] += row[j][c] * w
            out_row.append(acc)
        horizontal.append(out_row)
    data = bytearray()
    for y in range(out_h):
        row_taps = taps(y, HEIGHT, out_h)
        for x in range(out_w):
            acc = [0.0] * 4
            for j, w in row_taps:
                for c in range(4):
                    acc[c] += horizontal[j][x][c] * w
            alpha = channel(acc[3])
            if alpha == 0:
                data += bytes(4)
            else:
                s = 255 / acc[3]
                data += bytes((channel(acc[0] * s), channel(acc[1] * s), channel(acc[2] * s), alpha))
    return bytes(data)


def rows(data):
    return [[tuple(data[(y * WIDTH + x) * 4:(y * WIDTH + x) * 4 + 4]) for x in range(WIDTH)] for y in range(HEIGHT)]


opaque = make_input(with_alpha=False)
alpha = make_input(with_alpha=True)
with open("input-48x40.rgba", "wb") as f:
    f.write(opaque)
with open("input-alpha-48x40.rgba", "wb") as f:
    f.write(alpha)

magick(["-filter", "Catrom", "-resize", "20x17!"], "catrom-down-20x17.rgba")
magick(["-filter", "Catrom", "-resize", "100x90!"], "catrom-up-100x90.rgba")
magick(["-gaussian-blur", "0x2"], "gaussian-sigma2.rgba")
magick(["-gaussian-blur", "0x4"], "gaussian-sigma4.rgba")
magick(["-gaussian-blur", "0x12"], "gaussian-sigma12.rgba")

for name, source in (("exact", opaque), ("exact-alpha", alpha)):
    for w, h, kind in ((20, 17, "down"), (100, 90, "up")):
        with open(f"{name}-catrom-{kind}-{w}x{h}.rgba", "wb") as f:
            f.write(exact_resize(rows(source), w, h))
