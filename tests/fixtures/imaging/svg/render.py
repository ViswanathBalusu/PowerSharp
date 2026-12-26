#!/usr/bin/env python3
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Draws the files of static/ and icons/ with a browser at twice their size, for the SVG visual tests (T14.26.03, TR-IMG-012).

Needs Chrome or Chromium (the variable CHROME names the program). It gets an empty profile and no network address; the files hold
everything they draw. Run: python3 render.py, or python3 render.py static/patterns.svg to draw only the files that changed. It writes references/<folder>-<name>.png and the list of files in manifest.json.
"""
import hashlib
import json
import os
import re
import struct
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
CHROME = os.environ.get("CHROME", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome")


# What PowerSharp does not draw yet. The test reports these files and fails when one of them looks right.
OPEN = {
    "static/filters-pixels.svg": "SvgDocument.Interpret has no rasterizer, so a filter that needs pixels is left out with PS1410.",
    "static/image-embedded.svg": "SvgDocument.Interpret does not draw image elements.",
    "static/patterns-fraction.svg": "The raster backend draws the pattern tile of 17.2 pixels 17 pixels wide, so the tiles drift from their places.",
}


def draw(source, target, profile):
    with open(source, encoding="utf-8") as file:
        width, height = map(int, re.search(r'width="(\d+)" height="(\d+)"', file.read()).groups())
    # A page with the picture in its corner: a window may not be as small as an icon.
    page = os.path.join(profile, "page.html")
    with open(page, "w", encoding="utf-8") as file:
        file.write(f'<!DOCTYPE html><style>html,body{{margin:0;background:transparent}}img{{display:block;width:{width}px;height:{height}px}}</style><img src="file://{source}">')
    shot = os.path.join(profile, "shot.png")
    command = [CHROME, "--headless=new", "--disable-gpu", f"--user-data-dir={profile}/data", "--no-first-run", "--disable-background-networking", "--disable-component-update", "--disable-sync",
               "--host-resolver-rules=MAP * ~NOTFOUND", "--hide-scrollbars", "--force-device-scale-factor=2", "--force-color-profile=srgb", "--window-size=600,400",
               "--default-background-color=00000000", f"--screenshot={shot}", f"file://{page}"]
    # The picture counts and not the exit code: without a display the browser can hang or fail after it wrote the picture.
    if os.path.exists(shot):
        os.remove(shot)
    try:
        subprocess.run(command, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=30)
    except subprocess.TimeoutExpired:
        pass
    crop(shot, target, 2 * width, 2 * height)


def crop(source, target, width, height):
    """Cuts the upper left corner out of an RGBA file and writes it with the smallest rows."""
    import zlib
    with open(source, "rb") as file:
        data = file.read()
    at, parts = 8, b""
    while at < len(data):
        size, kind = struct.unpack(">I4s", data[at:at + 8])
        if kind == b"IHDR":
            full, _, depth, color = struct.unpack(">IIBB", data[at + 8:at + 18])
        elif kind == b"IDAT":
            parts += data[at + 8:at + 8 + size]
        at += 12 + size
    assert depth == 8 and color in (2, 6)
    step = 4 if color == 6 else 3
    raw, stride, previous, rows = zlib.decompress(parts), full * step, bytes(full * step), []
    for y in range(height):
        kind, line = raw[y * (stride + 1)], bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for i in range(stride):
            left, up, corner = line[i - step] if i >= step else 0, previous[i], previous[i - step] if i >= step else 0
            estimate = left + up - corner
            nearest = min((abs(estimate - left), 0, left), (abs(estimate - up), 1, up), (abs(estimate - corner), 2, corner))[2]
            line[i] = (line[i] + (0, left, up, (left + up) // 2, nearest)[kind]) & 255
        previous = bytes(line)
        rows.append(previous[:width * step])
    if step == 3:
        rows = [b"".join(row[i:i + 3] + b"\xff" for i in range(0, len(row), 3)) for row in rows]
    candidates = []
    for up in (False, True):
        body, last = b"", bytes(width * 4)
        for row in rows:
            body += b"\2" + bytes((a - b) & 255 for a, b in zip(row, last)) if up else b"\0" + row
            last = row
        candidates.append(zlib.compress(body, 9))
    chunks = ((b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)), (b"sRGB", b"\0"), (b"IDAT", min(candidates, key=len)), (b"IEND", b""))
    with open(target, "wb") as file:
        file.write(b"\x89PNG\r\n\x1a\n" + b"".join(struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d)) for k, d in chunks))


def main():
    os.makedirs(os.path.join(HERE, "references"), exist_ok=True)
    version = subprocess.run([CHROME, "--version"], check=True, capture_output=True, text=True).stdout.strip()
    files = []
    with tempfile.TemporaryDirectory() as profile:
        for folder in ("static", "icons"):
            for name in sorted(os.listdir(os.path.join(HERE, folder))):
                source, reference = os.path.join(HERE, folder, name), f"references/{folder}-{name[:-4]}.png"
                if len(sys.argv) < 2 or f"{folder}/{name}" in sys.argv[1:]:
                    draw(source, os.path.join(HERE, reference), profile)
                with open(source, "rb") as file:
                    files.append({"path": f"{folder}/{name}", "sha256": hashlib.sha256(file.read()).hexdigest(), "reference": reference, **({"open": OPEN[f"{folder}/{name}"]} if f"{folder}/{name}" in OPEN else {})})
    manifest = {"schemaVersion": 1, "license": "MIT", "author": "PowerSharp team",
                "purpose": "SVG files written by hand, one subject of the static part of SVG 1.1 in each, and icons, with pictures of a browser at twice the size (T14.26.03, TR-IMG-012). render.py makes the pictures and this file. The test suite of the W3C is not here.",
                "browser": version, "files": files}
    with open(os.path.join(HERE, "manifest.json"), "w", encoding="utf-8") as file:
        file.write(json.dumps(manifest, indent=2) + "\n")


if __name__ == "__main__":
    main()
