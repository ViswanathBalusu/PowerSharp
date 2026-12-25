#!/usr/bin/env python3
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Makes the vectors of manifest.json with encoders that are not PowerSharp's (T31.04.08, TR-IMP-003).

Needs Ghostscript (`gs`, or the program that the variable GS names; the encoding filters of the PostScript language) and OpenJPEG (`opj_compress`). The pictures
are computed here. The vectors of the standards stay as they are in the manifest: this script replaces only those with
"encoder" and prints the file. Run: python3 generate.py manifest.json > new.json
"""
import base64
import json
import os
import subprocess
import sys
import tempfile

GRAY = (32, 16)


def bits(width, height, dot):
    """A picture of one bit for each pixel, 1 is white; every row starts at a byte."""
    rows = bytearray()
    for y in range(height):
        row = 0
        for x in range(width):
            row = (row << 1) | (0 if dot(x, y) else 1)
        rows += (row << (-width % 8)).to_bytes((width + 7) // 8, "big")
    return bytes(rows)


def samples(width, height, colors):
    """Smooth ramps with an edge, so that each predictor has something to do."""
    return bytes((x * 5 + y * 3 + c * 40 + (60 if x > y * 2 else 0)) % 256 for y in range(height) for x in range(width) for c in range(colors))


def ghostscript(data, filter_name, parameters):
    """Encodes with a filter of the PostScript interpreter."""
    record = "0 " if filter_name == "RunLengthEncode" else ""  # its record size: the runs may cross any border
    with tempfile.TemporaryDirectory() as folder:
        source, target, program = (os.path.join(folder, name) for name in ("in", "out", "run.ps"))
        with open(source, "wb") as file:
            file.write(data)
        with open(program, "w", encoding="ascii") as file:
            file.write(
                f"/target ({target}) (w) file def /encode target << {parameters} >> {record}/{filter_name} filter def "
                f"/source ({source}) (r) file def /buffer 65535 string def "
                "{ source buffer readstring exch encode exch writestring not { exit } if } loop encode closefile target closefile quit\n")
        subprocess.run([os.environ.get("GS", "gs"), "-q", "-dNODISPLAY", "-dBATCH", "-dNOSAFER", program], check=True)
        with open(target, "rb") as file:
            return file.read()


def openjpeg(data, width, height, colors, suffix):
    """Encodes without loss: the reversible transform and one layer."""
    with tempfile.TemporaryDirectory() as folder:
        source = os.path.join(folder, "in.pgm" if colors == 1 else "in.ppm")
        target = os.path.join(folder, "out." + suffix)
        with open(source, "wb") as file:
            file.write(f"P{5 if colors == 1 else 6}\n{width} {height}\n255\n".encode("ascii") + data)
        subprocess.run(["opj_compress", "-i", source, "-o", target, "-n", "3"], check=True, stdout=subprocess.DEVNULL)
        with open(target, "rb") as file:
            return file.read()


def vectors():
    text = b"PowerSharp filter vector. " * 6 + bytes(range(256)) + b"\0" * 200
    for name, encoder in (("ASCIIHexDecode", "ASCIIHexEncode"), ("ASCII85Decode", "ASCII85Encode"), ("RunLengthDecode", "RunLengthEncode"), ("LZWDecode", "LZWEncode"), ("FlateDecode", "FlateEncode")):
        yield name, "", ghostscript(text, encoder, ""), text, 0
    yield "LZWDecode", "/EarlyChange 0", ghostscript(text, "LZWEncode", "/EarlyChange 0"), text, 0

    width, height = GRAY
    for colors in (1, 3):
        data = samples(width, height, colors)
        for predictor in (2, 10, 11, 12, 13, 14, 15):
            parameters = f"/Predictor {predictor} /Colors {colors} /Columns {width}"
            yield "FlateDecode", parameters, ghostscript(data, "FlateEncode", parameters), data, 0
        yield "LZWDecode", f"/Predictor 2 /Colors {colors} /Columns {width}", ghostscript(data, "LZWEncode", f"/Predictor 2 /Colors {colors} /Columns {width}"), data, 0

    width, height = 100, 60
    disc = bits(width, height, lambda x, y: 100 < (x - 45) ** 2 + (y - 30) ** 2 < 625 or (x // 7 + y // 5) % 9 == 0)
    for parameters in ("/K -1", "/K -1 /EncodedByteAlign true", "/K -1 /BlackIs1 true", "/K 0", "/K 0 /EndOfLine true", "/K 0 /EncodedByteAlign true", "/K 4 /EndOfLine true", "/K 0 /EndOfBlock false"):
        parameters += f" /Columns {width} /Rows {height}"
        yield "CCITTFaxDecode", parameters, ghostscript(disc, "CCITTFaxEncode", parameters), disc, 0
    wide = bits(2700, 3, lambda x, y: y == 1 and 20 < x < 2600)
    yield "CCITTFaxDecode", "/K 0 /Columns 2700 /Rows 3", ghostscript(wide, "CCITTFaxEncode", "/K 0 /Columns 2700 /Rows 3"), wide, 0

    width, height = GRAY
    for colors in (1, 3):
        data = bytes(40 + x * 3 + y * 2 + c * 30 for y in range(height) for x in range(width) for c in range(colors))
        encoded = ghostscript(data, "DCTEncode", f"/Columns {width} /Rows {height} /Colors {colors} /QFactor 0.1 /HSamples [{'1 ' * colors}] /VSamples [{'1 ' * colors}]")
        yield "DCTDecode", "", encoded, data, 4
        for suffix in ("j2k", "jp2"):
            yield "JPXDecode", "", openjpeg(data, width, height, colors, suffix), data, 0


def main():
    with open(sys.argv[1], encoding="utf-8") as file:
        manifest = json.load(file)
    made = []
    for name, parameters, encoded, decoded, tolerance in vectors():
        entry = {
            "id": f"{'openjpeg' if name == 'JPXDecode' else 'ghostscript'}-{len(made) + 1:02}",
            "filter": name,
            "encoder": "OpenJPEG" if name == "JPXDecode" else "Ghostscript",
            "license": "MIT",
        }
        if parameters:
            entry["parameters"] = parameters
        if tolerance:
            entry["tolerance"] = tolerance
        entry["encoded"] = base64.b64encode(encoded).decode("ascii")
        entry["decoded"] = base64.b64encode(decoded).decode("ascii")
        made.append(entry)
    manifest["vectors"] = [vector for vector in manifest["vectors"] if "encoder" not in vector] + made
    print(json.dumps(manifest, indent=2, ensure_ascii=False))


main()
