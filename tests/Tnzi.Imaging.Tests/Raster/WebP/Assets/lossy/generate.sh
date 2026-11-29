#!/usr/bin/env bash
# Regenerates the lossy WebP (VP8) fixtures and their reference RGBA dumps.
#
# Encoders, all libwebp 1.3.2:
#   - vp8enc, a few lines of C against libwebp's advanced encoding API (embedded below). It exposes every
#     WebPConfig field the fixtures vary, including the number of DCT partitions, which neither cwebp nor this
#     ImageMagick build lets you set (ImageMagick also ignores -quality for WebP here). Note that libwebp only
#     writes several DCT partitions and the per-macroblock skip flag when it does not use its token buffer,
#     that is with method 0-2 or low_memory, so those fixtures set one of the two.
#   - ImageMagick 6 (convert) with its defaults, and Pillow.
# Reference decoder: libwebp through ImageMagick (`convert x.webp -depth 8 rgba:x.rgba`), default decoder
# configuration (fancy upsampling, no dithering); Pillow's decode is byte-identical. The tests force alpha to 255
# before comparing, because the VP8 decoder under test produces opaque pixels and alpha is the container's job.
#
# Usage: LIBWEBP_DIR=<libwebp 1.3.2 source tree built with `make -f makefile.unix`> ./generate.sh
# Files are written next to this script. Also requires cc, convert and python3 with Pillow.
set -euo pipefail

: "${LIBWEBP_DIR:?set LIBWEBP_DIR to a built libwebp source tree}"
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
cd "$here"

# vp8enc ------------------------------------------------------------------------
cat > "$work/vp8enc.c" <<'C'
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "src/webp/encode.h"

/* vp8enc in.ppm out.webp [key=value ...]; keys: q m partitions segments sns f sharpness strong af lowmem */
int main(int argc, char** argv) {
  WebPConfig config;
  WebPPicture picture;
  WebPMemoryWriter writer;
  int width, height, maxval, i;
  unsigned char* rgb;
  FILE* in = fopen(argv[1], "rb");
  FILE* out;
  if (in == NULL || fscanf(in, "P6 %d %d %d", &width, &height, &maxval) != 3 || maxval != 255) return 1;
  fgetc(in);
  rgb = malloc((size_t)width * height * 3);
  if (fread(rgb, 3, (size_t)width * height, in) != (size_t)width * height) return 1;
  fclose(in);
  if (!WebPConfigInit(&config) || !WebPPictureInit(&picture)) return 1;
  for (i = 3; i < argc; ++i) {
    char* eq = strchr(argv[i], '=');
    double v;
    if (eq == NULL) return 1;
    *eq = 0;
    v = atof(eq + 1);
    if (!strcmp(argv[i], "q")) config.quality = (float)v;
    else if (!strcmp(argv[i], "m")) config.method = (int)v;
    else if (!strcmp(argv[i], "partitions")) config.partitions = (int)v;
    else if (!strcmp(argv[i], "segments")) config.segments = (int)v;
    else if (!strcmp(argv[i], "sns")) config.sns_strength = (int)v;
    else if (!strcmp(argv[i], "f")) config.filter_strength = (int)v;
    else if (!strcmp(argv[i], "sharpness")) config.filter_sharpness = (int)v;
    else if (!strcmp(argv[i], "strong")) config.filter_type = (int)v;
    else if (!strcmp(argv[i], "af")) config.autofilter = (int)v;
    else if (!strcmp(argv[i], "lowmem")) config.low_memory = (int)v;
    else return 1;
  }
  if (!WebPValidateConfig(&config)) return 1;
  picture.width = width;
  picture.height = height;
  if (!WebPPictureImportRGB(&picture, rgb, width * 3)) return 1;
  WebPMemoryWriterInit(&writer);
  picture.writer = WebPMemoryWrite;
  picture.custom_ptr = &writer;
  if (!WebPEncode(&config, &picture)) return 1;
  out = fopen(argv[2], "wb");
  if (out == NULL || fwrite(writer.mem, 1, writer.size, out) != writer.size) return 1;
  fclose(out);
  return 0;
}
C
cc -O2 -I"$LIBWEBP_DIR" "$work/vp8enc.c" "$LIBWEBP_DIR/src/libwebp.a" "$LIBWEBP_DIR/sharpyuv/libsharpyuv.a" -lm -lpthread -o "$work/vp8enc"

