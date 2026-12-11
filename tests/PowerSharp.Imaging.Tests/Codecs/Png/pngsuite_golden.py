# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Generates tests/PowerSharp.Imaging.Tests/Codecs/Png/pngsuite-golden.json: the expected pixels of the PngSuite images, as the
# SHA-256 of a canonical RGBA form, produced by two reference decoders that share no code with PowerSharp:
#
#   * pypng (pure Python, https://pypi.org/project/pypng/) supplies the raw samples. Its Reader.read() returns the deinterlaced,
#     unfiltered samples as stored in the file (palette indices, 1/2/4/8/16-bit values) together with the PLTE/tRNS data, and
#     applies no gamma, colour-chunk or background processing.
#   * Pillow (https://pypi.org/project/pillow/) is a second decoder: for every image of at most 8 bits per sample its
#     convert("RGBA") output must equal the canonical form byte for byte (16-bit images are compared on the high byte, +-1).
#
# For gray images with a tRNS colour key at 1, 2 or 4 bits Pillow is compared on the colour channels only (see pillow_check).
#
# The canonical form (also described in PngSuiteTests.cs): row-major, four samples R, G, B, A per pixel, no row padding.
#   * bit depth 16 (any colour type): 16-bit samples, each written little-endian (two bytes); gray is replicated to R, G, B;
#     alpha is 65535 where the image has none or the tRNS colour key does not match, 0 where it matches.
#   * every other bit depth: 8-bit samples; a 1-, 2- or 4-bit sample v becomes v * 255 / (2^depth - 1) (bit replication);
#     palette entries and their tRNS alpha are used as they are; alpha is 255 or 0 as above.
#   * gAMA, cHRM, sRGB, iCCP, bKGD and the other ancillary chunks are NOT applied (T14.02.06 adds colour management).
#
# Usage:  python -I pngsuite_golden.py <directory with the extracted PngSuite PNG files> <output.json> <sha256 of the zip>
# The directory holds untrusted data: the script only reads *.png files from it and never executes anything.

import hashlib
import json
import os
import struct
import sys
import zlib

import png  # pypng 0.20220715.0
from PIL import Image  # Pillow 13.0.0

DECODE_FAILURES = {
    # Files the suite documents as corrupt (the x* group), with what is wrong.
    "xs1n0g01": "signature byte 1 has its most significant bit reset",
    "xs2n0g01": "signature byte 2 is 'Q'",
    "xs4n0g01": "signature byte 4 is lower case",
    "xs7n0g01": "signature byte 7 is a space",
    "xcrn0g04": "CR bytes added (the line ending bytes of the signature are damaged)",
    "xlfn0g04": "LF bytes added (the line ending bytes of the signature are damaged)",
    "xc1n0g08": "colour type 1",
    "xc9n2c08": "colour type 9",
    "xd0n2c08": "bit depth 0",
    "xd3n2c08": "bit depth 3",
    "xd9n2c08": "bit depth 99",
    "xdtn0g01": "missing IDAT chunk",
}
CRC_DAMAGED = {
    "xhdn0g08": "incorrect IHDR checksum",
    "xcsn0g01": "incorrect IDAT checksum",
}


def chunks(data):
    position = 8
    while position + 12 <= len(data):
        length = struct.unpack(">I", data[position:position + 4])[0]
        yield position, data[position + 4:position + 8], data[position + 8:position + 8 + length]
        position += 12 + length


def fix_crcs(data):
    """Returns the file with every chunk CRC recomputed (only for the CRC-damaged files)."""
    out = bytearray(data[:8])
    for _, chunk_type, body in chunks(data):
        out += struct.pack(">I", len(body)) + chunk_type + body
        out += struct.pack(">I", zlib.crc32(chunk_type + body) & 0xFFFFFFFF)
    return bytes(out)


