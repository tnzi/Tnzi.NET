#!/usr/bin/env bash
# Regenerates the PNG decoder fixtures.
#
# Source: PngSuite by Willem van Schaik (http://www.schaik.com/pngsuite/, freeware, see PngSuite.LICENSE).
# Reference decoder: libpng through ImageMagick 6. The samples are taken at 16 bits
# (`convert x.png -endian MSB -depth 16 rgba:-`, which is exact for every bit depth and applies tRNS at
# the original bit depth) and reduced to 8 bits here as round(v / 257), the scaling the decoder implements.
# ImageMagick's own `-depth 8` truncates (floor(v / 257)) and Pillow keeps the high byte of 16-bit samples
# and compares the tRNS key of low-bit-depth grayscale against the scaled value, so neither is used directly.
#
# Output (in this directory):
#   suite/*.png                 every PngSuite file (valid ones and the x*.png broken ones)
#   suite/<name>.rgba           raw RGBA reference for the basic and transparency images
#   reference-sha256.txt        "<name> <width> <height> <sha256 of the RGBA reference>" for every valid image
#
# Usage: generate.sh [path to an extracted PngSuite directory]
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
src="${1:-}"
if [[ -z "$src" ]]; then
  work="$(mktemp -d)"
  curl -fsSL -o "$work/PngSuite.tgz" http://www.schaik.com/pngsuite/PngSuite-2017jul19.tgz
  mkdir "$work/suite"
  tar -xzf "$work/PngSuite.tgz" -C "$work/suite"
  src="$work/suite"
fi

# 16-bit big-endian RGBA on stdin -> 8-bit RGBA on stdout, round(v / 257)
to8bit() {
  python3 -I -c 'import sys; d = sys.stdin.buffer.read(); sys.stdout.buffer.write(bytes(((d[i] << 8 | d[i + 1]) + 128) // 257 for i in range(0, len(d), 2)))'
}

work8="$(mktemp -d)"
trap 'rm -rf "$work8" "${work:-}"' EXIT

mkdir -p "$here/suite"
rm -f "$here/suite/"*.png "$here/suite/"*.rgba
cp "$src/PngSuite.LICENSE" "$here/suite/"
manifest="$here/reference-sha256.txt"
: > "$manifest"

for file in "$src"/*.png; do
  name="$(basename "$file" .png)"
  [[ "$name" == PngSuite ]] && continue
  cp "$file" "$here/suite/$name.png"
  [[ "$name" == x* ]] && continue

  size="$(identify -format '%w %h' "$file")"
  convert "$file" -endian MSB -depth 16 rgba:- | to8bit > "$work8/$name.rgba"
  hash="$(sha256sum < "$work8/$name.rgba" | cut -d' ' -f1)"
  echo "$name $size $hash" >> "$manifest"

  case "$name" in
    bas*|tb*|tp*|tm*) cp "$work8/$name.rgba" "$here/suite/$name.rgba" ;;
  esac
done
