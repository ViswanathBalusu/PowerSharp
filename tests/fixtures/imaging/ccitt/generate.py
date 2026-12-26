#!/usr/bin/env python3
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Makes manifest.json: CCITT streams and TIFF files of encoders that are not PowerSharp's (T14.26.04, TR-IMG-025).

Needs Ghostscript (`gs`, or the program that the variable GS names; its filter CCITTFaxEncode takes the parameters of a PDF file) and
the tool `tiffcp` of libtiff. The pictures are computed here. A stream that Ghostscript itself does not decode to its picture is left
out and named on the error output. Run: python3 generate.py > manifest.json
"""
import base64
import itertools
import json
import os
import re
import struct
import subprocess
import sys
import tempfile

GS = os.environ.get("GS", "gs")


def picture(width, height, dot):
    """One bit for each pixel, 1 is black; every row starts at a byte and ends with zero bits."""
    rows = bytearray()
    for y in range(height):
        row = 0
        for x in range(width):
            row = (row << 1) | (1 if dot(x, y) else 0)
        rows += (row << (-width % 8)).to_bytes((width + 7) // 8, "big")
    return bytes(rows)


def black_rows(data, width, black):
    """The rows with 1 for black and zero bits after the width, which a decoder may fill as it likes."""
    stride = (width + 7) // 8
    last = 0xFF & (0xFF << (-width % 8))
    return bytes((b if black else ~b) & (last if i % stride == stride - 1 else 0xFF) for i, b in enumerate(data))


def shapes(x, y):
    """A frame, a disc, a slanted line, a fine pattern, an empty row and a full one: every mode of T.6 occurs."""
    if y in (12, 13):
        return False
    if y == 14:
        return True
    if y > 20 and x > 40:
        return (x * 7 + y * 3) % 5 < 2
    return x in (0, 60) or (x - 18) ** 2 + (y - 7) ** 2 < 30 or abs(x - 2 * y - 24) < 2


PICTURES = {
    "shapes": (61, 27, picture(61, 27, shapes)),
    # Runs longer than 2,560 pixels need the extended make-up codes more than once.
    "wide": (5400, 4, picture(5400, 4, lambda x, y: (y == 1 and x > 70) or (y == 2 and 100 < x < 5300) or (y == 3 and x % 1800 < 900))),
}


def dictionary(columns, parameters):
    entries = {"Columns": columns, **parameters}
    return "<< " + " ".join(f"/{key} {str(value).lower()}" for key, value in entries.items()) + " >>"


def postscript(program, folder):
    subprocess.run([GS, "-q", "-dNODISPLAY", "-dBATCH", "-dNOPAUSE", "-dSAFER", f"--permit-file-all={folder}/", "-c", program], check=True)


def run_filter(name, data, columns, parameters):
    with tempfile.TemporaryDirectory() as folder:
        source, target = os.path.join(folder, "in"), os.path.join(folder, "out")
        with open(source, "wb") as file:
            file.write(data)
        settings = dictionary(columns, parameters)
        if name == "encode":
            postscript(f"/i ({source}) (r) file def /o ({target}) (w) file def /f o {settings} /CCITTFaxEncode filter def "
                       "/s 4096 string def { i s readstring exch f exch writestring not {exit} if } loop f closefile o closefile", folder)
        else:
            postscript(f"/i ({source}) (r) file {settings} /CCITTFaxDecode filter def /o ({target}) (w) file def "
                       "/s 4096 string def { i s readstring exch o exch writestring not {exit} if } loop o closefile", folder)
        with open(target, "rb") as file:
            return file.read()


def streams():
    for name, k in itertools.product(PICTURES, (-1, 0, 1, 4)):
        width, height, golden = PICTURES[name]
        for align, line, block, black in itertools.product((False, True), repeat=4):
            if name == "wide" and (align or black):
                continue
            parameters = {"K": k, "EncodedByteAlign": align, "EndOfLine": line, "EndOfBlock": block, "BlackIs1": black}
            samples = black_rows(golden, width, black)
            data = run_filter("encode", samples, width, parameters)
            try:
                decoded = run_filter("decode", data, width, parameters | {"Rows": height})
            except subprocess.CalledProcessError:
                decoded = None
            if decoded is None or black_rows(decoded[: len(samples)], width, black) != golden:
                print(f"left out, Ghostscript does not read it back: {name} {parameters}", file=sys.stderr)
                continue
            yield {"picture": name, "k": k, "encodedByteAlign": align, "endOfLine": line, "endOfBlock": block, "blackIs1": black,
                   "data": base64.b64encode(data).decode()}


def tiff(width, height, data):
    """An uncompressed bilevel TIFF file, 0 is white."""
    tags = [(256, 4, width), (257, 4, height), (258, 3, 1), (259, 3, 1), (262, 3, 0), (273, 4, 8), (277, 3, 1), (278, 4, height), (279, 4, len(data))]
    body = data + b"\0" * (len(data) % 2)
    entries = b"".join(struct.pack("<HHII", tag, kind, 1, value) for tag, kind, value in tags)
    return struct.pack("<2sHI", b"II", 42, 8 + len(body)) + body + struct.pack("<H", len(tags)) + entries + struct.pack("<I", 0)


def tiffs():
    for name, compression, order in itertools.product(PICTURES, ("g3:1d", "g3:2d", "g3:1d:fill", "g3:2d:fill", "g4"), ("msb2lsb", "lsb2msb")):
        width, height, golden = PICTURES[name]
        with tempfile.TemporaryDirectory() as folder:
            source, target = os.path.join(folder, "in.tif"), os.path.join(folder, "out.tif")
            with open(source, "wb") as file:
                file.write(tiff(width, height, golden))
            subprocess.run(["tiffcp", "-c", compression, "-f", order, "-r", "10", source, target], check=True)
            with open(target, "rb") as file:
                yield {"picture": name, "compression": compression, "fillOrder": order, "data": base64.b64encode(file.read()).decode()}


def lines(items):
    return ",\n".join("    " + json.dumps(item) for item in items)


def main():
    ghostscript = subprocess.run([GS, "--version"], check=True, capture_output=True, text=True).stdout.strip()
    usage = subprocess.run(["tiffcp", "-h"], capture_output=True, text=True)
    libtiff = re.search(r"LIBTIFF, Version ([\d.]+)", usage.stdout + usage.stderr).group(1)
    pictures = [{"name": n, "columns": w, "rows": h, "black": base64.b64encode(d).decode()} for n, (w, h, d) in PICTURES.items()]
    print('{\n  "schemaVersion": 1,\n  "license": "MIT",\n  "author": "PowerSharp team",')
    print('  "purpose": "CCITT streams with every combination of the parameters of a PDF filter, and TIFF files, with their pictures (T14.26.04, TR-IMG-025). black: the rows of a picture, 1 is black. generate.py makes this file.",')
    print(f'  "encoders": {{"streams": "Ghostscript {ghostscript}, CCITTFaxEncode", "tiff": "tiffcp of libtiff {libtiff}"}},')
    print('  "pictures": [\n' + lines(pictures) + '\n  ],')
    print('  "streams": [\n' + lines(streams()) + '\n  ],')
    print('  "tiff": [\n' + lines(tiffs()) + "\n  ]\n}")


if __name__ == "__main__":
    main()