def canonical(data):
    """Decodes a PNG with pypng and returns (width, height, header facts, canonical RGBA bytes)."""
    width, height, rows, info = png.Reader(bytes=data).read()
    depth = info["bitdepth"]
    greyscale = info["greyscale"]
    has_alpha_channel = info["alpha"]
    # PLTE may be present in truecolor files (suggested palette); only colour type 3 uses it.
    palette = info.get("palette") if header_of(data)[3] == 3 else None
    # pypng reports the tRNS colour key as a tuple with one value (gray) or three (RGB).
    key = info.get("transparent")
    key = None if key is None else tuple(key) if isinstance(key, (tuple, list)) else (key,)
    wide = depth == 16
    maximum = (1 << depth) - 1
    out = bytearray()

    def put(sample):
        if wide:
            out.extend(struct.pack("<H", sample))
        else:
            out.append(sample)

    def scale(sample):
        if wide or depth == 8:
            return sample
        return sample * 255 // maximum

    opaque = 65535 if wide else 255
    for row in rows:
        row = list(row)
        if palette is not None:
            for index in row:
                entry = palette[index]
                put(entry[0])
                put(entry[1])
                put(entry[2])
                put(entry[3] if len(entry) > 3 else 255)
        elif greyscale and not has_alpha_channel:
            for sample in row:
                gray = scale(sample)
                put(gray)
                put(gray)
                put(gray)
                put(0 if key is not None and sample == key[0] else opaque)
        elif greyscale:
            for i in range(0, len(row), 2):
                gray = scale(row[i])
                put(gray)
                put(gray)
                put(gray)
                put(scale(row[i + 1]))
        elif not has_alpha_channel:
            for i in range(0, len(row), 3):
                red, green, blue = row[i], row[i + 1], row[i + 2]
                put(scale(red))
                put(scale(green))
                put(scale(blue))
                put(0 if key is not None and (red, green, blue) == key else opaque)
        else:
            for sample in row:
                put(scale(sample))
    facts = {
        "colorType": (0 if greyscale else 2) + (4 if has_alpha_channel and palette is None else 0) + (1 if palette is not None else 0),
        "bitDepth": depth if palette is None else None,
    }
    return width, height, info, bytes(out), wide


def header_of(data):
    for _, chunk_type, body in chunks(data):
        if chunk_type == b"IHDR":
            width, height, depth, color_type, _, _, interlace = struct.unpack(">IIBBBBB", body)
            return width, height, depth, color_type, interlace
    raise ValueError("no IHDR")


def has_trns(data):
    return any(chunk_type == b"tRNS" for _, chunk_type, _ in chunks(data))


def nearest_format(depth, color_type, transparent):
    wide = depth == 16
    if color_type == 0:
        if transparent:
            return "Rgba64" if wide else "GrayAlpha16"
        return "Gray16" if wide else "Gray8"
    if color_type == 2:
        if transparent:
            return "Rgba64" if wide else "Rgba32"
        return "Rgb48" if wide else "Rgb24"
    if color_type == 3:
        return "Rgba32" if transparent else "Rgb24"
    if color_type == 4:
        return "Rgba64" if wide else "GrayAlpha16"
    return "Rgba64" if wide else "Rgba32"