# Source images -------------------------------------------------------------------
convert -seed 7 -size 96x64 plasma:fractal -blur 0x0.7 "$work/photo.png"
convert rose: "$work/rose.png"                                    # 70x46, a real photo
convert -size 96x64 xc:white \
    -fill '#d02020' -draw 'rectangle 6,6 40,36' \
    -fill '#2040c0' -draw 'circle 66,30 66,52' \
    -fill '#20a040' -draw 'polygon 10,60 48,42 90,60' \
    -fill black -draw 'line 0,0 95,63' "$work/flat.png"
convert -size 112x80 xc:'#f0f0f0' -fill '#3060c0' -draw 'rectangle 16,16 63,47' "$work/blocks.png"
convert -size 64x128 gradient:'#ff8000-#0040ff' \( -seed 3 -size 64x128 plasma:fractal \) \
    -compose blend -define compose:args=50 -composite "$work/tall.png"
convert -seed 11 -size 17x13 plasma:fractal "$work/odd17x13.png"
convert -seed 12 -size 100x7 plasma:fractal "$work/wide100x7.png"
convert -size 1x1 xc:'#3c8ad2' "$work/one.png"
convert -seed 5 -size 48x48 plasma:fractal \( -size 48x48 radial-gradient:white-black \) \
    -alpha off -compose copy-opacity -composite "$work/alpha.png"

# vp8enc encodes (PPM input keeps libwebp's own RGB to YUV conversion) -----------
for src in one odd17x13 wide100x7 photo rose flat blocks tall; do
    convert "$work/$src.png" -depth 8 "$work/$src.ppm"
done

enc() { # enc <source> <output> [key=value ...]
    local src="$1" out="$2"
    shift 2
    "$work/vp8enc" "$work/$src.ppm" "$out.webp" "$@"
}

enc one        one-1x1                    q=75
enc odd17x13   odd-17x13                  q=80
enc wide100x7  wide-100x7                 q=80
enc photo      photo-q90-strong-filter    q=90 strong=1 f=60
enc photo      photo-q75-simple-filter    q=75 strong=0 f=60
enc photo      photo-q75-no-filter        q=75 f=0
enc photo      photo-q60-sharpness7       q=60 strong=1 f=100 sharpness=7
enc photo      photo-q50-sharpness3       q=50 strong=0 f=80 sharpness=3
enc photo      photo-q5                   q=5
enc photo      photo-q100                 q=100
enc photo      photo-method0              q=70 m=0
enc photo      photo-method6-segments1    q=70 m=6 segments=1
enc photo      photo-segments4-sns100     q=70 segments=4 sns=100
enc photo      photo-sns0-autofilter      q=70 sns=0 af=1
enc rose       rose-q85                   q=85
enc flat       flat-q80                   q=80
enc flat       flat-q30-simple            q=30 strong=0
enc blocks     blocks-q40-skip            q=40 m=1
enc tall       tall-partitions8           q=85 partitions=3 m=2
enc tall       tall-partitions4-simple    q=60 partitions=2 strong=0 segments=2 lowmem=1
enc tall       tall-partitions2           q=40 partitions=1 m=0

# ImageMagick and Pillow encodes ---------------------------------------------------
convert "$work/rose.png" rose-imagemagick-default.webp
convert "$work/alpha.png" alpha-vp8x.webp

python3 -I - "$work" "$here" <<'PY'
import sys
from PIL import Image
work, here = sys.argv[1], sys.argv[2]
photo = Image.open(f"{work}/photo.png").convert("RGB")
photo.save(f"{here}/pillow-q40-method4.webp", quality=40, method=4)
photo.save(f"{here}/pillow-q95-method1.webp", quality=95, method=1)
Image.open(f"{work}/rose.png").convert("RGB").save(f"{here}/pillow-rose-q70-method6.webp", quality=70, method=6)
# A VP8X file without alpha: the EXIF block forces the extended container.
exif = Image.Exif()
exif[0x010E] = "fixture"
Image.open(f"{work}/flat.png").convert("RGB").save(f"{here}/pillow-flat-exif-vp8x.webp", quality=75, exif=exif)
PY

# Reference RGBA -------------------------------------------------------------------
for f in *.webp; do
    convert "$f" -depth 8 "rgba:${f%.webp}.rgba"
done
