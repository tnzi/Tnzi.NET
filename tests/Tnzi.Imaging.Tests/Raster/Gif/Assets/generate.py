#!/usr/bin/env python3
"""Regenerates the GIF decoder fixtures.

Two kinds of fixture:

* written by an independent encoder (Pillow or ImageMagick 6); the reference RGBA is the first frame as
  Pillow decodes it, with fully transparent pixels written as (0, 0, 0, 0);
* crafted here (a small GIF writer with its own LZW encoder) for what the other encoders do not write on
  demand: a chosen LZW minimum code size, local color tables, no color table at all, frames running past the
  logical screen, a zero screen size, a full code table without a clear code, streams without clear or end
  codes, a Graphic Control Extension separated from the image by other extensions, GIF87a. Each is built
  from a known index image, and that image (through its color table) is the reference.

The decoder follows Chromium (Skia's Wuffs-based GIF decoder) where the format leaves room for choice, since
the decoded pixels must match what a browser shows: the canvas grows to hold the first frame, an index past
the color table and every index of an image without one are opaque black, and the canvas outside the frame
is transparent.

Every fixture is also decoded with Pillow and ImageMagick and the comparison is printed. Expected
disagreements: a transparent pixel is (0, 0, 0, 0) (Pillow and ImageMagick keep the color table's RGB with
alpha 0), the canvas outside the first frame is transparent (they paint the background color), Pillow shows
an image without a color table as grayscale, and ImageMagick rejects an index past the table and an image
without a table.

Output in this directory: <name>.gif, <name>.rgba (raw RGBA) and fixtures.txt ("<name> <width> <height>").

Usage: python3 -I generate.py
"""

import io
import os
import random
import struct
import subprocess
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))


class BitWriter:
    def __init__(self):
        self.out = bytearray()
        self.acc = 0
        self.count = 0

    def write(self, code, size):
        self.acc |= code << self.count
        self.count += size
        while self.count >= 8:
            self.out.append(self.acc & 0xFF)
            self.acc >>= 8
            self.count -= 8

    def finish(self):
        if self.count:
            self.out.append(self.acc & 0xFF)
        return bytes(self.out)


def lzw(indices, min_code_size, initial_clear=True, end_code=True, clear_when_full=True):
    """GIF LZW (appendix F). clear_when_full=False keeps 12-bit codes and stops adding entries (deferred clear)."""
    clear = 1 << min_code_size
    end = clear + 1
    writer = BitWriter()

    def reset():
        return {(i,): i for i in range(clear)}, end + 1, min_code_size + 1

    table, next_code, size = reset()
    lzw.tables_filled = 0
    if initial_clear:
        writer.write(clear, size)
    w = ()
    for k in indices:
        wk = w + (k,)
        if wk in table:
            w = wk
            continue
        writer.write(table[w], size)
        if next_code < 4096:
            table[wk] = next_code
            next_code += 1
            if next_code > (1 << size) and size < 12:
                size += 1
            lzw.tables_filled += next_code == 4096
        elif clear_when_full:
            writer.write(clear, size)
            table, next_code, size = reset()
        w = (k,)
    if w:
        writer.write(table[w], size)
    if end_code:
        writer.write(end, size)
    return writer.finish()


def sub_blocks(data, block=255):
    out = bytearray()
    for i in range(0, len(data), block):
        chunk = data[i:i + block]
        out.append(len(chunk))
        out += chunk
    out.append(0)
    return bytes(out)


def table_bits(colors):
    n = 0
    while (2 << n) < len(colors):
        n += 1
    return n


def color_table(colors):
    n = table_bits(colors)
    padded = list(colors) + [(0, 0, 0)] * ((2 << n) - len(colors))
    return b"".join(bytes(c) for c in padded), n


def interlace_order(height):
    return list(range(0, height, 8)) + list(range(4, height, 8)) + list(range(2, height, 4)) + list(range(1, height, 2))