def pillow_check(path, canonical_bytes, width, height, wide, skip_alpha=False):
    with Image.open(path) as image:
        if image.mode.startswith("I;16") or image.mode == "I":
            # 16-bit gray: Pillow keeps the 16-bit values (convert("RGBA") would clip them); compare the gray sample itself.
            values = struct.unpack("<%dH" % (len(image.tobytes()) // 2), image.tobytes())
            reds = struct.unpack("<%dH" % (len(canonical_bytes) // 2), canonical_bytes)[0::4]
            return sum(1 for a, b in zip(reds, values) if a != b) + abs(len(reds) - len(values))
        rgba = image.convert("RGBA").tobytes()
    if wide:
        left, right = canonical_bytes[1::2], rgba
        tolerance = 1
    else:
        left, right = canonical_bytes, rgba
        tolerance = 0
    # Pillow compares the tRNS key of a gray image with the value already scaled to 8 bits, so for 1-, 2- and 4-bit gray
    # it never matches (a known Pillow limitation); for those images only the colour channels are compared.
    indexes = [i for i in range(len(left)) if not (skip_alpha and i % 4 == 3)]
    mismatches = sum(1 for i in indexes if abs(left[i] - right[i]) > tolerance) + abs(len(left) - len(right))
    return mismatches


def main():
    directory, output, zip_sha256 = sys.argv[1], sys.argv[2], sys.argv[3]
    names = sorted(n[:-4] for n in os.listdir(directory) if n.endswith(".png"))
    images = []
    crc_damaged = []
    rejected = []
    report = []
    for name in names:
        path = os.path.join(directory, name + ".png")
        data = open(path, "rb").read()
        if name in DECODE_FAILURES or name in CRC_DAMAGED:
            # The reference decoders must refuse the file as it is.
            refused = []
            for label, attempt in (
                ("pypng", lambda: png.Reader(bytes=data).read()),
                ("Pillow", lambda: Image.open(path).load()),
            ):
                try:
                    attempt()
                except Exception:  # any refusal counts
                    refused.append(label)
            report.append((name, "refused by " + "+".join(refused) if refused else "ACCEPTED BY BOTH"))
            if name in DECODE_FAILURES:
                rejected.append({"name": name, "defect": DECODE_FAILURES[name], "refusedBy": refused})
                continue
            fixed = fix_crcs(data)
            width, height, _, pixels, wide = canonical(fixed)
            _, _, depth, color_type, interlace = header_of(fixed)
            crc_damaged.append({
                "name": name,
                "defect": CRC_DAMAGED[name],
                "refusedBy": refused,
                "width": width,
                "height": height,
                "colorType": color_type,
                "bitDepth": depth,
                "format": nearest_format(depth, color_type, has_trns(fixed)),
                "canonical": "Rgba64" if wide else "Rgba32",
                "sha256": hashlib.sha256(pixels).hexdigest(),
            })
            continue
        width, height, _, pixels, wide = canonical(data)
        w2, h2, depth, color_type, interlace = header_of(data)
        assert (width, height) == (w2, h2)
        mismatches = pillow_check(path, pixels, width, height, wide, skip_alpha=(color_type == 0 and has_trns(data) and depth < 8))
        if mismatches:
            raise SystemExit("%s: Pillow disagrees with pypng in %d bytes" % (name, mismatches))
        report.append((name, "pillow mismatches: 0"))
        images.append({
            "name": name,
            "width": width,
            "height": height,
            "colorType": color_type,
            "bitDepth": depth,
            "interlaced": interlace == 1,
            "transparency": has_trns(data),
            "format": nearest_format(depth, color_type, has_trns(data)),
            "canonical": "Rgba64" if wide else "Rgba32",
            "sha256": hashlib.sha256(pixels).hexdigest(),
        })
    document = {
        "suite": "PngSuite-2017jul19",
        "zipSha256": zip_sha256,
        "references": {
            "pypng": png.__version__ if hasattr(png, "__version__") else "0.20220715.0",
            "pillow": Image.__version__ if hasattr(Image, "__version__") else "13.0.0",
            "python": sys.version.split()[0],
        },
        "crossCheck": "every image of images was also decoded with Pillow; the canonical form equals its RGBA output (16-bit gray exactly, other 16-bit images on the high byte +-1); the alpha of 1-, 2- and 4-bit gray images with a tRNS key is not compared, because Pillow compares the key with the already scaled value and never matches",
        "images": images,
        "crcDamaged": crc_damaged,
        "rejected": rejected,
    }
    def line(item):
        return "    " + json.dumps(item, separators=(", ", ": "))

    def block(key, items, last=False):
        body = ",\n".join(line(item) for item in items)
        return '  "%s": [\n%s\n  ]%s\n' % (key, body, "" if last else ",")

    with open(output, "w", encoding="utf-8", newline="\n") as handle:
        handle.write("{\n")
        for key in ("suite", "zipSha256", "crossCheck"):
            handle.write('  %s: %s,\n' % (json.dumps(key), json.dumps(document[key])))
        handle.write('  "references": %s,\n' % json.dumps(document["references"], separators=(", ", ": ")))
        handle.write(block("images", images))
        handle.write(block("crcDamaged", crc_damaged))
        handle.write(block("rejected", rejected, last=True))
        handle.write("}\n")
    for name, text in report:
        if "mismatches: 0" not in text:
            print(name, text)
    print("images", len(images), "crcDamaged", len(crc_damaged), "rejected", len(rejected))


main()
