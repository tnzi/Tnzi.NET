#!/usr/bin/env bash
# Regenerates the TIFF decoder fixtures in this directory.
#
# Requires ImageMagick 6 built with libtiff 4.5 (convert), Python 3 with Pillow 10 (also built with libtiff),
# and libtiff.so.6 loadable from Python (ctypes).
#
# Every fixture is written by libtiff (through ImageMagick or Pillow). Its reference pixels are libtiff's own
# RGBA interface (TIFFReadRGBAImageOriented, top-left origin, first directory only), except:
#   - fixtures with alpha (rgba*, graya*): libtiff's RGBA interface returns premultiplied pixels, so the
#     reference is ImageMagick's un-premultiplied decode (convert file.tif -depth 8 rgba:file.rgba). For
#     associated alpha ImageMagick truncates the un-premultiplied value where the decoder rounds, so those
#     compare with a tolerance of 1;
#   - orientation fixtures (*orient*): libtiff does not transpose, so the reference is ImageMagick's
#     -auto-orient decode.
# Identical reference dumps are stored once. manifest.txt maps each fixture to its reference:
#   <fixture> <reference> <width> <height> <auto-orient 0|1> <max channel error>
# Files under unsupported/ are valid TIFF variants the decoder must reject as unsupported.
set -euo pipefail
cd "$(dirname "$0")"

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

rm -f -- *.tif *.rgba manifest.txt
rm -rf unsupported
mkdir unsupported

# Sources -------------------------------------------------------------------------------------------
rgb="$work/rgb.png"        # 70x46 photo
rgb16="$work/rgb16.png"    # 61x37, resampled so the 16-bit samples use the full range
rgba="$work/rgba.png"      # 70x46 photo with a horizontal alpha ramp
gray="$work/gray.png"      # 70x46 grayscale
bilevel="$work/bilevel.png" # 160x64 black-and-white scan-like page (many short runs)
page2="$work/page2.png"    # a different second page for the multi-page faxes
wide="$work/wide.png"      # 2640x3, white and black runs longer than 2560 (extended make-up codes)

convert rose: "$rgb"
convert rose: -resize 61x37! -depth 16 "$rgb16"
convert rose: -alpha set -channel A -fx 'i/(w-1)' +channel "$rgba"
convert rose: -colorspace Gray "$gray"
convert rose: -resize 160x64! -colorspace Gray -threshold 50% -type Bilevel "$bilevel"
convert "$bilevel" -flip -negate -type Bilevel "$page2"
convert -size 2640x3 xc:white -fill black -draw "rectangle 2600,0 2639,0" -draw "rectangle 0,1 2599,1" \
    -draw "rectangle 2597,2 2639,2" -type Bilevel "$wide"

# ImageMagick / libtiff fixtures (ImageMagick turns the horizontal predictor on by default for 8- and
# 16-bit LZW and Zip; "-define tiff:predictor=1" writes those without it) ---------------------------
im() { local name=$1; shift; convert "$@" "$name"; }

im rgb8-none.tif "$rgb" -compress None
im rgb8-lzw.tif "$rgb" -compress LZW -define tiff:predictor=1
im rgb8-lzw-predictor.tif "$rgb" -compress LZW -define tiff:predictor=2
im rgb8-zip.tif "$rgb" -compress Zip -define tiff:predictor=1
im rgb8-zip-predictor-msb.tif "$rgb" -compress Zip -define tiff:predictor=2 -endian MSB
im rgb8-packbits.tif "$rgb" -compress RLE
im rgb8-none-rows7.tif "$rgb" -compress None -define tiff:rows-per-strip=7
im rgb8-lzw-rows5-msb.tif "$rgb" -compress LZW -define tiff:rows-per-strip=5 -endian MSB
im rgb8-lzw-planar.tif "$rgb" -compress LZW -interlace Plane
im rgb8-none-planar-msb.tif "$rgb" -compress None -interlace Plane -endian MSB
im rgb8-lzw-tiled.tif "$rgb" -compress LZW -define tiff:tile-geometry=32x32
im rgb8-zip-predictor-tiled-planar.tif "$rgb" -compress Zip -define tiff:predictor=2 -define tiff:tile-geometry=16x16 -interlace Plane
im rgb8-lzw-lsb.tif "$rgb" -compress LZW -define tiff:fill-order=lsb
im rgb8-packbits-lsb-msb.tif "$rgb" -compress RLE -define tiff:fill-order=lsb -endian MSB
im rgb8-orient6.tif "$rgb" -compress LZW -orient RightTop
im rgb8-orient3.tif "$rgb" -compress None -orient BottomRight

im rgb16-none.tif "$rgb16" -compress None
im rgb16-lzw.tif "$rgb16" -compress LZW -define tiff:predictor=1
im rgb16-lzw-predictor-msb.tif "$rgb16" -compress LZW -define tiff:predictor=2 -endian MSB
im rgb16-zip-predictor.tif "$rgb16" -compress Zip -define tiff:predictor=2
im rgb16-none-planar-msb.tif "$rgb16" -compress None -interlace Plane -endian MSB