def gif(screen, frames, global_colors=None, version=b"GIF89a", extensions=b""):
    out = bytearray(version)
    packed = 0
    gct = b""
    if global_colors is not None:
        gct, n = color_table(global_colors)
        packed = 0x80 | 0x70 | n
    out += struct.pack("<HHBBB", screen[0], screen[1], packed, 0, 0) + gct
    out += extensions
    for f in frames:
        if f.get("transparent") is not None:
            out += bytes([0x21, 0xF9, 4, 0x01 | (f.get("disposal", 0) << 2), 10, 0, f["transparent"], 0])
        out += f.get("extensions_before_image", b"")
        lct = b""
        packed = 0x40 if f.get("interlace") else 0
        if f.get("local_colors") is not None:
            lct, n = color_table(f["local_colors"])
            packed |= 0x80 | n
        out += bytes([0x2C]) + struct.pack("<HHHHB", f["left"], f["top"], f["w"], f["h"], packed) + lct
        rows = interlace_order(f["h"]) if f.get("interlace") else range(f["h"])
        stream = [f["indices"][y * f["w"] + x] for y in rows for x in range(f["w"])]
        data = f.get("data") or lzw(stream, f["min_code_size"], **f.get("lzw", {}))
        out += bytes([f["min_code_size"]]) + sub_blocks(data, f.get("block", 255))
    out += b"\x3B"
    return bytes(out)


def canvas_size(screen, frame):
    """The logical screen, grown to hold the first frame (as Chromium, Pillow and ImageMagick show it)."""
    return max(screen[0], frame["left"] + frame["w"]), max(screen[1], frame["top"] + frame["h"])


