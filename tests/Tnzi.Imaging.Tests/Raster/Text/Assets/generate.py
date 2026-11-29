#!/usr/bin/env python3
"""Generates the font test fixtures with fontTools (an independent TrueType implementation).

    pip install fonttools
    python3 generate.py

Outputs, next to this script:

* dejavu-sans-bold-subset.ttf: DejaVu Sans Bold subset to a handful of characters, glyf outlines with
  hinting instructions and composite glyphs kept. Used for the real-font conformance test and the fuzz test.
  The name table (copyright and license text, name IDs 0 and 13) is kept in full, as the Bitstream Vera /
  DejaVu license requires.
* font-reference.json: what fontTools reads from the subset and from fonts commonly installed on Linux
  (DejaVu, Liberation, IPAGothic, WenQuanYi Zen Hei): family name, bold flag, unitsPerEm, line metrics,
  and for sample characters the glyph id, advance width and the outline points with composites resolved.
  Installed fonts are identified by file name and SHA-256: the test compares only when the installed file
  is byte-identical to the one the reference was taken from.
"""

import hashlib
import json
import os
import sys

from fontTools import subset
from fontTools.ttLib import TTCollection, TTFont

HERE = os.path.dirname(os.path.abspath(__file__))
SUBSET_SOURCE = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
SUBSET_TEXT = "AaBbgQ08%&@éÅñ?"
SUBSET_FILE = "dejavu-sans-bold-subset.ttf"

INSTALLED = [
    ("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 0),
    ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 0),
    ("/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf", 0),
    ("/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf", 0),
    ("/usr/share/fonts/opentype/ipafont-gothic/ipag.ttf", 0),
    ("/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc", 0),
    ("/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc", 1),
]
SAMPLE_TEXT = "Ag%éÅ@中字"


def make_subset():
    options = subset.Options()
    options.name_IDs = ["*"]
    options.name_languages = ["*"]
    options.layout_features = []
    options.notdef_outline = True
    font = TTFont(SUBSET_SOURCE)
    subsetter = subset.Subsetter(options)
    subsetter.populate(text=SUBSET_TEXT)
    subsetter.subset(font)
    font.save(os.path.join(HERE, SUBSET_FILE))


def describe(font, file_name, sha256, face_index, code_points):
    name = font["name"]
    family = name.getDebugName(16) or name.getDebugName(1)
    os2 = font["OS/2"] if "OS/2" in font else None
    hhea = font["hhea"]
    use_typo = os2 is not None and bool(os2.fsSelection & 0x80)
    is_bold = bool(font["head"].macStyle & 1) or (os2 is not None and (bool(os2.fsSelection & 0x20) or os2.usWeightClass >= 600))
    cmap = font.getBestCmap()
    order = font.getGlyphOrder()
    glyf = font["glyf"]
    hmtx = font["hmtx"]
    samples = []
    for cp in code_points:
        glyph_name = cmap.get(cp, ".notdef")
        coordinates, ends, flags = glyf[glyph_name].getCoordinates(glyf)
        points = []
        for (x, y), flag in zip(coordinates, flags):
            points += [x, y, flag & 1]
        samples.append({
            "codePoint": cp,
            "glyph": order.index(glyph_name) if cp in cmap else 0,
            "advance": hmtx[glyph_name][0],
            "contourEnds": list(ends),
            "points": points,
        })
    return {
        "file": file_name,
        "sha256": sha256,
        "faceIndex": face_index,
        "family": family,
        "bold": is_bold,
        "unitsPerEm": font["head"].unitsPerEm,
        "ascender": os2.sTypoAscender if use_typo else hhea.ascent,
        "descender": os2.sTypoDescender if use_typo else hhea.descent,
        "samples": samples,
    }


def sample_code_points(font):
    cmap = font.getBestCmap()
    points = [ord(c) for c in SAMPLE_TEXT if ord(c) in cmap]
    supplementary = sorted(cp for cp in cmap if cp > 0xFFFF)
    if supplementary:
        points.append(supplementary[0])
    points.append(0x10FFFD)  # private use, mapped by none of these fonts: .notdef
    return points


def main():
    make_subset()
    entries = []
    subset_path = os.path.join(HERE, SUBSET_FILE)
    subset_bytes = open(subset_path, "rb").read()
    subset_font = TTFont(subset_path)
    entries.append(describe(subset_font, SUBSET_FILE, hashlib.sha256(subset_bytes).hexdigest(), 0,
                            sorted(subset_font.getBestCmap()) + [0x10FFFD]))

    installed = []
    for path, face_index in INSTALLED:
        if not os.path.exists(path):
            print("skipping missing " + path, file=sys.stderr)
            continue
        data = open(path, "rb").read()
        font = TTCollection(path).fonts[face_index] if path.endswith(".ttc") else TTFont(path)
        installed.append(describe(font, os.path.basename(path), hashlib.sha256(data).hexdigest(), face_index,
                                  sample_code_points(font)))

    with open(os.path.join(HERE, "font-reference.json"), "w", encoding="utf-8") as out:
        json.dump({"subset": entries[0], "installed": installed}, out, separators=(",", ":"))
        out.write("\n")


if __name__ == "__main__":
    main()