im rgba8-lzw.tif "$rgba" -compress LZW -define tiff:predictor=1
im rgba8-zip-associated.tif "$rgba" -compress Zip -define tiff:alpha=associated
im rgba8-packbits-planar.tif "$rgba" -compress RLE -interlace Plane
im rgba16-lzw-predictor-associated-msb.tif "$rgba" -depth 16 -compress LZW -define tiff:predictor=2 -define tiff:alpha=associated -endian MSB
im graya8-lzw.tif "$rgba" -colorspace Gray -compress LZW
im graya8-none-associated.tif "$rgba" -colorspace Gray -compress None -define tiff:alpha=associated

im gray2-none.tif "$gray" -depth 2 -compress None
im gray4-lzw.tif "$gray" -depth 4 -compress LZW
im gray4-none-miniswhite.tif "$gray" -depth 4 -compress None -define tiff:photometric=min-is-white
im gray8-packbits.tif "$gray" -compress RLE
im gray8-lzw-predictor-msb.tif "$gray" -compress LZW -define tiff:predictor=2 -endian MSB
im gray8-zip-miniswhite.tif "$gray" -compress Zip -define tiff:photometric=min-is-white
im gray16-zip-predictor.tif "$gray" -depth 16 -compress Zip -define tiff:predictor=2
im gray16-none-msb.tif "$gray" -depth 16 -compress None -endian MSB

im palette1-none.tif "$rgb" -colors 2 -type Palette -compress None
im palette4-none.tif "$rgb" -colors 12 -type Palette -compress None
im palette8-lzw.tif "$rgb" -colors 200 -type Palette -compress LZW
im palette8-packbits-msb.tif "$rgb" -colors 200 -type Palette -compress RLE -endian MSB

im cmyk8-none.tif "$rgb" -colorspace CMYK -compress None
im cmyk8-lzw-predictor.tif "$rgb" -colorspace CMYK -compress LZW -define tiff:predictor=2
im cmyk8-zip-planar.tif "$rgb" -colorspace CMYK -compress Zip -interlace Plane

im bilevel-none.tif "$bilevel" -compress None
im bilevel-none-miniswhite-lsb.tif "$bilevel" -compress None -define tiff:photometric=min-is-white -define tiff:fill-order=lsb
im bilevel-packbits.tif "$bilevel" -compress RLE -type Bilevel
im bilevel-lzw.tif "$bilevel" -compress LZW
im bilevel-g3.tif "$bilevel" -compress Fax
im bilevel-g3-lsb-msb.tif "$bilevel" -compress Fax -define tiff:fill-order=lsb -endian MSB
im bilevel-g3-miniswhite.tif "$bilevel" -compress Fax -define tiff:photometric=min-is-white
im bilevel-g3-rows16.tif "$bilevel" -compress Fax -define tiff:rows-per-strip=16
im bilevel-g4.tif "$bilevel" -compress Group4
im bilevel-g4-miniswhite.tif "$bilevel" -compress Group4 -define tiff:photometric=min-is-white
im bilevel-g4-lsb.tif "$bilevel" -compress Group4 -define tiff:fill-order=lsb
im bilevel-g4-rows16-msb.tif "$bilevel" -compress Group4 -define tiff:rows-per-strip=16 -endian MSB
im bilevel-g4-tiled.tif "$bilevel" -compress Group4 -define tiff:tile-geometry=64x64
im bilevel-g3-tiled.tif "$bilevel" -compress Fax -define tiff:tile-geometry=64x32
im bilevel-g4-multipage.tif "$bilevel" "$page2" -compress Group4
im bilevel-g3-multipage.tif "$bilevel" "$page2" -compress Fax -define tiff:photometric=min-is-white
im wide-g4.tif "$wide" -compress Group4
im wide-g3.tif "$wide" -compress Fax

# Pillow / libtiff fixtures: CCITT modified Huffman (2), T.4 without fill bits and with 2-D rows, and the
# legacy Deflate code 32946 -------------------------------------------------------------------------
python3 -I - "$bilevel" "$wide" "$rgb" <<'PY'
import sys
from PIL import Image

bilevel = Image.open(sys.argv[1]).convert("1")
wide = Image.open(sys.argv[2]).convert("1")
rgb = Image.open(sys.argv[3]).convert("RGB")

bilevel.save("bilevel-mh.tif", compression="tiff_ccitt")
bilevel.save("bilevel-g3-1d-nofill.tif", compression="group3")
bilevel.save("bilevel-g3-2d.tif", compression="group3", tiffinfo={292: 1})
bilevel.save("bilevel-g3-2d-fill.tif", compression="group3", tiffinfo={292: 5})
wide.save("wide-mh.tif", compression="tiff_ccitt")
wide.save("wide-g3-2d.tif", compression="group3", tiffinfo={292: 5})
rgb.save("rgb8-deflate32946.tif", compression="tiff_deflate")
rgb.save("rgb8-pillow-none.tif")
PY

# Damaged fax data, built by hand: libtiff warns ("Line length mismatch", "Bad code word") and keeps going,
# and so must the decoder -------------------------------------------------------------------------------
python3 -I - <<'PY'
import struct

