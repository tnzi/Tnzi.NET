#!/usr/bin/env python3
"""Regenerates the BMP decoder fixtures.

Two kinds of fixture:

* written by an independent encoder (Pillow or ImageMagick 6); the reference RGBA is what Pillow decodes;
* crafted here byte by byte for the variants no available encoder writes (RLE4, deltas, top-down, every
  header size, BI_ALPHABITFIELDS, arbitrary mask widths, short palettes). Each is built from a known RGBA
  image, and that image is the reference.

The decoder follows Chromium where the formats leave room for choice, since the decoded pixels must match
what a browser shows: mask channels narrower than 8 bits scale as round(v * 255 / max) and wider ones keep
their top 8 bits; the alpha mask of a V3+ header applies whatever the compression, and alpha values are used
as they are (all zero means fully transparent); the reserved byte of 32-bit BI_RGB under a 40-byte header is
not alpha; pixels an RLE stream never writes are opaque black.

Every fixture is also decoded with Pillow and ImageMagick and the result is printed next to the reference,
so a disagreement is visible when the script runs. Expected disagreements: 5- and 6-bit channels differ by
at most 1 from ImageMagick and Pillow and 1-, 2- and 4-bit channels by more (ImageMagick shifts 4-bit values
left instead of multiplying by 17); ImageMagick reads the reserved byte of 32-bit BI_RGB as alpha; an index
past a short palette is black (ImageMagick rejects the file); both ignore a V4 alpha mask under BI_RGB. Gaps: Pillow reads neither V2 nor V3 headers and
ImageMagick misreads V2; neither reads BI_ALPHABITFIELDS or an RLE stream with a delta that ends early; on the
RLE4 fixture Pillow disagrees with ImageMagick, which matches the reference.

Output in this directory: <name>.bmp, <name>.rgba (raw RGBA, 8 bits per channel) and fixtures.txt
("<name> <width> <height>").

Usage: python3 -I generate.py
"""

import io
import os
import random
import shutil
import struct
import subprocess
import sys
import tempfile

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))

BI_RGB, BI_RLE8, BI_RLE4, BI_BITFIELDS, BI_ALPHABITFIELDS = 0, 1, 2, 3, 6


