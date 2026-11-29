#!/usr/bin/env python3
"""Regenerates the JPEG decoder fixtures in this directory.

Every fixture is written by libjpeg-turbo (its cjpeg / jpegtran tools, or the libjpeg API through
jpegfixture.c for the variants cjpeg cannot produce), and every reference dump <name>.rgba is the image
as decoded by Pillow (built against libjpeg-turbo): raw RGBA bytes, row by row. The truncated files are
the exception: their references come from libjpeg-turbo with interblock smoothing turned off (see
jpegfixture.c), because the decoder under test leaves missing coefficients at zero.

Requirements:
  - Pillow built with libjpeg-turbo (python3 -c "from PIL import features; print(features.version('libjpeg_turbo'))")
  - libjpeg-turbo 2.1 command-line tools cjpeg and jpegtran, and jpegfixture built from jpegfixture.c
    (see the build line at the top of jpegfixture.c), all in one directory given as the first argument
    or on PATH.

Usage: python3 generate.py [tools-directory]
"""

import io
import os
import random
import struct
import subprocess
import sys
import tempfile

from PIL import Image, ImageDraw, ImageOps

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = sys.argv[1] if len(sys.argv) > 1 else ""


def tool(name):
    return os.path.join(TOOLS, name) if TOOLS else name


