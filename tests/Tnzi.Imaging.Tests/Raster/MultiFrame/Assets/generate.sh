#!/usr/bin/env bash
# 多帧样本：4 帧、每帧整幅填一种颜色（与 MultiFrameInputTests.FrameColor 一致），40x40。
# 需要 ImageMagick 6（带 libwebp / libtiff）。在本目录运行。
set -euo pipefail
frames=("rgb(40,200,255)" "rgb(80,200,225)" "rgb(120,200,195)" "rgb(160,200,165)")
args=()
for c in "${frames[@]}"; do args+=(-size 40x40 "xc:$c"); done
convert -delay 10 "${args[@]}" -loop 0 anim4.gif
convert -delay 10 "${args[@]}" -loop 0 -define webp:lossless=true anim4.webp
convert "${args[@]}" -depth 8 -compress None pages4.tiff
