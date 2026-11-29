#!/usr/bin/env python3
"""Generates the WebP test fixtures and their reference RGBA dumps.

Independent implementations only: libwebp through ImageMagick 6 (`convert`) and Pillow.
Every reference `.rgba` file is the reference decoder's output (8-bit RGBA, row-major).
Run from this directory: `python3 generate.py`. Needs ImageMagick 6 with WebP support and Pillow.
"""

import io
import random
import struct
import subprocess
import tempfile
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
WORK = Path(tempfile.mkdtemp(prefix="webp-fixtures-"))


def convert(*args):
    subprocess.run(["convert", *args], check=True)


def save_reference(webp: Path):
    """Reference decode by libwebp through Pillow (first frame for animations)."""
    with Image.open(webp) as im:
        im.seek(0)
        data = im.convert("RGBA").tobytes()
        size = im.size
    webp.with_suffix(".rgba").write_bytes(data)
    return size


def check_imagemagick_agrees(webp: Path):
    """ImageMagick (also libwebp) must decode still images to the same bytes."""
    out = WORK / (webp.stem + ".im.rgba")
    convert(str(webp), "-depth", "8", f"rgba:{out}")
    assert out.read_bytes() == webp.with_suffix(".rgba").read_bytes(), webp.name


def synthetic_rgba(width, height, seed):
    """Smooth gradients, a few shapes and noise, with a varying alpha channel."""
    rnd = random.Random(seed)
    im = Image.new("RGBA", (width, height))
    px = im.load()
    for y in range(height):
        for x in range(width):
            r = (x * 255) // max(1, width - 1)
            g = (y * 255) // max(1, height - 1)
            b = ((x + y) * 3 + rnd.randrange(0, 24)) & 0xFF
            a = 255 if (x // 8 + y // 8) % 3 else (x * 4 + y * 2) & 0xFF
            if (x - width // 2) ** 2 + (y - height // 2) ** 2 < (min(width, height) // 4) ** 2:
                r, g, b, a = 250, 40, 90, 200
            if x < 6:
                a = 0
            px[x, y] = (r, g, b, a)
    return im


def few_colors(width, height, count, seed):
    """An opaque or translucent image built from exactly `count` colors (forces color indexing)."""
    rnd = random.Random(seed)
    palette = [(rnd.randrange(256), rnd.randrange(256), rnd.randrange(256), rnd.choice([255, 255, 128, 0])) for _ in range(count)]
    im = Image.new("RGBA", (width, height))
    px = im.load()
    for y in range(height):
        for x in range(width):
            px[x, y] = palette[((x // 3) + (y // 2) * 7 + rnd.randrange(2)) % count]
    return im


def chunk(fourcc: bytes, payload: bytes) -> bytes:
    data = fourcc + struct.pack("<I", len(payload)) + payload
    return data + (b"\0" if len(payload) & 1 else b"")


def riff(chunks: bytes) -> bytes:
    return b"RIFF" + struct.pack("<I", 4 + len(chunks)) + b"WEBP" + chunks


def read_chunks(data: bytes):
    """Top-level chunks of a WebP file as (fourcc, payload)."""
    pos, out = 12, []
    while pos + 8 <= len(data):
        fourcc, size = data[pos:pos + 4], struct.unpack("<I", data[pos + 4:pos + 8])[0]
        out.append((fourcc, data[pos + 8:pos + 8 + size]))
        pos += 8 + size + (size & 1)
    return out


def vp8x(width, height, flags):
    return chunk(b"VP8X", bytes([flags, 0, 0, 0]) + (width - 1).to_bytes(3, "little") + (height - 1).to_bytes(3, "little"))


def filter_alpha(alpha, width, height, method):
    """Forward alpha filtering of RFC 9649 section 2.7.1.2 (the decoder undoes it)."""
    out = bytearray(len(alpha))
    for y in range(height):
        for x in range(width):
            i = y * width + x
            if x == 0 and y == 0:
                pred = 0
            elif y == 0:
                pred = alpha[i - 1]
            elif x == 0:
                pred = alpha[i - width]
            elif method == 1:
                pred = alpha[i - 1]
            elif method == 2:
                pred = alpha[i - width]
            else:
                pred = min(255, max(0, alpha[i - 1] + alpha[i - width] - alpha[i - width - 1]))
            out[i] = (alpha[i] - pred) & 0xFF
    return bytes(out)


def main():
    for old in HERE.glob("*.webp"):
        old.unlink()
    for pattern in ("*.rgba", "*.alpha"):
        for old in HERE.glob(pattern):
            old.unlink()

    rose = WORK / "rose.png"
    convert("rose:", str(rose))
    wizard = WORK / "wizard.png"
    convert("wizard:", "-resize", "80x106", str(wizard))
    logo = WORK / "logo.png"
    convert("logo:", "-resize", "100x75", str(logo))
    granite = WORK / "granite.png"
    convert("granite:", "-crop", "96x96+0+0", "+repage", str(granite))
    gradient = WORK / "gradient.png"
    synthetic_rgba(96, 64, 1).save(gradient)

    lossless = []

    def im_lossless(name, source, *defines):
        out = HERE / name
        args = [str(source), "-define", "webp:lossless=true"]
        for d in defines:
            args += ["-define", d]
        convert(*args, str(out))
        lossless.append(out)

    def pil_lossless(name, image, **kwargs):
        out = HERE / name
        image.save(out, "WEBP", lossless=True, **kwargs)
        lossless.append(out)

    im_lossless("rose-im.webp", rose)
    im_lossless("rose-im-m6.webp", rose, "webp:method=6", "webp:quality=100")
    im_lossless("wizard-im-m6.webp", wizard, "webp:method=6", "webp:quality=100")
    im_lossless("granite-im.webp", granite)
    im_lossless("gradient-im.webp", gradient, "webp:exact=true")
    with Image.open(rose) as src:
        pil_lossless("rose-pil-m0.webp", src.convert("RGB"), method=0, quality=0)
    with Image.open(logo) as src:
        pil_lossless("logo-pil-m4.webp", src.convert("RGB"), method=4, quality=75)
    with Image.open(wizard) as src:
        pil_lossless("wizard-pil-m2.webp", src.convert("RGB"), method=2, quality=20)
    with Image.open(gradient) as src:
        pil_lossless("gradient-pil-m6.webp", src, method=6, quality=100, exact=True)
        pil_lossless("gradient-pil-m1.webp", src, method=1, quality=50)
    pil_lossless("palette-2.webp", few_colors(37, 23, 2, 2), method=4)
    pil_lossless("palette-4.webp", few_colors(45, 31, 4, 3), method=4)
    pil_lossless("palette-11.webp", few_colors(50, 30, 11, 4), method=4)
    pil_lossless("palette-200.webp", few_colors(64, 48, 200, 5), method=4)
    pil_lossless("tiny-1x1.webp", Image.new("RGBA", (1, 1), (10, 200, 30, 77)))
    pil_lossless("tiny-5x1.webp", few_colors(5, 1, 3, 6))

    # Extended: VP8X + VP8L (an EXIF chunk makes Pillow write the extended layout)
    with Image.open(gradient) as src:
        src.save(HERE / "extended-lossless.webp", "WEBP", lossless=True, exif=b"Exif\0\0MM\0*\0\0\0\x08\0\0", exact=True)
    lossless.append(HERE / "extended-lossless.webp")

    for out in lossless:
        save_reference(out)
        check_imagemagick_agrees(out)

    # Extended lossy with alpha: VP8X + ALPH + VP8. The VP8 part is lossy; the alpha plane is exact.
    alpha_files = []
    with Image.open(gradient) as src:
        src.save(HERE / "lossy-alpha.webp", "WEBP", quality=80)
    alpha_files.append(HERE / "lossy-alpha.webp")
    convert(str(gradient), "-define", "webp:alpha-compression=0", "-quality", "80", str(HERE / "lossy-alpha-raw.webp"))
    alpha_files.append(HERE / "lossy-alpha-raw.webp")
    convert(str(gradient), "-define", "webp:alpha-filtering=2", "-define", "webp:alpha-quality=100", "-quality", "80", str(HERE / "lossy-alpha-best-filter.webp"))
    alpha_files.append(HERE / "lossy-alpha-best-filter.webp")

    # Raw ALPH with each filter, filtered here and wrapped around the VP8 chunk of lossy-alpha.webp.
    base = read_chunks((HERE / "lossy-alpha.webp").read_bytes())
    vp8 = next(p for f, p in base if f == b"VP8 ")
    with Image.open(gradient) as src:
        plane = src.getchannel("A").tobytes()
        width, height = src.size
    for method in (1, 2, 3):
        alph = bytes([method << 2]) + filter_alpha(plane, width, height, method)
        data = riff(vp8x(width, height, 0x10) + chunk(b"ALPH", alph) + chunk(b"VP8 ", vp8))
        out = HERE / f"lossy-alpha-filter{method}.webp"
        out.write_bytes(data)
        alpha_files.append(out)

    # Only the alpha plane is exact for lossy files; lossy-alpha.webp also keeps the full RGBA reference.
    for out in alpha_files:
        with Image.open(out) as im:
            out.with_suffix(".alpha").write_bytes(im.convert("RGBA").getchannel("A").tobytes())
    save_reference(HERE / "lossy-alpha.webp")

    # Animated: a 2-frame lossless animation whose first frame is a 40x30 sub-rectangle at (10, 6)
    # of a 64x48 canvas. Built by hand so the first frame really is offset; Pillow (libwebp's
    # animation decoder) supplies the reference composition.
    frame_image = synthetic_rgba(40, 30, 7)
    buffer = io.BytesIO()
    frame_image.save(buffer, "WEBP", lossless=True, exact=True)
    frame_vp8l = next(p for f, p in read_chunks(buffer.getvalue()) if f == b"VP8L")
    second = io.BytesIO()
    Image.new("RGBA", (64, 48), (0, 0, 255, 255)).save(second, "WEBP", lossless=True)
    second_vp8l = next(p for f, p in read_chunks(second.getvalue()) if f == b"VP8L")

    def anmf(x, y, w, h, duration, flags, payload):
        header = (x // 2).to_bytes(3, "little") + (y // 2).to_bytes(3, "little")
        header += (w - 1).to_bytes(3, "little") + (h - 1).to_bytes(3, "little")
        header += duration.to_bytes(3, "little") + bytes([flags])
        return chunk(b"ANMF", header + chunk(b"VP8L", payload))

    anim = vp8x(64, 48, 0x10 | 0x02) + chunk(b"ANIM", bytes([255, 255, 255, 255, 0, 0]))
    anim += anmf(10, 6, 40, 30, 100, 0, frame_vp8l) + anmf(0, 0, 64, 48, 100, 0, second_vp8l)
    (HERE / "animated.webp").write_bytes(riff(anim))
    save_reference(HERE / "animated.webp")


if __name__ == "__main__":
    main()
