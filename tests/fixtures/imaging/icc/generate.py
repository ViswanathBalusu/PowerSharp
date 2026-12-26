#!/usr/bin/env python3
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Makes manifest.json: ICC profiles after ICC.1:2022 and the colours that Little CMS gives for them (T14.26.04, TR-IMG-009, TR-IMG-026).

The profiles are written here, by code that shares nothing with PowerSharp or its tests. The colours come from `transicc`, the
command-line program of Little CMS: to its own sRGB profile, clipped to the range of sRGB, without a precalculated transform and without
black point compensation. Run: python3 generate.py > manifest.json
"""
import base64
import hashlib
import json
import os
import random
import re
import struct
import subprocess
import tempfile

D50 = (0.9642, 1.0, 0.8249)
# Two sets of colorants that add up to D50, one wider than sRGB and one near Display P3.
WIDE = ((0.60974, 0.31111, 0.01947), (0.20528, 0.62567, 0.06087), (0.14919, 0.06322, 0.74456))
SECOND = ((0.51512, 0.24120, -0.00105), (0.29198, 0.69225, 0.04189), (0.15710, 0.06655, 0.78406))
INTENTS = ("perceptual", "mediaRelativeColorimetric", "saturation", "iccAbsoluteColorimetric")


def s15(*values):
    return b"".join(struct.pack(">i", round(value * 65536)) for value in values)


def aligned(data):
    return data + b"\0" * (-len(data) % 4)


def xyz(values):
    return b"XYZ \0\0\0\0" + s15(*values)


def curve(*values):
    return b"curv\0\0\0\0" + struct.pack(f">I{len(values)}H", len(values), *values)


def parametric(kind, *values):
    return b"para\0\0\0\0" + struct.pack(">HH", kind, 0) + s15(*values)


def text(value, major):
    if major >= 4:
        encoded = value.encode("utf-16-be")
        return b"mluc\0\0\0\0" + struct.pack(">II4sII", 1, 12, b"enUS", len(encoded), 28) + encoded
    return b"desc\0\0\0\0" + struct.pack(">I", len(value) + 1) + value.encode() + b"\0" + bytes(78)


def notice(value, major):
    return text(value, major) if major >= 4 else b"text\0\0\0\0" + value.encode() + b"\0"


def profile(name, kind, space, pcs, major, tags, intent=0, white=D50):
    tags = [("desc", text(name, major)), ("cprt", notice("CC0", major)), ("wtpt", xyz(white)), *tags]
    offset = 128 + 4 + 12 * len(tags)
    table, body, places = struct.pack(">I", len(tags)), b"", {}
    for signature, data in tags:
        # Equal elements are stored once, as the specification allows.
        if data not in places:
            places[data] = offset + len(body)
            body += aligned(data)
        table += struct.pack(">4sII", signature.encode(), places[data], len(data))
    size = 128 + len(table) + len(body)
    header = struct.pack(">I4sBBH4s4s4s6H4s4sIIIQI", size, b"\0" * 4, major, 0x40 if major >= 4 else 0x20, 0, kind.encode(), space.encode(), pcs.encode(),
                         2026, 1, 1, 0, 0, 0, b"acsp", b"\0" * 4, 0, 0, 0, 0, intent) + s15(*D50)
    data = header + bytes(128 - len(header)) + table + body
    if major >= 4:
        # The identifier: MD5 of the profile with the flags, the intent and the identifier set to zero.
        blank = data[:44] + bytes(4) + data[48:64] + bytes(4) + data[68:84] + bytes(16) + data[100:]
        data = data[:84] + hashlib.md5(blank).digest() + data[100:]
    return data


def matrix(name, colorants, curves, major):
    tags = [(f"{c}XYZ", xyz(v)) for c, v in zip("rgb", colorants)] + [(f"{c}TRC", v) for c, v in zip("rgb", curves)]
    return profile(name, "mntr", "RGB ", "XYZ ", major, tags, intent=1)


def nodes(inputs, grid):
    for node in range(grid ** inputs):
        yield [node // grid ** (inputs - 1 - c) % grid / (grid - 1) for c in range(inputs)]


def lab16(color, v4):
    """L* 0 to 100, a* and b* -128 to 127, as 16-bit numbers of version 4 (table 13) or of a lut16Type (table 42)."""
    lightness, a, b = color
    scale = 65535 if v4 else 65280
    return [min(65535, max(0, round(v))) for v in (lightness / 100 * scale, (a + 128) / 255 * scale, (b + 128) / 255 * scale)]


def gain(x, power):
    return x ** power


def lut16(inputs, grid, color, power):
    data = b"mft2\0\0\0\0" + bytes((inputs, 3, grid, 0)) + s15(1, 0, 0, 0, 1, 0, 0, 0, 1) + struct.pack(">HH", 65, 2)
    for c in range(inputs):
        data += struct.pack(">65H", *(round(gain(i / 64, power + c / 20) * 65535) for i in range(65)))
    for node in nodes(inputs, grid):
        data += struct.pack(">3H", *lab16(color(node), False))
    return data + struct.pack(">6H", 0, 65535, 0, 65535, 0, 65535)


def lut8(inputs, grid, color, power):
    data = b"mft1\0\0\0\0" + bytes((inputs, 3, grid, 0)) + s15(1, 0, 0, 0, 1, 0, 0, 0, 1)
    for c in range(inputs):
        data += bytes(round(gain(i / 255, power + c / 20) * 255) for i in range(256))
    for node in nodes(inputs, grid):
        lightness, a, b = color(node)
        data += bytes(min(255, max(0, round(v))) for v in (lightness * 2.55, a + 128, b + 128))
    return data + bytes(range(256)) * 3


def lut_a_to_b(inputs, grid, color, first, middle, numbers, last):
    """A lutAToBType with all of its stages: A curves, a table, M curves, a matrix and B curves."""
    parts, offsets = b"", []
    table = bytes((grid,) * inputs) + bytes(16 - inputs) + bytes((2, 0, 0, 0)) + b"".join(struct.pack(">3H", *color(node)) for node in nodes(inputs, grid))
    for part in (aligned(last) * 3, s15(*numbers), aligned(middle) * 3, table, aligned(first) * inputs):
        offsets.append(32 + len(parts))
        parts += aligned(part)
    return b"mAB \0\0\0\0" + bytes((inputs, 3, 0, 0)) + struct.pack(">5I", *offsets) + parts


def print_on_paper(inks, lift=0.0):
    """Cyan, magenta, yellow and black that take light from each other: no real printer."""
    effects = ((0.45, -36, -46), (0.52, 72, -6), (0.08, -7, 88), (0.88, 0, 0))
    light, a, b = 1.0, 0.0, 0.0
    for ink, (dark, along_a, along_b) in zip(inks, effects):
        a = a * (1 - 0.35 * ink) + along_a * ink * light
        b = b * (1 - 0.35 * ink) + along_b * ink * light
        light *= 1 - dark * ink
    return lift + (100 - lift) * light, a * light, b * light


def scan(rgb):
    red, green, blue = rgb
    return 100 * (0.25 * red + 0.65 * green + 0.1 * blue), 70 * (red - green), 60 * (0.45 * red + 0.55 * green - blue)


def profiles():
    table = [round((i / 40) ** 1.8 * 65535) for i in range(41)]
    yield "rgb-v2-gamma", matrix("rgb-v2-gamma", WIDE, [curve(563)] * 3, 2), ()
    yield "rgb-v2-table", matrix("rgb-v2-table", SECOND, [curve(*table), curve(461), curve()], 2), ()
    yield "rgb-v4-para0", matrix("rgb-v4-para0", WIDE, [parametric(0, 1.8)] * 3, 4), ()
    yield "rgb-v4-para1", matrix("rgb-v4-para1", SECOND, [parametric(1, 2.2, 1.1, -0.1)] * 3, 4), ()
    yield "rgb-v4-para2", matrix("rgb-v4-para2", WIDE, [parametric(2, 2.0, 0.95, 0.02, 0.03)] * 3, 4), ()
    yield "rgb-v4-para3", matrix("rgb-v4-para3", SECOND, [parametric(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045)] * 3, 4), ()
    yield "rgb-v4-para4", matrix("rgb-v4-para4", WIDE, [parametric(4, 2.0, 0.9, 0.08, 0.3, 0.1, 0.02, 0.005)] * 3, 4), ()
    yield "gray-v2", profile("gray-v2", "mntr", "GRAY", "XYZ ", 2, [("kTRC", curve(461))], 1), ()
    yield "gray-v4", profile("gray-v4", "mntr", "GRAY", "XYZ ", 4, [("kTRC", parametric(0, 2.2))], 1), ()
    paper = (0.80, 0.83, 0.67)
    cmyk = [("A2B0", lut16(4, 5, lambda v: print_on_paper(v, 8), 0.8)), ("A2B1", lut16(4, 5, print_on_paper, 0.8))]
    yield "cmyk-v2-lut16", profile("cmyk-v2-lut16", "prtr", "CMYK", "Lab ", 2, cmyk, 0, paper), (0, 1)
    yield "cmyk-v2-lut8", profile("cmyk-v2-lut8", "prtr", "CMYK", "Lab ", 2, [("A2B0", lut8(4, 5, print_on_paper, 0.75))], 1, paper), (0,)
    straight = parametric(0, 1.0)
    v4 = lut_a_to_b(4, 5, lambda v: lab16(print_on_paper(v), True), parametric(0, 0.8), straight, (1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0), straight)
    yield "cmyk-v4-lutAToB", profile("cmyk-v4-lutAToB", "prtr", "CMYK", "Lab ", 4, [("A2B1", v4), ("A2B0", v4)], 1, paper), (0, 1)
    yield "rgb-v2-lut16", profile("rgb-v2-lut16", "scnr", "RGB ", "Lab ", 2, [("A2B0", lut16(3, 6, scan, 1.2))], 0), (0,)
    # Half of the numbers of PCSXYZ in the matrix: 1.0 is 32768 of 65535 there.
    numbers = [value / 1.99997 for value in (0.43, 0.38, 0.14, 0.22, 0.71, 0.06, 0.01, 0.09, 0.70)] + [0.001, 0.0015, 0.002]
    colors = lut_a_to_b(3, 4, lambda v: [round(65535 * w) for w in (0.92 * v[0] + 0.05 * v[1], 0.94 * v[1] + 0.04 * v[2] * v[0], 0.9 * v[2] + 0.1 * v[1] * v[1])],
                        curve(0, 14000, 36000, 65535), parametric(0, 2.2), numbers, straight)
    yield "rgb-v4-lutAToB", profile("rgb-v4-lutAToB", "mntr", "RGB ", "XYZ ", 4, [("A2B0", colors)], 0), (0,)


def inputs(channels, seed):
    """The corners, then colours at random: the numbers 0 to 255 of 8-bit samples."""
    corners = [[255 * (node >> c & 1) for c in range(channels)] for node in range(2 ** channels)]
    source = random.Random(seed)
    return corners + [[source.randrange(256) for _ in range(channels)] for _ in range(24)]


def without_compensation(data):
    """The same tables in a profile that says version 2: Little CMS scales the black of every perceptual conversion with a profile of version 4."""
    return data[:8] + b"\x02\x40" + data[10:]


def reference(path, screen, space, intent, colors):
    # transicc takes RGB and gray from 0 to 255 and inks in per cent.
    scale = 100 / 255 if space == "CMYK" else 1
    lines = "\n".join(" ".join(repr(value * scale) for value in color) for color in colors) + "\n"
    result = subprocess.run(["transicc", "-n", "-s", "-c0", f"-t{intent}", f"-i{path}", f"-o{screen}"], input=lines, capture_output=True, text=True, check=True)
    numbers = [float(value) for value in re.findall(r"-?\d+(?:\.\d+)?", result.stdout)]
    if len(numbers) != 3 * len(colors):
        raise SystemExit(f"{path}: {len(numbers)} numbers for {len(colors)} colours\n{result.stdout[:400]}{result.stderr[:400]}")
    return [numbers[at:at + 3] for at in range(0, len(numbers), 3)]


# sRGB as a profile of version 2: IEC 61966-2-1 on the white of D50, its curve in 4,096 steps.
SRGB = matrix("srgb-v2", ((0.43607, 0.22249, 0.01392), (0.38515, 0.71687, 0.09708), (0.14307, 0.06061, 0.71410)),
              [curve(*(round(65535 * (v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4)) for v in (i / 4095 for i in range(4096))))] * 3, 2)


def main():
    version = re.search(r"LittleCMS ([\d.]+)", subprocess.run(["transicc"], capture_output=True, text=True).stderr
                        + subprocess.run(["transicc"], capture_output=True, text=True).stdout).group(1)
    entries = []
    for index, (name, data, intents) in enumerate(profiles()):
        space = data[16:20].decode().strip()
        channels = {"RGB": 3, "GRAY": 1, "CMYK": 4}[space]
        colors = inputs(channels, index)
        with tempfile.TemporaryDirectory() as folder:
            path, screen = os.path.join(folder, "profile.icc"), os.path.join(folder, "srgb.icc")
            with open(path, "wb") as file:
                file.write(without_compensation(data))
            with open(screen, "wb") as file:
                file.write(SRGB)
            sets = [{"intent": INTENTS[i], "colors": [c + [round(v, 3) for v in r] for c, r in zip(colors, reference(path, screen, space, i, colors))]} for i in intents or (1,)]
        entry = {"name": name, "version": f"{data[8]}.{data[9] >> 4}", "class": data[12:16].decode().strip(), "colorSpace": space,
                 "connectionSpace": data[20:24].decode().strip(), "defaultIntent": INTENTS[data[67]], "lutIntents": [INTENTS[i] for i in intents],
                 "id": data[84:100].hex() if any(data[84:100]) else "", "sha256": hashlib.sha256(data).hexdigest(), "data": base64.b64encode(data).decode()}
        body = ",\n      ".join(json.dumps(s) for s in sets)
        entries.append("    " + json.dumps(entry)[:-1] + ', "references": [\n      ' + body + "\n    ]}")
    print('{\n  "schemaVersion": 1,\n  "license": "MIT",\n  "author": "PowerSharp team",')
    print('  "purpose": "ICC profiles made by code with reference colours (T14.26.04, TR-IMG-009, TR-IMG-026). A colour has its components as 8-bit samples, then red, green and blue of sRGB from 0 to 255. generate.py makes this file.",')
    print(f'  "cmm": "Little CMS {version}",')
    print('  "profiles": [\n' + ",\n".join(entries) + "\n  ]\n}")


if __name__ == "__main__":
    main()