def source(width, height, seed):
    """A small synthetic photo: smooth gradients, hard-edged shapes and a little noise."""
    rng = random.Random(seed)
    image = Image.new("RGB", (width, height))
    pixels = image.load()
    for y in range(height):
        for x in range(width):
            fx = x / max(1, width - 1)
            fy = y / max(1, height - 1)
            pixels[x, y] = (
                int(40 + 180 * fx),
                int(60 + 150 * fy),
                int(200 - 120 * fx * fy),
            )
    draw = ImageDraw.Draw(image)
    for _ in range(4):
        x0 = rng.randrange(-width // 4, width)
        y0 = rng.randrange(-height // 4, height)
        size = rng.randrange(max(2, width // 6), max(3, width // 2))
        color = (rng.randrange(256), rng.randrange(256), rng.randrange(256))
        draw.ellipse([x0, y0, x0 + size, y0 + size], fill=color)
    for _ in range(3):
        color = (rng.randrange(256), rng.randrange(256), rng.randrange(256))
        draw.line([rng.randrange(width), 0, rng.randrange(width), height - 1], fill=color, width=1)
    pixels = image.load()
    for y in range(height):
        for x in range(width):
            r, g, b = pixels[x, y]
            n = rng.randrange(-6, 7)
            pixels[x, y] = (max(0, min(255, r + n)), max(0, min(255, g + n)), max(0, min(255, b + n)))
    return image


def path(name):
    return os.path.join(HERE, name)


def write_reference(name, image=None):
    """Decodes the fixture with Pillow (libjpeg-turbo) and stores RGBA bytes next to it."""
    if image is None:
        image = Image.open(path(name))
        image.load()
    rgba = image.convert("RGBA")
    with open(path(os.path.splitext(name)[0] + ".rgba"), "wb") as f:
        f.write(rgba.tobytes())
    print(f"{name}: {rgba.size[0]}x{rgba.size[1]}, {os.path.getsize(path(name))} bytes")


def cjpeg(name, image, *args):
    with tempfile.TemporaryDirectory() as tmp:
        ppm = os.path.join(tmp, "in.ppm" if image.mode == "RGB" else "in.pgm")
        image.save(ppm)
        subprocess.run([tool("cjpeg"), *args, "-outfile", path(name), ppm], check=True)
    write_reference(name)


def jpegtran_scans(name, source_name, script):
    with tempfile.TemporaryDirectory() as tmp:
        scans = os.path.join(tmp, "scans.txt")
        with open(scans, "w") as f:
            f.write(script)
        subprocess.run([tool("jpegtran"), "-copy", "none", "-scans", scans, "-outfile", path(name), path(source_name)], check=True)
    write_reference(name)


def jpegfixture(name, mode, image, quality, data, *extra):
    with tempfile.TemporaryDirectory() as tmp:
        raw = os.path.join(tmp, "in.raw")
        with open(raw, "wb") as f:
            f.write(data)
        subprocess.run([tool("jpegfixture"), mode, str(image.size[0]), str(image.size[1]), str(quality), raw, path(name), *extra], check=True)


def adobe_cmyk_bytes(image):
    """Naive RGB -> CMYK, stored the way Adobe applications store it in JPEG: inverted (255 = no ink)."""
    out = bytearray()
    for r, g, b in image.getdata():
        c, m, y = 255 - r, 255 - g, 255 - b
        k = min(c, m, y)
        if k == 255:
            c = m = y = 0
        else:
            c = (c - k) * 255 // (255 - k)
            m = (m - k) * 255 // (255 - k)
            y = (y - k) * 255 // (255 - k)
        out += bytes((255 - c, 255 - m, 255 - y, 255 - k))
    return bytes(out)


def segments(data):
    """Splits a JPEG into (marker, bytes-including-marker) up to the first SOS; returns them and the rest."""
    assert data[:2] == b"\xff\xd8"
    out = []
    pos = 2
    while True:
        marker = data[pos + 1]
        length = struct.unpack(">H", data[pos + 2:pos + 4])[0]
        if marker == 0xDA:
            return out, data[pos:]
        out.append((marker, data[pos:pos + 2 + length]))
        pos += 2 + length


def exif_app1(orientation, little_endian):
    """An APP1 Exif segment whose IFD0 holds only the Orientation tag."""
    e = "<" if little_endian else ">"
    tiff = (b"II" if little_endian else b"MM") + struct.pack(e + "HI", 42, 8)
    tiff += struct.pack(e + "H", 1)
    tiff += struct.pack(e + "HHI", 0x0112, 3, 1) + struct.pack(e + "HH", orientation, 0)
    tiff += struct.pack(e + "I", 0)
    payload = b"Exif\x00\x00" + tiff
    return b"\xff\xe1" + struct.pack(">H", len(payload) + 2) + payload


def main():
    base = source(61, 45, 1)

    # Baseline chroma subsampling variants (cjpeg -sample gives the luma factors; chroma is 1x1)
    cjpeg("baseline-444.jpg", base, "-quality", "88", "-sample", "1x1")
    cjpeg("baseline-422.jpg", base, "-quality", "88", "-sample", "2x1")
    cjpeg("baseline-420.jpg", base, "-quality", "88", "-sample", "2x2")
    cjpeg("baseline-440.jpg", base, "-quality", "88", "-sample", "1x2")
    cjpeg("baseline-411.jpg", base, "-quality", "88", "-sample", "4x1")
    cjpeg("baseline-32.jpg", base, "-quality", "88", "-sample", "3x2")
    cjpeg("baseline-42.jpg", base, "-quality", "88", "-sample", "4x2")
    cjpeg("baseline-mixed.jpg", base, "-quality", "88", "-sample", "2x2,2x1,1x2")

    # Sizes that are not multiples of the MCU
    cjpeg("baseline-1x1.jpg", source(1, 1, 2), "-quality", "90", "-sample", "2x2")
    cjpeg("baseline-17x9.jpg", source(17, 9, 3), "-quality", "90", "-sample", "2x2")
    cjpeg("baseline-33x17-422.jpg", source(33, 17, 4), "-quality", "90", "-sample", "2x1")

    cjpeg("gray.jpg", base.convert("L"), "-quality", "88")
    cjpeg("gray-7x5.jpg", source(7, 5, 5).convert("L"), "-quality", "88")

    # Restart intervals: every MCU row, and every three MCUs
    cjpeg("restart-rows.jpg", base, "-quality", "88", "-sample", "2x2", "-restart", "1")
    cjpeg("restart-mcus.jpg", base, "-quality", "88", "-sample", "1x1", "-restart", "3B")

    # 16-bit quantization tables force an extended (SOF1) frame
    with tempfile.TemporaryDirectory() as tmp:
        tables = os.path.join(tmp, "q16.txt")
        with open(tables, "w") as f:
            for slot in range(2):
                values = [min(1000, 2 + 5 * (i // 8 + i % 8) + (200 if i == 63 else 0) + 100 * slot) for i in range(64)]
                values[0] = 300 if slot == 0 else 260
                f.write(" ".join(str(v) for v in values) + "\n")
        cjpeg("qtable16.jpg", base, "-qtables", tables, "-sample", "2x2")

    # RGB without color transform: Adobe transform 0 and component ids 'R','G','B' ...
    cjpeg("rgb-adobe.jpg", base, "-quality", "88", "-rgb")
    # ... and the same file with the Adobe segment removed, so only the component ids say RGB
    with open(path("rgb-adobe.jpg"), "rb") as f:
        data = f.read()
    head, rest = segments(data)
    with open(path("rgb-ids.jpg"), "wb") as f:
        f.write(b"\xff\xd8" + b"".join(s for m, s in head if m != 0xEE) + rest)
    write_reference("rgb-ids.jpg")

    # CMYK and YCCK with the Adobe marker (inverted CMYK)
    cmyk = adobe_cmyk_bytes(base)
    jpegfixture("cmyk.jpg", "cmyk", base, 90, cmyk)
    write_reference("cmyk.jpg")
    jpegfixture("ycck.jpg", "ycck", base, 90, cmyk)
    write_reference("ycck.jpg")

    # Non-integral sampling ratios (Y 3x2, Cb 2x1, Cr 1x2): libjpeg cannot decode these, so the
    # reference is the source image itself (compared with a loose tolerance).
    raw_rgb = bytes(v for p in base.getdata() for v in p)
    jpegfixture("fractional.jpg", "raw", base, 95, raw_rgb, "3x2,2x1,1x2")
    with open(path("fractional.source.rgba"), "wb") as f:
        f.write(base.convert("RGBA").tobytes())
    print(f"fractional.jpg: {os.path.getsize(path('fractional.jpg'))} bytes")

    # Progressive: libjpeg's default scripts (color, grayscale), with restarts, and custom scripts
    cjpeg("progressive-420.jpg", base, "-quality", "88", "-sample", "2x2", "-progressive")
    cjpeg("progressive-gray.jpg", base.convert("L"), "-quality", "88", "-progressive")
    cjpeg("progressive-restart.jpg", base, "-quality", "88", "-sample", "1x1", "-progressive", "-restart", "2B")
    jpegtran_scans(
        "progressive-spectral.jpg",
        "baseline-420.jpg",
        "0: 0 0 0 0;\n1: 0 0 0 0;\n2: 0 0 0 0;\n0: 1 5 0 0;\n0: 6 63 0 0;\n1: 1 63 0 0;\n2: 1 63 0 0;\n")
    jpegtran_scans(
        "progressive-approx.jpg",
        "baseline-444.jpg",
        "0,1,2: 0 0 0 2;\n0: 1 2 0 3;\n0: 3 63 0 3;\n1: 1 63 0 1;\n2: 1 63 0 2;\n"
        "0,1,2: 0 0 2 1;\n0: 1 63 3 2;\n0: 1 63 2 1;\n2: 1 63 2 1;\n"
        "0,1,2: 0 0 1 0;\n0: 1 63 1 0;\n1: 1 63 1 0;\n2: 1 63 1 0;\n")

    # Exif orientations 1-8 on a non-square image; odd values little-endian, even big-endian.
    # The reference is Pillow's decode turned upright by ImageOps.exif_transpose.
    cjpeg("orientation-source.jpg", source(24, 16, 6), "-quality", "90", "-sample", "2x2")
    with open(path("orientation-source.jpg"), "rb") as f:
        data = f.read()
    os.remove(path("orientation-source.jpg"))
    os.remove(path("orientation-source.rgba"))
    for orientation in range(1, 9):
        name = f"orientation-{orientation}.jpg"
        with open(path(name), "wb") as f:
            f.write(data[:2] + exif_app1(orientation, orientation % 2 == 1) + data[2:])
        image = Image.open(path(name))
        image.load()
        write_reference(name, ImageOps.exif_transpose(image))

    # Truncated entropy-coded data: the rest of the image is decoded as if every missing coefficient
    # were zero (flat gray where nothing arrived). libjpeg does that too, except that for progressive
    # files it predicts missing AC coefficients from neighbouring blocks unless smoothing is off.
    for name, source_name, keep in (("truncated.jpg", "baseline-420.jpg", 0.6), ("truncated-progressive.jpg", "progressive-420.jpg", 0.55)):
        with open(path(source_name), "rb") as f:
            data = f.read()
        with open(path(name), "wb") as f:
            f.write(data[: int(len(data) * keep)])
        subprocess.run([tool("jpegfixture"), "decode", path(name), path(os.path.splitext(name)[0] + ".rgba")], check=True)
        print(f"{name}: {os.path.getsize(path(name))} bytes")


if __name__ == "__main__":
    main()