def noise_image(width, height, seed, alpha=False):
    rng = random.Random(seed)
    pixels = []
    for y in range(height):
        for x in range(width):
            a = (x * 255 // max(1, width - 1)) if alpha else 255
            pixels.append((rng.randrange(256), (x * 19) & 255, (y * 37) & 255, a))
    return pixels


def palette_image(width, height, colors, seed):
    rng = random.Random(seed)
    palette = [(rng.randrange(256), rng.randrange(256), rng.randrange(256)) for _ in range(colors)]
    indices = [rng.randrange(colors) for _ in range(width * height)]
    return palette, indices


def rgba_bytes(pixels):
    return b"".join(bytes(p) for p in pixels)


def info_header(size, width, height, bit_count, compression, image_size=0, colors_used=0, masks=None, cs_type=0x73524742):
    """BITMAPINFOHEADER (40) or V2 (52), V3 (56), V4 (108), V5 (124) with the masks inside the header."""
    header = struct.pack("<IiiHHIIiiII", size, width, height, 1, bit_count, compression, image_size, 2835, 2835, colors_used, 0)
    if size >= 52:
        r, g, b, a = (masks or (0, 0, 0, 0))
        header += struct.pack("<III", r, g, b)
        if size >= 56:
            header += struct.pack("<I", a)
        if size >= 108:
            header += struct.pack("<I", cs_type) + bytes(36) + bytes(12)
        if size >= 124:
            header += struct.pack("<IIII", 4, 0, 0, 0)  # LCS_GM_IMAGES, no profile
    assert len(header) == size, (size, len(header))
    return header


def bmp_file(header, extra, palette, pixel_data, offset=None):
    """File header + information header + masks after a 40-byte header + palette + pixel data."""
    body = header + extra + palette
    pixel_offset = 14 + len(body) if offset is None else offset
    padding = bytes(max(0, pixel_offset - 14 - len(body)))
    data = body + padding + pixel_data
    return b"BM" + struct.pack("<IHHI", 14 + len(data), 0, 0, pixel_offset) + data


def quad_palette(palette):
    return b"".join(struct.pack("<BBBB", b, g, r, 0) for (r, g, b) in palette)


def rows(width, height, row_bytes, top_down=False):
    """Yields (stored row number, y in the image) in file order."""
    for stored in range(height):
        yield stored, stored if top_down else height - 1 - stored


def pad(row):
    return row + bytes((-len(row)) % 4)


def pack_indexed(indices, width, height, bit_count, top_down=False):
    data = b""
    for _, y in rows(width, height, 0, top_down):
        bits = "".join(format(indices[y * width + x], "0%db" % bit_count) for x in range(width))
        bits += "0" * ((-len(bits)) % 8)
        data += pad(bytes(int(bits[i:i + 8], 2) for i in range(0, len(bits), 8)))
    return data


def scale(value, bits):
    if bits == 0:
        return 0
    if bits >= 8:
        return value >> (bits - 8)
    return (value * 255 + ((1 << bits) - 1) // 2) // ((1 << bits) - 1)


def mask_info(mask):
    if mask == 0:
        return 0, 0
    shift = (mask & -mask).bit_length() - 1
    return shift, bin(mask).count("1")


def pack_masked(pixels, width, height, bit_count, masks, top_down=False):
    """Packs RGBA pixels with the given masks; returns the pixel data and the RGBA a decoder must produce."""
    expected = []
    data = b""
    infos = [mask_info(m) for m in masks]
    decoded = [None] * (width * height)
    for _, y in rows(width, height, 0, top_down):
        row = b""
        for x in range(width):
            channels = pixels[y * width + x]
            value = 0
            out = []
            for channel, (shift, bits) in zip(channels, infos):
                q = channel >> (8 - bits) if 0 < bits <= 8 else (channel * ((1 << bits) - 1) // 255 if bits else 0)
                value |= q << shift
                out.append(scale(q, bits))
            if infos[3][1] == 0:
                out[3] = 255
            decoded[y * width + x] = tuple(out)
            row += struct.pack("<H" if bit_count == 16 else "<I", value)
        data += pad(row)
    return data, decoded


def rle_encode_rows(indices, width, height, four_bit):
    """A simple RLE8 / RLE4 encoder: encoded runs for repeats, absolute runs otherwise, EOL per row, EOB."""
    out = bytearray()
    for y in range(height - 1, -1, -1):
        row = indices[y * width:(y + 1) * width]
        x = 0
        while x < width:
            run = 1
            while x + run < width and run < 255 and row[x + run] == row[x]:
                run += 1
            if run >= 3 or width - x < 3:
                value = (row[x] << 4) | row[x] if four_bit else row[x]
                out += bytes([run, value])
                x += run
            else:
                n = min(255, width - x)
                literal = row[x:x + n]
                if four_bit:
                    packed = bytes(((literal[i] << 4) | (literal[i + 1] if i + 1 < n else 0)) for i in range(0, n, 2))
                else:
                    packed = bytes(literal)
                out += bytes([0, n]) + packed + bytes(len(packed) % 2)
                x += n
        out += bytes([0, 0])
    out += bytes([0, 1])
    return bytes(out)


def write(name, data, width, height, expected_rgba, manifest):
    with open(os.path.join(HERE, name + ".bmp"), "wb") as f:
        f.write(data)
    with open(os.path.join(HERE, name + ".rgba"), "wb") as f:
        f.write(expected_rgba)
    manifest.append("%s %d %d" % (name, width, height))
    report(name, expected_rgba)


def report(name, expected):
    path = os.path.join(HERE, name + ".bmp")
    try:
        pil = Image.open(path).convert("RGBA").tobytes()
        pil_note = "same" if pil == expected else "differs at %d bytes" % sum(1 for a, b in zip(pil, expected) if a != b)
    except Exception as e:  # noqa: BLE001 - only reported
        pil_note = "error: %s" % e
    im = subprocess.run(["convert", path, "-depth", "8", "rgba:-"], capture_output=True)
    if im.returncode != 0:
        im_note = "error"
    else:
        im_note = "same" if im.stdout == expected else "differs at %d bytes" % sum(1 for a, b in zip(im.stdout, expected) if a != b)
    print("%-22s Pillow: %-24s ImageMagick: %s" % (name, pil_note, im_note))


def pillow_written(name, image, manifest, **save):
    buffer = io.BytesIO()
    image.save(buffer, format="BMP", **save)
    data = buffer.getvalue()
    reference = Image.open(io.BytesIO(data)).convert("RGBA").tobytes()
    write(name, data, image.width, image.height, reference, manifest)


def magick_written(name, source_png, manifest, *args):
    path = os.path.join(HERE, name + ".bmp")
    subprocess.run(["convert", source_png, *args, path], check=True)
    with open(path, "rb") as f:
        data = f.read()
    reference = Image.open(path).convert("RGBA").tobytes()
    width, height = Image.open(source_png).size
    write(name, data, width, height, reference, manifest)


def main():
    manifest = []
    work = tempfile.mkdtemp()

    # --- written by Pillow
    rgb = Image.frombytes("RGBA", (13, 7), rgba_bytes(noise_image(13, 7, 1))).convert("RGB")
    pillow_written("pillow-rgb24", rgb, manifest)
    pillow_written("pillow-gray8", rgb.convert("L"), manifest)
    pillow_written("pillow-pal8", rgb.convert("P", palette=Image.Palette.ADAPTIVE, colors=200), manifest)
    pillow_written("pillow-mono1", Image.frombytes("RGBA", (19, 9), rgba_bytes(noise_image(19, 9, 2))).convert("1"), manifest)

    # --- written by ImageMagick
    source = os.path.join(work, "source.png")
    Image.frombytes("RGBA", (13, 7), rgba_bytes(noise_image(13, 7, 3))).convert("RGB").save(source)
    source_alpha = os.path.join(work, "source-alpha.png")
    Image.frombytes("RGBA", (13, 7), rgba_bytes(noise_image(13, 7, 4, alpha=True))).save(source_alpha)
    source_pal = os.path.join(work, "source-pal.png")
    stripes = Image.new("P", (29, 11))
    stripes.putpalette([v for i in range(16) for v in ((i * 16) & 255, (255 - i * 16) & 255, (i * 50) & 255)])
    stripes.putdata([(x // 4 + y // 3) % 16 for y in range(11) for x in range(29)])
    stripes.save(source_pal)

    source_256 = os.path.join(work, "source-256.png")
    Image.frombytes("RGBA", (17, 9), rgba_bytes(noise_image(17, 9, 9))).convert("RGB").quantize(200).save(source_256)

    magick_written("magick-v5-rgb24", source, manifest, "-type", "TrueColor")
    magick_written("magick-core24", source, manifest, "-type", "TrueColor", "-define", "bmp:format=bmp2")
    magick_written("magick-core8", source_256, manifest, "-type", "Palette", "-define", "bmp:format=bmp2")
    magick_written("magick-core4", source_pal, manifest, "-type", "Palette", "-define", "bmp:format=bmp2")
    magick_written("magick-pal4", source_pal, manifest, "-type", "Palette", "-colors", "16", "-define", "bmp:format=bmp3")
    magick_written("magick-pal8", source_256, manifest, "-type", "Palette", "-compress", "None", "-define", "bmp:format=bmp3")
    magick_written("magick-rle8", source_pal, manifest, "-type", "Palette", "-compress", "RLE", "-define", "bmp:format=bmp3")
    magick_written("magick-v5-argb8888", source_alpha, manifest, "-define", "bmp:subtype=ARGB8888")

    # --- crafted
    width, height = 13, 7
    pixels = noise_image(width, height, 5, alpha=True)
    opaque = [(r, g, b, 255) for (r, g, b, _) in pixels]

    # 24-bit top-down
    data = b"".join(pad(b"".join(bytes((b, g, r)) for (r, g, b, _) in opaque[y * width:(y + 1) * width])) for y in range(height))
    write("crafted-rgb24-topdown", bmp_file(info_header(40, width, -height, 24, BI_RGB), b"", b"", data), width, height, rgba_bytes(opaque), manifest)

    # 32-bit BI_RGB with garbage in the reserved byte: opaque
    data = b"".join(b"".join(bytes((b, g, r, 0x5A)) for (r, g, b, _) in opaque[y * width:(y + 1) * width]) for y in range(height - 1, -1, -1))
    write("crafted-rgb32", bmp_file(info_header(40, width, height, 32, BI_RGB), b"", b"", data), width, height, rgba_bytes(opaque), manifest)

    # 16-bit BI_RGB: default 5-5-5
    data, expected = pack_masked(opaque, width, height, 16, (0x7C00, 0x03E0, 0x001F, 0))
    write("crafted-rgb16-555", bmp_file(info_header(40, width, height, 16, BI_RGB), b"", b"", data), width, height, rgba_bytes(expected), manifest)

    # 16-bit BI_BITFIELDS 5-6-5 after a 40-byte header
    masks = (0xF800, 0x07E0, 0x001F, 0)
    data, expected = pack_masked(opaque, width, height, 16, masks)
    write("crafted-bitfields16-565", bmp_file(info_header(40, width, height, 16, BI_BITFIELDS), struct.pack("<III", *masks[:3]), b"", data), width, height, rgba_bytes(expected), manifest)

    # V2 (52) header, 16-bit 4-4-4 masks inside the header
    masks = (0x0F00, 0x00F0, 0x000F, 0)
    data, expected = pack_masked(opaque, width, height, 16, masks)
    write("crafted-v2-bitfields16-444", bmp_file(info_header(52, width, height, 16, BI_BITFIELDS, masks=masks), b"", b"", data), width, height, rgba_bytes(expected), manifest)

    # V3 (56) header, 32-bit with an alpha mask
    masks = (0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000)
    data, expected = pack_masked(pixels, width, height, 32, masks)
    write("crafted-v3-bitfields32-alpha", bmp_file(info_header(56, width, height, 32, BI_BITFIELDS, masks=masks), b"", b"", data), width, height, rgba_bytes(expected), manifest)

    # V4 (108) header, 16-bit 1-5-5-5 with alpha
    masks = (0x7C00, 0x03E0, 0x001F, 0x8000)
    data, expected = pack_masked(pixels, width, height, 16, masks)
    write("crafted-v4-bitfields16-1555", bmp_file(info_header(108, width, height, 16, BI_BITFIELDS, masks=masks), b"", b"", data), width, height, rgba_bytes(expected), manifest)

    # V5 (124) header, 32-bit 10-10-10-2 (mask widths above 8 bits)
    masks = (0x3FF00000, 0x000FFC00, 0x000003FF, 0xC0000000)
    data, expected = pack_masked(pixels, width, height, 32, masks)
    write("crafted-v5-bitfields32-1010102", bmp_file(info_header(124, width, height, 32, BI_BITFIELDS, masks=masks), b"", b"", data), width, height, rgba_bytes(expected), manifest)

    # V5 header, 32-bit BI_BITFIELDS with a zero alpha mask: opaque
    masks = (0x0000FF00, 0x00FF0000, 0xFF000000, 0)
    data, expected = pack_masked(pixels, width, height, 32, masks)
    write("crafted-v5-bitfields32-noalpha", bmp_file(info_header(124, width, height, 32, BI_BITFIELDS, masks=masks), b"", b"", data), width, height, rgba_bytes(expected), manifest)

    # V4 (108) header, 32-bit BI_RGB: the R/G/B masks in the header are ignored but its alpha mask applies
    masks = (0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000)
    data, expected = pack_masked(pixels, width, height, 32, masks)
    write("crafted-v4-rgb32-alpha", bmp_file(info_header(108, width, height, 32, BI_RGB, masks=(0x000000FF, 0x0000FF00, 0x00FF0000, 0xFF000000)), b"", b"", data), width, height, rgba_bytes(expected), manifest)

    # V5 header, 32-bit with an alpha mask and every alpha value zero: fully transparent, as Chromium shows it
    zero_alpha = [(r, g, b, 0) for (r, g, b, _) in pixels]
    data, expected = pack_masked(zero_alpha, width, height, 32, masks)
    write("crafted-v5-alpha-all-zero", bmp_file(info_header(124, width, height, 32, BI_BITFIELDS, masks=masks), b"", b"", data), width, height, rgba_bytes(expected), manifest)

    # BI_ALPHABITFIELDS after a 40-byte header: four masks follow the header
    masks = (0x000000FF, 0x0000FF00, 0x00FF0000, 0xFF000000)
    data, expected = pack_masked(pixels, width, height, 32, masks)
    write("crafted-alphabitfields32", bmp_file(info_header(40, width, height, 32, BI_ALPHABITFIELDS), struct.pack("<IIII", *masks), b"", data), width, height, rgba_bytes(expected), manifest)

    # 4-bit BI_RGB, odd width (row padding inside the last byte and to 4 bytes)
    palette, indices = palette_image(15, 6, 16, 6)
    expected = rgba_bytes([palette[i] + (255,) for i in indices])
    write("crafted-pal4", bmp_file(info_header(40, 15, 6, 4, BI_RGB), b"", quad_palette(palette), pack_indexed(indices, 15, 6, 4)), 15, 6, expected, manifest)

    # 8-bit with a 5-entry palette (biClrUsed = 5) and indices past it: black
    palette, indices = palette_image(9, 5, 8, 7)
    short = palette[:5]
    expected = rgba_bytes([(short[i] if i < 5 else (0, 0, 0)) + (255,) for i in indices])
    write("crafted-pal8-short-palette", bmp_file(info_header(40, 9, 5, 8, BI_RGB, colors_used=5), b"", quad_palette(short), pack_indexed(indices, 9, 5, 8)), 9, 5, expected, manifest)

    # 1-bit with the OS/2 core header (3-byte palette entries)
    palette = [(200, 30, 10), (5, 90, 250)]
    indices = [(x * y + x) % 2 for y in range(5) for x in range(21)]
    core = struct.pack("<IHHHH", 12, 21, 5, 1, 1)
    triples = b"".join(bytes((b, g, r)) for (r, g, b) in palette)
    write("crafted-core1", bmp_file(core, b"", triples, pack_indexed(indices, 21, 5, 1)), 21, 5, rgba_bytes([palette[i] + (255,) for i in indices]), manifest)

    # RLE8 and RLE4 produced by the encoder above
    palette, indices = palette_image(23, 9, 16, 8)
    runs = [indices[(y * 23) + (x // 5) * 5] if y % 2 else indices[y * 23 + x] for y in range(9) for x in range(23)]
    expected = rgba_bytes([palette[i] + (255,) for i in runs])
    stream = rle_encode_rows(runs, 23, 9, False)
    write("crafted-rle8", bmp_file(info_header(40, 23, 9, 8, BI_RLE8, image_size=len(stream), colors_used=len(palette)), b"", quad_palette(palette), stream), 23, 9, expected, manifest)
    stream = rle_encode_rows(runs, 23, 9, True)
    write("crafted-rle4", bmp_file(info_header(40, 23, 9, 4, BI_RLE4, image_size=len(stream), colors_used=len(palette)), b"", quad_palette(palette), stream), 23, 9, expected, manifest)

    # RLE8 with a delta and an early end of bitmap: skipped pixels are opaque black
    palette = [(255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 255)]
    stream = bytes([
        4, 1,              # bottom row: 4 green
        0, 2, 2, 1,        # delta: right 2, up 1 -> (6, 1)
        2, 2,              # 2 blue at x = 6, 7 of row 1
        0, 0,              # end of line -> (0, 2)
        0, 3, 3, 0, 1, 0,  # absolute run of 3: white, red, green (+1 pad byte)
        0, 1,              # end of bitmap: rows 3 and 4 never written
    ])
    expected = [(0, 0, 0, 255)] * (8 * 5)

    def put(x, y_from_bottom, index):
        expected[(4 - y_from_bottom) * 8 + x] = palette[index] + (255,)

    for x in range(4):
        put(x, 0, 1)
    put(6, 1, 2)
    put(7, 1, 2)
    put(0, 2, 3)
    put(1, 2, 0)
    put(2, 2, 1)
    write("crafted-rle8-delta", bmp_file(info_header(40, 8, 5, 8, BI_RLE8, image_size=len(stream), colors_used=len(palette)), b"", quad_palette(palette), stream), 8, 5, rgba_bytes(expected), manifest)

    with open(os.path.join(HERE, "fixtures.txt"), "w") as f:
        f.write("\n".join(manifest) + "\n")
    shutil.rmtree(work)


if __name__ == "__main__":
    sys.exit(main())