def tiff(path, width, height, compression, stream):
    entries = sorted([(256, 4, width), (257, 4, height), (258, 3, 1), (259, 3, compression), (262, 3, 0),
                      (273, 4, 8), (278, 4, height), (279, 4, len(stream))])
    body = stream + (b"\0" if len(stream) % 2 else b"")
    out = b"II*\0" + struct.pack("<I", 8 + len(body)) + body + struct.pack("<H", len(entries))
    for tag, kind, value in entries:
        out += struct.pack("<HHI", tag, kind, 1) + (struct.pack("<HH", value, 0) if kind == 3 else struct.pack("<I", value))
    open(path, "wb").write(out + b"\0\0\0\0")

def bits(*codes):
    s = "".join(codes)
    s += "0" * (-len(s) % 8)
    return int(s, 2).to_bytes(len(s) // 8, "big")

EOL = "000000000001"
# T.6, 16x4: horizontal mode white 10 + black 9 runs past the row, then V0 rows referring to it.
tiff("ccitt-g4-line-too-long.tif", 16, 4, 4, bits("001", "00111", "000100", "1", "1", "1", "1", "1", "1"))
# T.4 1-D, 16x4: a row that runs past the width, a row with an invalid code word, then two good rows.
tiff("ccitt-g3-damaged.tif", 16, 4, 3,
     bits(EOL, "00111", "000100", EOL, "1011", "000000001", "111", EOL, "101010", EOL, "1011", "0000111"))
PY

# Variants the decoder rejects as unsupported -----------------------------------------------------------
convert "$rgb" -compress JPEG unsupported/jpeg.tif
convert "$rgb" -depth 32 -define quantum:format=floating-point unsupported/float32.tif
convert "$rgb" TIFF64:unsupported/bigtiff-le.tif
convert "$rgb" -endian MSB TIFF64:unsupported/bigtiff-be.tif

# References -------------------------------------------------------------------------------------------
cat > "$work/libtiff_rgba.py" <<'PY'
import ctypes, sys
lib = ctypes.CDLL("libtiff.so.6")
lib.TIFFOpen.restype = ctypes.c_void_p
lib.TIFFOpen.argtypes = [ctypes.c_char_p, ctypes.c_char_p]
lib.TIFFGetField.argtypes = [ctypes.c_void_p, ctypes.c_uint32, ctypes.c_void_p]
lib.TIFFReadRGBAImageOriented.argtypes = [ctypes.c_void_p, ctypes.c_uint32, ctypes.c_uint32, ctypes.c_void_p, ctypes.c_int, ctypes.c_int]
lib.TIFFClose.argtypes = [ctypes.c_void_p]
ORIENTATION_TOPLEFT = 1
tif = lib.TIFFOpen(sys.argv[1].encode(), b"r")
if not tif:
    sys.exit(f"libtiff cannot open {sys.argv[1]}")
width, height = ctypes.c_uint32(), ctypes.c_uint32()
lib.TIFFGetField(tif, 256, ctypes.byref(width))
lib.TIFFGetField(tif, 257, ctypes.byref(height))
raster = (ctypes.c_uint32 * (width.value * height.value))()
if not lib.TIFFReadRGBAImageOriented(tif, width.value, height.value, raster, ORIENTATION_TOPLEFT, 1):
    sys.exit(f"libtiff cannot decode {sys.argv[1]}")
lib.TIFFClose(tif)
out = bytearray()
for pixel in raster:
    out += bytes((pixel & 255, (pixel >> 8) & 255, (pixel >> 16) & 255, pixel >> 24))
open(sys.argv[2], "wb").write(out)
print(width.value, height.value)
PY

for f in *.tif; do
    reference="${f%.tif}.rgba"
    orient=0
    tolerance=0
    case "$f" in
        *orient*)
            orient=1
            convert "$f[0]" -auto-orient -depth 8 "rgba:$reference"
            size=$(convert "$f[0]" -auto-orient -format "%w %h" info:)
            ;;
        rgba*|graya*)
            case "$f" in *associated*) tolerance=1 ;; esac
            convert "$f[0]" -depth 8 "rgba:$reference"
            size=$(convert "$f[0]" -format "%w %h" info:)
            ;;
        *)
            size=$(python3 -I "$work/libtiff_rgba.py" "$f" "$reference")
            ;;
    esac
    echo "$f $reference $size $orient $tolerance" >> manifest.txt
done

# Store identical reference dumps once, named after the shortest fixture that produces them.
python3 -I - <<'PY'
import hashlib, os
lines = [line.split() for line in open("manifest.txt")]
groups = {}
for fixture, reference, width, height, orient, tolerance in lines:
    digest = hashlib.sha256(open(reference, "rb").read()).hexdigest()
    groups.setdefault(digest, []).append(reference)
names = {}
for references in groups.values():
    keep = min(references, key=lambda name: (len(name), name))
    for reference in references:
        names[reference] = keep
    for reference in references:
        if reference != keep:
            os.remove(reference)
out = [" ".join([f, names[r], w, h, o, t]) for f, r, w, h, o, t in lines]
open("manifest.txt", "w").write("\n".join(out) + "\n")
PY