def render(screen, frame, colors, transparent=None, written=None):
    """The decoder's reference: a transparent canvas with the first frame's pixels on it.

    An index past the color table, or any index when there is no color table, is opaque black (Chromium).
    """
    width, height = canvas_size(screen, frame)
    canvas = [(0, 0, 0, 0)] * (width * height)
    count = frame["w"] * frame["h"] if written is None else written
    rows = interlace_order(frame["h"]) if frame.get("interlace") else list(range(frame["h"]))
    for n in range(count):
        y = frame["top"] + rows[n // frame["w"]]
        x = frame["left"] + n % frame["w"]
        if x >= width or y >= height:
            continue
        index = frame["indices"][rows[n // frame["w"]] * frame["w"] + n % frame["w"]]
        if index == transparent:
            canvas[y * width + x] = (0, 0, 0, 0)
        elif colors is None or index >= len(colors):
            canvas[y * width + x] = (0, 0, 0, 255)
        else:
            canvas[y * width + x] = tuple(colors[index]) + (255,)
    return b"".join(bytes(p) for p in canvas)


def report(name, expected):
    path = os.path.join(HERE, name + ".gif")
    try:
        pil = Image.open(path).convert("RGBA").tobytes()
        pil_note = "same" if pil == expected else "differs at %d bytes" % sum(1 for a, b in zip(pil, expected) if a != b)
    except Exception as e:  # noqa: BLE001 - only reported
        pil_note = "error: %s" % e
    im = subprocess.run(["convert", path + "[0]", "-depth", "8", "rgba:-"], capture_output=True)
    if im.returncode != 0:
        im_note = "error"
    else:
        im_note = "same" if im.stdout == expected else "differs at %d bytes" % sum(1 for a, b in zip(im.stdout, expected) if a != b)
    print("%-28s Pillow: %-24s ImageMagick: %s" % (name, pil_note, im_note))


def write(name, data, size, expected, manifest):
    with open(os.path.join(HERE, name + ".gif"), "wb") as f:
        f.write(data)
    with open(os.path.join(HERE, name + ".rgba"), "wb") as f:
        f.write(expected)
    manifest.append("%s %d %d" % (name, size[0], size[1]))
    report(name, expected)


def transparent_as_zero(rgba):
    """Pillow keeps the color table's RGB under alpha 0; the decoder writes fully transparent (0, 0, 0, 0)."""
    out = bytearray(rgba)
    for i in range(0, len(out), 4):
        if out[i + 3] == 0:
            out[i:i + 3] = b"\0\0\0"
    return bytes(out)


def written_by_pillow(name, image, manifest, **save):
    buffer = io.BytesIO()
    image.save(buffer, format="GIF", **save)
    data = buffer.getvalue()
    reference = transparent_as_zero(Image.open(io.BytesIO(data)).convert("RGBA").tobytes())
    write(name, data, image.size, reference, manifest)


def written_by_magick(name, args, manifest, coder="GIF"):
    path = os.path.join(HERE, name + ".gif")
    subprocess.run(["convert", *args, coder + ":" + path], check=True)
    with open(path, "rb") as f:
        data = f.read()
    first = Image.open(path)
    write(name, data, first.size, transparent_as_zero(first.convert("RGBA").tobytes()), manifest)


def random_indices(count, colors, seed, runs=False):
    rng = random.Random(seed)
    out = []
    while len(out) < count:
        out += [rng.randrange(colors)] * (rng.randrange(1, 12) if runs else 1)
    return out[:count]


def random_colors(count, seed):
    rng = random.Random(seed)
    return [(rng.randrange(256), rng.randrange(256), rng.randrange(256)) for _ in range(count)]


def main():
    manifest = []

    # --- independent encoders
    rng = random.Random(1)
    photo = Image.frombytes("RGB", (21, 13), bytes(rng.randrange(256) for _ in range(21 * 13 * 3)))
    written_by_pillow("pillow-global-256", photo.quantize(256), manifest)
    frames = [Image.new("P", (17, 11), i) for i in range(3)]
    for i, f in enumerate(frames):
        f.putpalette([v for c in random_colors(8, 10 + i) for v in c])
        f.putdata(random_indices(17 * 11, 8, 20 + i, runs=True))
    written_by_pillow("pillow-animated", frames[0], manifest, save_all=True, append_images=frames[1:], duration=50, loop=0)
    alpha = Image.new("RGBA", (15, 9))
    alpha.putdata([(x * 17, y * 28, 128, 0 if (x + y) % 3 == 0 else 255) for y in range(9) for x in range(15)])
    written_by_pillow("pillow-transparent", alpha, manifest)
    written_by_magick("magick-interlaced", ["-seed", "1", "-size", "19x23", "plasma:", "-colors", "64", "-interlace", "GIF"], manifest)
    written_by_magick("magick-gif87a", ["-size", "11x7", "gradient:red-blue", "-colors", "16"], manifest, coder="GIF87")

    # --- crafted: LZW minimum code sizes 2, 3, 5 and 7 with long runs (KwKwK) and a global table
    for min_code_size, size in ((2, (16, 9)), (3, (23, 5)), (5, (9, 31)), (7, (40, 3))):
        colors = random_colors(1 << min_code_size, min_code_size)
        frame = dict(left=0, top=0, w=size[0], h=size[1], min_code_size=min_code_size,
                     indices=random_indices(size[0] * size[1], len(colors), min_code_size, runs=True))
        write("crafted-mincode%d" % min_code_size, gif(size, [frame], colors), size, render(size, frame, colors), manifest)

    # local color table overriding a global one, interlaced, 13 rows (every interlace pass is partial)
    global_colors = random_colors(4, 40)
    local_colors = random_colors(16, 41)
    frame = dict(left=0, top=0, w=10, h=13, min_code_size=4, interlace=True, local_colors=local_colors,
                 indices=random_indices(130, 16, 42))
    write("crafted-local-interlaced", gif((10, 13), [frame], global_colors), (10, 13), render((10, 13), frame, local_colors), manifest)

    # transparency from a GCE that is followed by a comment and an application extension before the image
    colors = random_colors(8, 50)
    frame = dict(left=0, top=0, w=12, h=6, min_code_size=3, transparent=5, indices=random_indices(72, 8, 51),
                 extensions_before_image=b"\x21\xFE\x05hello\x00\x21\xFF\x0BNETSCAPE2.0\x03\x01\x00\x00\x00")
    write("crafted-transparent-gce", gif((12, 6), [frame], colors), (12, 6), render((12, 6), frame, colors, transparent=5), manifest)

    # a frame running past the screen's right and bottom edges: the canvas grows to 14x9, the rest is transparent
    colors = random_colors(4, 60)
    frame = dict(left=5, top=3, w=9, h=6, min_code_size=2, indices=random_indices(54, 4, 61))
    write("crafted-frame-past-screen", gif((10, 7), [frame], colors), (14, 9), render((10, 7), frame, colors), manifest)

    # a zero logical screen size: the canvas is the frame's extent
    colors = random_colors(4, 70)
    frame = dict(left=2, top=1, w=6, h=4, min_code_size=2, indices=random_indices(24, 4, 71))
    write("crafted-zero-screen", gif((0, 0), [frame], colors), (8, 5), render((8, 5), frame, colors), manifest)

    # no color table at all: every index is opaque black
    frame = dict(left=0, top=0, w=16, h=16, min_code_size=8, indices=list(range(256)))
    write("crafted-no-color-table", gif((16, 16), [frame]), (16, 16), render((16, 16), frame, None), manifest)

    # indices past a 4-entry table: opaque black
    colors = random_colors(4, 80)
    frame = dict(left=0, top=0, w=8, h=2, min_code_size=3, indices=[0, 1, 2, 3, 4, 5, 6, 7] * 2)
    write("crafted-index-past-table", gif((8, 2), [frame], colors), (8, 2), render((8, 2), frame, colors), manifest)

    # 96x64 noise with 256 colors: the code table fills up and the encoder keeps going without a clear code
    colors = random_colors(256, 90)
    frame = dict(left=0, top=0, w=96, h=64, min_code_size=8, indices=random_indices(96 * 64, 256, 91),
                 lzw=dict(clear_when_full=False))
    write("crafted-deferred-clear", gif((96, 64), [frame], colors), (96, 64), render((96, 64), frame, colors), manifest)
    assert lzw.tables_filled == 1, "the deferred-clear fixture must fill the code table"

    # the same picture with a clear code every time the table fills, in 1-byte sub-blocks
    frame = dict(frame, lzw=dict(clear_when_full=True), block=1)
    write("crafted-clear-when-full", gif((96, 64), [frame], colors), (96, 64), render((96, 64), frame, colors), manifest)
    assert lzw.tables_filled >= 1, "the clear-when-full fixture must fill the code table"

    # a stream with neither an initial clear code nor an end code
    colors = random_colors(8, 100)
    frame = dict(left=0, top=0, w=11, h=7, min_code_size=3, indices=random_indices(77, 8, 101),
                 lzw=dict(initial_clear=False, end_code=False))
    write("crafted-no-clear-no-end", gif((11, 7), [frame], colors), (11, 7), render((11, 7), frame, colors), manifest)

    # GIF87a with a local table only
    local_colors = random_colors(2, 110)
    frame = dict(left=0, top=0, w=9, h=9, min_code_size=2, local_colors=local_colors, indices=[(x + y) % 2 for y in range(9) for x in range(9)])
    write("crafted-gif87a-local", gif((9, 9), [frame], version=b"GIF87a"), (9, 9), render((9, 9), frame, local_colors), manifest)

    # animation: only the first frame is decoded; the second (disposal, offset, own table) must not show
    colors = random_colors(4, 120)
    first = dict(left=0, top=0, w=6, h=5, min_code_size=2, transparent=0, indices=random_indices(30, 4, 121))
    second = dict(left=1, top=1, w=4, h=3, min_code_size=2, local_colors=random_colors(4, 122), indices=[1] * 12)
    write("crafted-animated-first-frame", gif((6, 5), [first, second], colors), (6, 5), render((6, 5), first, colors, transparent=0), manifest)

    with open(os.path.join(HERE, "fixtures.txt"), "w") as f:
        f.write("\n".join(manifest) + "\n")


if __name__ == "__main__":
    sys.exit(main())
