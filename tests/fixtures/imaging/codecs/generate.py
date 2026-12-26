#!/usr/bin/env python3
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Makes manifest.json: small image files with the pixels that they hold (T14.26.01, TR-IMG-002 to TR-IMG-007).

The pictures are computed here. GIF, BMP and PNG files are written here from the pictures, so their pixels are known. TIFF files are written
here or converted by `tiffcp` of libtiff without loss; those with JPEG strips are read back by `tiff2rgba`. JPEG files come from `cjpeg`
and the library TurboJPEG, and `djpeg` or the library reads them back with the floating-point transform.
Run: python3 generate.py > manifest.json (TURBOJPEG names the library when it is not found by itself).
"""
import base64
import ctypes
import ctypes.util
import hashlib
import json
import os
import re
import struct
import subprocess
import tempfile
import zlib

WIDTH, HEIGHT = 37, 29


def color(x, y):
    """Soft colours, an edge and a dark disc, so that every coefficient and every predictor has work."""
    if (x - 25) ** 2 + (y - 9) ** 2 < 40:
        return 30, 40 + x, 90
    if x < 6:
        return 240, 200 - 3 * y, 20
    return 60 + 4 * x, 220 - 5 * y, (x * 3 + y * 4) % 256


RGB = [color(x, y) for y in range(HEIGHT) for x in range(WIDTH)]
PICTURES = {}
GRAY = [(r * 299 + g * 587 + b * 114) // 1000 for r, g, b in RGB]


def rgba(pixels, alpha=255):
    return bytes(v for p in pixels for v in (*p, alpha))


def run(program, data, *arguments):
    return subprocess.run([program, *arguments], input=data, capture_output=True, check=True).stdout


def b64(data):
    return base64.b64encode(data).decode()


def picture(pixels):
    """Keeps the pixels once and gives their name."""
    name = hashlib.sha256(pixels).hexdigest()[:12]
    PICTURES[name] = b64(zlib.compress(pixels, 9))
    return name


def entry(name, kind, data, layout, frames, width=WIDTH, height=HEIGHT, tolerance=0, **more):
    return {"name": name, "format": kind, "width": width, "height": height, "layout": layout, "tolerance": tolerance, **more, "file": b64(data),
            "frames": [picture(frame) for frame in frames]}


# ---------------------------------------------------------------- JPEG

def ppm(width, height, pixels):
    return b"P6 %d %d 255\n" % (width, height) + bytes(v for p in pixels for v in p)


def pnm(data):
    """The pixels of a PPM or PGM file as RGBA."""
    kind, width, height = re.match(rb"(P[56])\s+(\d+)\s+(\d+)\s+255\s", data).groups()
    body = data[-int(width) * int(height) * (3 if kind == b"P6" else 1):]
    if kind == b"P5":
        return b"".join(bytes((v, v, v, 255)) for v in body)
    return b"".join(body[i:i + 3] + b"\xff" for i in range(0, len(body), 3))


def turbo():
    path = os.environ.get("TURBOJPEG") or ctypes.util.find_library("turbojpeg") or "/opt/homebrew/lib/libturbojpeg.dylib"
    library = ctypes.CDLL(path)
    library.tj3Init.restype = ctypes.c_void_p
    library.tj3Set.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int]
    library.tj3Compress8.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int,
                                     ctypes.POINTER(ctypes.c_void_p), ctypes.POINTER(ctypes.c_size_t)]
    library.tj3DecompressHeader.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_size_t]
    library.tj3Decompress8.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_size_t, ctypes.c_char_p, ctypes.c_int, ctypes.c_int]
    return library


def inks(space):
    """A CMYK file, its colours stored as they are (3) or as YCCK (4), and the four samples of each pixel that the library reads."""
    library, cmyk = turbo(), 11
    samples = bytes(v for (r, g, b), k in zip(RGB, GRAY) for v in (r, g, b, 255 - k // 3))
    handle = library.tj3Init(0)
    for parameter, value in ((3, 92), (4, 0), (8, space)):
        assert library.tj3Set(handle, parameter, value) == 0
    buffer, size = ctypes.c_void_p(), ctypes.c_size_t()
    assert library.tj3Compress8(handle, samples, WIDTH, 0, HEIGHT, cmyk, ctypes.byref(buffer), ctypes.byref(size)) == 0
    data = ctypes.string_at(buffer, size.value)
    reader, pixels = library.tj3Init(1), ctypes.create_string_buffer(WIDTH * HEIGHT * 4)
    assert library.tj3DecompressHeader(reader, data, len(data)) == 0
    assert library.tj3Decompress8(reader, data, len(data), pixels, 0, cmyk) == 0
    return data, pixels.raw


def without_adobe(data):
    at = data.index(b"\xff\xee")
    return data[:at] + data[at + 2 + struct.unpack(">H", data[at + 2:at + 4])[0]:]


def exif(orientation):
    body = b"Exif\0\0" + struct.pack(">2sHIHHHIHHI", b"MM", 42, 8, 1, 0x112, 3, 1, orientation, 0, 0)
    return b"\xff\xe1" + struct.pack(">H", len(body) + 2) + body


def upright(pixels, width, height, orientation):
    """What a viewer shows of the stored pixels (Exif 3.0, tag Orientation)."""
    at = {1: lambda x, y: (x, y), 2: lambda x, y: (width - 1 - x, y), 3: lambda x, y: (width - 1 - x, height - 1 - y), 4: lambda x, y: (x, height - 1 - y),
          5: lambda x, y: (y, x), 6: lambda x, y: (y, height - 1 - x), 7: lambda x, y: (width - 1 - y, height - 1 - x), 8: lambda x, y: (width - 1 - y, x)}[orientation]
    columns, rows = (height, width) if orientation > 4 else (width, height)
    result = b"".join(pixels[4 * (v * width + u):4 * (v * width + u) + 4] for y in range(rows) for x in range(columns) for u, v in (at(x, y),))
    return columns, rows, result


def jpegs():
    source = ppm(WIDTH, HEIGHT, RGB)
    variants = {
        "444": ["-sample", "1x1"], "422": ["-sample", "2x1"], "440": ["-sample", "1x2"], "420": ["-sample", "2x2"], "411": ["-sample", "4x1"],
        "low-quality": ["-quality", "15"], "optimized": ["-optimize", "-sample", "2x2"], "restart-row": ["-restart", "1", "-sample", "2x2"],
        "restart-block": ["-restart", "2B", "-sample", "1x1"], "progressive-420": ["-progressive", "-sample", "2x2"], "progressive-444": ["-progressive", "-sample", "1x1"],
        "progressive-restart": ["-progressive", "-restart", "1", "-sample", "2x1"], "gray": ["-grayscale"], "gray-progressive": ["-grayscale", "-progressive"],
        "rgb": ["-rgb"], "arithmetic": ["-arithmetic", "-sample", "2x2"], "arithmetic-progressive": ["-arithmetic", "-progressive", "-sample", "1x1"],
    }
    for name, switches in variants.items():
        data = run("cjpeg", source, "-dct", "int", *(switches if "-quality" in switches else ["-quality", "90", *switches]))
        yield entry(f"jpeg-{name}", "jpeg", data, "rgba8", [pnm(run("djpeg", data, "-dct", "float", "-pnm"))], tolerance=1)

    # Two thirds of the entropy-coded data of a file without subsampling: the rows of whole blocks before the cut have to be right.
    data = run("cjpeg", source, "-dct", "int", "-quality", "90", "-sample", "1x1")
    yield entry("jpeg-truncated", "jpeg", data[:len(data) * 3 // 4], "rgba8", [pnm(run("djpeg", data, "-dct", "float", "-pnm"))], tolerance=1, rows=8)

    for name, space in (("cmyk", 3), ("ycck", 4)):
        data, samples = inks(space)
        # Adobe's files hold the inks inverted: 255 is no ink.
        yield entry(f"jpeg-{name}-adobe", "jpeg", data, "cmyk8", [bytes(255 - v for v in samples)], tolerance=1)
        if name == "cmyk":
            yield entry("jpeg-cmyk-plain", "jpeg", without_adobe(data), "cmyk8", [samples], tolerance=1)

    for orientation in range(1, 9):
        data = run("cjpeg", source, "-dct", "int", "-quality", "90", "-sample", "1x1")
        pixels = pnm(run("djpeg", data, "-dct", "float", "-pnm"))
        columns, rows, shown = upright(pixels, WIDTH, HEIGHT, orientation)
        yield entry(f"exif-orientation-{orientation}", "jpeg", data[:2] + exif(orientation) + data[2:], "rgba8", [shown], columns, rows, 1, orientation=orientation)


# ---------------------------------------------------------------- GIF

def lzw(indices, bits):
    """The LZW data of GIF89a appendix F, with a clear code at the start and whenever the table is full."""
    clear, end = 1 << bits, (1 << bits) + 1
    table, size, out, held, count = {}, bits + 1, bytearray(), 0, 0

    def put(code):
        nonlocal held, count
        held |= code << count
        count += size
        while count >= 8:
            out.append(held & 255)
            held >>= 8
            count -= 8

    put(clear)
    prefix = None
    for index in indices:
        if prefix is None:
            prefix = index
            continue
        if (prefix, index) in table:
            prefix = table[prefix, index]
            continue
        put(prefix)
        code = end + 1 + len(table)
        if code == 4096:
            put(clear)
            table, size = {}, bits + 1
        else:
            table[prefix, index] = code
            if code == 1 << size:
                size += 1
        prefix = index
    put(prefix)
    put(end)
    if count:
        out.append(held & 255)
    return bytes(out)


def blocks(data):
    return b"".join(bytes((len(data[i:i + 255]),)) + data[i:i + 255] for i in range(0, len(data), 255)) + b"\0"


def gif_frame(indices, box, bits, disposal=None, transparent=None, palette=None, interlaced=False, delay=0, cut=None):
    x, y, width, height = box
    if interlaced:
        order = [*range(0, height, 8), *range(4, height, 8), *range(2, height, 4), *range(1, height, 2)]
        indices = [v for row in order for v in indices[row * width:(row + 1) * width]]
    out = b""
    if disposal is not None or transparent is not None:
        out += b"\x21\xf9\x04" + struct.pack("<BHBB", ((disposal or 0) << 2) | (transparent is not None), delay, transparent or 0, 0)
    flags = (0x80 | (bits - 1) if palette else 0) | (0x40 if interlaced else 0)
    out += b"," + struct.pack("<4HB", x, y, width, height, flags) + b"".join(bytes(c) for c in palette or [])
    data = lzw(indices, max(2, bits))
    return out + bytes((max(2, bits),)) + (blocks(data) if cut is None else blocks(data)[:cut])


def gif(width, height, palette, frames, loops=None, version=b"GIF89a"):
    bits = max(1, (len(palette) - 1).bit_length())
    out = version + struct.pack("<HHBBB", width, height, 0x80 | 0x70 | (bits - 1), 0, 0) + b"".join(bytes(c) for c in palette)
    if loops is not None:
        out += b"\x21\xff\x0bNETSCAPE2.0\x03\x01" + struct.pack("<H", loops) + b"\0"
    return out + b"".join(frames) + b";"


def painted(indices, palette, transparent=None):
    return b"".join(b"\0\0\0\0" if i == transparent else bytes((*palette[i], 255)) for i in indices)


def gifs():
    palette = [(0, 0, 0), (255, 0, 0), (0, 160, 0), (30, 30, 255), (255, 255, 0), (0, 255, 255), (255, 0, 255), (255, 255, 255)]
    other = [(200 - 20 * i, 25 * i, 90 + 10 * i) for i in range(8)]
    plane = [(x // 3 + y // 4) % 8 for y in range(HEIGHT) for x in range(WIDTH)]
    box = (0, 0, WIDTH, HEIGHT)
    yield entry("gif-still", "gif", gif(WIDTH, HEIGHT, palette, [gif_frame(plane, box, 3)], version=b"GIF87a"), "rgba8", [painted(plane, palette)])
    yield entry("gif-interlaced", "gif", gif(WIDTH, HEIGHT, palette, [gif_frame(plane, box, 3, interlaced=True)]), "rgba8", [painted(plane, palette)])
    yield entry("gif-local-palette", "gif", gif(WIDTH, HEIGHT, palette, [gif_frame(plane, box, 3, palette=other)]), "rgba8", [painted(plane, other)])
    yield entry("gif-transparent", "gif", gif(WIDTH, HEIGHT, palette, [gif_frame(plane, box, 3, transparent=2)]), "rgba8", [painted(plane, palette, 2)])

    # More codes than the table holds, so that the encoder clears it in between.
    many = [(i, 255 - i, (i * 7) % 256) for i in range(256)]
    noise, state = [], 1
    for _ in range(97 * 83):
        state = (state * 1103515245 + 12345) % 2 ** 31
        noise.append(state >> 16 & 255)
    yield entry("gif-full-table", "gif", gif(97, 83, many, [gif_frame(noise, (0, 0, 97, 83), 8)]), "rgba8", [painted(noise, many)], 97, 83)
    yield entry("gif-truncated", "gif", gif(97, 83, many, [gif_frame(noise, (0, 0, 97, 83), 8, cut=7000)])[:-1], "rgba8", [painted(noise, many)], 97, 83, rows=40)

    # Four frames; every disposal acts on the frame after it. Loops: none, forever, three repeats.
    boxes = [box, (4, 3, 20, 15), (12, 8, 18, 17), (1, 1, 9, 9)]
    for disposal, loops in ((0, None), (1, 0), (2, 3), (3, 0)):
        canvas, shown, frames = [None] * (WIDTH * HEIGHT), [], []
        for number, (left, top, width, height) in enumerate(boxes):
            indices = [(number + x // 5 + y // 3) % 8 for y in range(height) for x in range(width)]
            transparent = 5 if number else None
            this = 1 if number == 0 else disposal
            before = list(canvas)
            for i, index in enumerate(indices):
                if index != transparent:
                    canvas[(top + i // width) * WIDTH + left + i % width] = index
            shown.append(b"".join(b"\0\0\0\0" if i is None else bytes((*palette[i], 255)) for i in canvas))
            frames.append(gif_frame(indices, (left, top, width, height), 3, this, transparent, delay=10 + number))
            if this == 2:
                for i in range(width * height):
                    canvas[(top + i // width) * WIDTH + left + i % width] = None
            elif this == 3:
                canvas = before
        yield entry(f"gif-disposal-{disposal}", "gif", gif(WIDTH, HEIGHT, palette, frames, loops), "rgba8", shown, delays=[100, 110, 120, 130])


# ---------------------------------------------------------------- BMP

def packed(values, bits, width):
    """Rows of numbers with 1, 4, 8, 16, 24 or 32 bits each, padded to four bytes; the last row first."""
    rows = []
    for at in range(0, len(values), width):
        row = values[at:at + width]
        if bits >= 8:
            data = b"".join(v.to_bytes(bits // 8, "little") for v in row)
        else:
            number = 0
            for v in row:
                number = number << bits | v
            total = (width * bits + 7) // 8
            data = (number << (total * 8 - width * bits)).to_bytes(total, "big")
        rows.append(data + b"\0" * (-len(data) % 4))
    return rows


def bmp(header, bits, body, colors=b"", compression=0, masks=(), top_down=False):
    height = -HEIGHT if top_down else HEIGHT
    if header == 12:
        info = struct.pack("<IHHHH", 12, WIDTH, HEIGHT, 1, bits)
    else:
        info = struct.pack("<IiiHHIIiiII", header, WIDTH, height, 1, bits, compression, len(body), 2835, 2835, len(colors) // 4, 0)
        if header >= 52 and header != 64:
            info += struct.pack("<4I", *masks, *([0] * (4 - len(masks))))[:header - 40]
        if header >= 108:
            info = info[:56] + b"sRGB"[::-1]
        info += b"\0" * (header - len(info))
        if header == 40 and masks:
            info += struct.pack(f"<{len(masks)}I", *masks)
    offset = 14 + len(info) + len(colors)
    return struct.pack("<2sIHHI", b"BM", offset + len(body), 0, 0, offset) + info + colors + body


def scaled(value, bits):
    return (value * 255 + ((1 << bits) - 1) // 2) // ((1 << bits) - 1)


def rle(indices, four):
    """Runs and literal pixels in turn, with a delta over a stretch of index 0 and an end of line after every row. Also gives the pixels that the deltas skip."""
    out, skipped = bytearray(), set()
    for y in range(HEIGHT - 1, -1, -1):
        row = indices[y * WIDTH:(y + 1) * WIDTH]
        x = 0
        while x < WIDTH:
            length = 1
            while x + length < WIDTH and row[x + length] == row[x]:
                length += 1
            if length >= 4 and row[x] == 0 and x + length < WIDTH:
                out += bytes((0, 2, length, 0))
                skipped.update(range(y * WIDTH + x, y * WIDTH + x + length))
                x += length
            elif length >= 3 or WIDTH - x < 5:
                out += bytes((length, row[x] * 17 if four else row[x]))
                x += length
            else:
                literal = row[x:x + 5]
                if four:
                    literal = [literal[0] << 4 | literal[1], literal[2] << 4 | literal[3], literal[4] << 4]
                out += bytes((0, 5, *literal)) + b"\0" * (len(literal) % 2)
                x += 5
        out += b"\0\0"
    return bytes(out[:-2]) + b"\0\1", skipped


def bmps():
    def rows(values, bits, top_down=False):
        data = packed(values, bits, WIDTH)
        return b"".join(data if top_down else reversed(data))

    def shown(colors):
        return rgba(colors)

    numbers = [b | g << 8 | r << 16 for r, g, b in RGB]
    for header in (12, 40, 52, 56, 64, 108, 124):
        more = {"open": "The header of OS/2 2.x is priority P2 (FR-IMG-310) and not decoded."} if header == 64 else {}
        yield entry(f"bmp-header-{header}", "bmp", bmp(header, 24, rows(numbers, 24)), "rgba8", [shown(RGB)], **more)
    yield entry("bmp-top-down", "bmp", bmp(40, 24, rows(numbers, 24, True), top_down=True), "rgba8", [shown(RGB)])
    yield entry("bmp-32", "bmp", bmp(40, 32, rows(numbers, 32)), "rgba8", [shown(RGB)])

    for bits in (1, 4, 8):
        colors = [((i * 37) % 256, (i * 91 + 20) % 256, 255 - i) for i in range(1 << bits)]
        indices = [(x // 2 + y) % (1 << bits) for y in range(HEIGHT) for x in range(WIDTH)]
        table = b"".join(bytes((b, g, r, 0)) for r, g, b in colors)
        yield entry(f"bmp-palette-{bits}", "bmp", bmp(40, bits, rows(indices, bits), table), "rgba8", [shown([colors[i] for i in indices])])
        core = b"".join(bytes((b, g, r)) for r, g, b in colors)
        yield entry(f"bmp-core-palette-{bits}", "bmp", bmp(12, bits, rows(indices, bits), core), "rgba8", [shown([colors[i] for i in indices])])
        if bits > 1:
            runs = [0 if 8 < x < 20 else x // 6 if y % 3 else (x * 5 + y) % 16 for y in range(HEIGHT) for x in range(WIDTH)]
            coded, skipped = rle(runs, bits == 4)
            # Nothing says what a skipped pixel shows; it is transparent (FR-IMG-314).
            pixels = b"".join(bytes(4) if at in skipped else bytes((*colors[i], 255)) for at, i in enumerate(runs))
            yield entry(f"bmp-rle-{bits}", "bmp", bmp(40, bits, coded, table, 1 if bits == 8 else 2), "rgba8", [pixels])

    def fields(name, bits, sizes, header, compression):
        masks, shift = [], sum(sizes)
        for size in sizes:
            shift -= size
            masks.append(((1 << size) - 1) << shift)
        reduced = [[c * ((1 << s) - 1) // 255 for c, s in zip((*p, (x * 6) % 256), sizes)] for x, p in enumerate(RGB)]
        values = []
        for samples in reduced:
            value = 0
            for sample, size in zip(samples, sizes):
                value = value << size | sample
            values.append(value)
        pixels = b"".join(bytes(scaled(v, s) for v, s in zip(p, sizes)) + (b"" if len(sizes) == 4 else b"\xff") for p in reduced)
        return entry(name, "bmp", bmp(header, bits, rows(values, bits), b"", compression, tuple(masks) if compression else ()), "rgba8", [pixels])

    yield fields("bmp-16-555", 16, (5, 5, 5), 40, 0)
    yield fields("bmp-16-565", 16, (5, 6, 5), 40, 3)
    yield fields("bmp-16-444-v3", 16, (4, 4, 4), 56, 3)
    yield fields("bmp-32-fields", 32, (8, 8, 8), 40, 3)
    yield fields("bmp-32-101010-v4", 32, (10, 10, 10), 108, 3)
    yield fields("bmp-32-alpha-mask-last-v5", 32, (8, 8, 8, 8), 124, 3)


# ---------------------------------------------------------------- TIFF

def tiff(width, height, bits, photometric, data, colors=None, extra=None, order="<"):
    tags = [(256, 4, [width]), (257, 4, [height]), (258, 3, bits), (259, 3, [1]), (262, 3, [photometric]), (273, 4, [8]), (277, 3, [len(bits)]), (278, 4, [height]),
            (279, 4, [len(data)]), (284, 3, [1])]
    if colors:
        tags.append((320, 3, colors))
    if photometric == 5:
        tags.append((332, 3, [1]))
    if extra is not None:
        tags.append((338, 3, [extra]))
    entries, tail = b"", b""
    start = 8 + len(data) + len(data) % 2
    after = start + 2 + 12 * len(tags) + 4
    for tag, kind, values in tags:
        packed_values = struct.pack(order + str(len(values)) + ("H" if kind == 3 else "I"), *values)
        if len(packed_values) <= 4:
            field = packed_values + b"\0" * (4 - len(packed_values))
        else:
            field = struct.pack(order + "I", after + len(tail))
            tail += packed_values
        entries += struct.pack(order + "HHI", tag, kind, len(values)) + field
    magic = b"II" if order == "<" else b"MM"
    return struct.pack(order + "2sHI", magic, 42, start) + data + b"\0" * (len(data) % 2) + struct.pack(order + "H", len(tags)) + entries + struct.pack(order + "I", 0) + tail


def convert(files, *switches, program="tiffcp"):
    with tempfile.TemporaryDirectory() as folder:
        paths = []
        for i, data in enumerate(files):
            paths.append(os.path.join(folder, f"{i}.tif"))
            with open(paths[-1], "wb") as file:
                file.write(data)
        target = os.path.join(folder, "out.tif")
        subprocess.run([program, *switches, *paths, target], check=True, stderr=subprocess.DEVNULL)
        with open(target, "rb") as file:
            return file.read()


def read_rgba(data):
    """The pixels of the uncompressed file that tiff2rgba writes on this computer."""
    order = "<" if data[:2] == b"II" else ">"
    at = struct.unpack(order + "I", data[4:8])[0]
    tags = {}
    for i in range(struct.unpack(order + "H", data[at:at + 2])[0]):
        tag, kind, count, value = struct.unpack(order + "HHII", data[at + 2 + 12 * i:at + 14 + 12 * i])
        letter = "H" if kind == 3 else "I"
        size = struct.calcsize(order + str(count) + letter)
        place = at + 10 + 12 * i if size <= 4 else value
        tags[tag] = struct.unpack(order + str(count) + letter, data[place:place + size]) if kind in (3, 4) else None
    return b"".join(data[offset:offset + count] for offset, count in zip(tags[273], tags[279]))


def bitplane(values, bits, width):
    rows = []
    for at in range(0, len(values), width):
        number = 0
        for v in values[at:at + width]:
            number = number << bits | v
        total = (width * bits + 7) // 8
        rows.append((number << (total * 8 - width * bits)).to_bytes(total, "big"))
    return b"".join(rows)


def tiffs():
    flat = bytes(v for p in RGB for v in p)
    rgb = tiff(WIDTH, HEIGHT, [8, 8, 8], 2, flat)
    truth = rgba(RGB)
    compressions = {"none": "none", "lzw": "lzw", "lzw-predictor": "lzw:2", "deflate": "zip", "deflate-predictor": "zip:2", "packbits": "packbits"}
    for name, compression in compressions.items():
        yield entry(f"tiff-rgb-{name}", "tiff", convert([rgb], "-c", compression, "-r", "7"), "rgba8", [truth])
        yield entry(f"tiff-rgb-{name}-tiles", "tiff", convert([rgb], "-c", compression, "-t", "-w", "16", "-l", "16"), "rgba8", [truth])
        if name in ("lzw", "deflate-predictor", "packbits"):
            yield entry(f"tiff-rgb-{name}-planes", "tiff", convert([rgb], "-c", compression, "-p", "separate", "-r", "10"), "rgba8", [truth])
    yield entry("tiff-tiles-planes", "tiff", convert([rgb], "-c", "lzw", "-t", "-w", "16", "-l", "32", "-p", "separate"), "rgba8", [truth])
    yield entry("tiff-big-endian", "tiff", convert([rgb], "-c", "lzw", "-B"), "rgba8", [truth])
    yield entry("tiff-bigtiff", "tiff", convert([rgb], "-c", "zip", "-8"), "rgba8", [truth])
    yield entry("tiff-bigtiff-big-endian", "tiff", convert([rgb], "-c", "packbits", "-8", "-B"), "rgba8", [truth])
    yield entry("tiff-fill-order-2", "tiff", convert([rgb], "-c", "lzw", "-f", "lsb2msb"), "rgba8", [truth],
                **{"open": "The reader turns the bits of FillOrder 2 round for the CCITT compressions only (FR-IMG-334); libtiff does it for LZW too."})

    for name, switches in (("jpeg-ycbcr", ["-c", "jpeg:90"]), ("jpeg-rgb", ["-c", "jpeg:r:90"]), ("jpeg-tiles", ["-c", "jpeg:90", "-t", "-w", "16", "-l", "16"])):
        data = convert([rgb], *switches)
        yield entry(f"tiff-{name}", "tiff", data, "rgba8", [read_rgba(convert([data], "-c", "none", program="tiff2rgba"))], tolerance=1)

    for bits in (1, 2, 4, 8):
        top = (1 << bits) - 1
        levels = [v * top // 255 for v in GRAY]
        shown = [255 * v // top for v in levels]
        for photometric, name in ((1, "black-is-0"), (0, "white-is-0")):
            stored = levels if photometric else [top - v for v in levels]
            data = tiff(WIDTH, HEIGHT, [bits], photometric, bitplane(stored, bits, WIDTH))
            for compression in ("none", "lzw", "zip", "packbits"):
                if compression == "none" or bits in (1, 8):
                    yield entry(f"tiff-gray-{bits}-{name}-{compression}", "tiff", convert([data], "-c", compression), "rgba8", [rgba([(v, v, v) for v in shown])])

    for bits in (4, 8):
        colors = [((i * 37) % 256, (i * 91 + 20) % 256, 255 - i % 256) for i in range(1 << bits)]
        indices = [(x // 2 + y * 3) % (1 << bits) for y in range(HEIGHT) for x in range(WIDTH)]
        table = [c[channel] * 257 for channel in range(3) for c in colors]
        data = tiff(WIDTH, HEIGHT, [bits], 3, bitplane(indices, bits, WIDTH), table)
        for compression in ("none", "lzw", "packbits"):
            yield entry(f"tiff-palette-{bits}-{compression}", "tiff", convert([data], "-c", compression), "rgba8", [rgba([colors[i] for i in indices])])

    deep = [(r * 257 + x % 200 - 100 if 0 < r < 255 else r * 257, g * 257, b * 257) for x, (r, g, b) in enumerate(RGB)]
    wide = b"".join(struct.pack("<4H", *p, 65535) for p in deep)
    for order, switch in (("<", "-L"), (">", "-B")):
        data = tiff(WIDTH, HEIGHT, [16, 16, 16], 2, b"".join(struct.pack(order + "3H", *p) for p in deep), order=order)
        for compression in ("none", "lzw:2", "zip:2"):
            yield entry(f"tiff-rgb-16-{'little' if order == '<' else 'big'}-{compression.replace(':', '-')}", "tiff", convert([data], switch, "-c", compression), "rgba16", [wide])

    straight = b"".join(bytes((*p, (i * 5) % 256)) for i, p in enumerate(RGB))
    yield entry("tiff-rgb-alpha", "tiff", convert([tiff(WIDTH, HEIGHT, [8] * 4, 2, straight, extra=2)], "-c", "lzw:2"), "rgba8", [straight])
    ink = bytes(v for (r, g, b), k in zip(RGB, GRAY) for v in (255 - r, 255 - g, 255 - b, k // 4))
    for compression in ("none", "lzw", "zip:2"):
        yield entry(f"tiff-cmyk-{compression.replace(':', '-')}", "tiff", convert([tiff(WIDTH, HEIGHT, [8] * 4, 5, ink)], "-c", compression), "cmyk8", [ink])

    second = [(b, r, g) for r, g, b in RGB]
    pages = convert([rgb, tiff(WIDTH, HEIGHT, [8, 8, 8], 2, bytes(v for p in second for v in p))], "-c", "lzw")
    yield entry("tiff-pages", "tiff", pages, "rgba8", [truth, rgba(second)])


# ---------------------------------------------------------------- PNG

def chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))


def scan(pixels, width, size):
    return b"".join(b"\0" + pixels[at:at + width * size] for at in range(0, len(pixels), width * size))


def png(width, height, depth, kind, pixels, size, before=(), after=()):
    body = b"".join(chunk(*c) for c in before)
    data = chunk(b"IDAT", zlib.compress(scan(pixels, width, size), 9))
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, depth, kind, 0, 0, 0)) + body + data + b"".join(chunk(*c) for c in after) + chunk(b"IEND", b"")


def pngs():
    truth = rgba(RGB)
    orientation = exif(6)[10:]
    columns, rows, shown = upright(truth, WIDTH, HEIGHT, 6)
    yield entry("png-exif", "png", png(WIDTH, HEIGHT, 8, 6, truth, 4, [(b"eXIf", orientation)]), "rgba8", [shown], columns, rows, orientation=6)

    # Code points of ITU-T H.273 for sRGB, and the light of the display that made the picture: neither changes a pixel.
    light = [(b"cICP", bytes((1, 13, 0, 1))), (b"mDCV", struct.pack(">8H2I", 34000, 16000, 13250, 34500, 7500, 3000, 15635, 16450, 10000000, 1)), (b"cLLI", struct.pack(">II", 10000000, 4000000))]
    yield entry("png-cicp-srgb", "png", png(WIDTH, HEIGHT, 8, 6, truth, 4, light), "rgba8", [truth])

    # An animation (PNG third edition, 4.9): every pair of a disposal and a blend.
    frames, canvas, previous, sequence, parts = [], [(0, 0, 0, 0)] * (WIDTH * HEIGHT), None, 0, []
    steps = [((0, 0, WIDTH, HEIGHT), 0, 0), ((3, 2, 18, 15), 1, 1), ((10, 6, 20, 18), 2, 0), ((5, 5, 12, 12), 2, 1), ((14, 1, 16, 20), 1, 0), ((0, 12, 30, 10), 0, 1)]
    for number, ((left, top, width, height), dispose, blend) in enumerate(steps):
        # Alpha is 0 or 255, so that a blend is exact.
        pixels = [((60 * number + 5 * x) % 256, (9 * y) % 256, 40 * number, 0 if number and (x + y) % 3 == 0 else 255) for y in range(height) for x in range(width)]
        previous = list(canvas)
        for i, pixel in enumerate(pixels):
            if blend == 0 or pixel[3]:
                canvas[(top + i // width) * WIDTH + left + i % width] = pixel
        frames.append(b"".join(bytes(p) if p[3] else b"\0\0\0\0" for p in canvas))
        if dispose == 1:
            for i in range(width * height):
                canvas[(top + i // width) * WIDTH + left + i % width] = (0, 0, 0, 0)
        elif dispose == 2:
            canvas = previous
        parts.append(((left, top, width, height), dispose, blend, b"".join(bytes(p) for p in pixels)))
    out, sequence = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", WIDTH, HEIGHT, 8, 6, 0, 0, 0)) + chunk(b"acTL", struct.pack(">II", len(parts), 2)), 0
    for number, ((left, top, width, height), dispose, blend, pixels) in enumerate(parts):
        out += chunk(b"fcTL", struct.pack(">5I2H2B", sequence, width, height, left, top, 1 + number, 10, dispose, blend))
        sequence += 1
        data = zlib.compress(scan(pixels, width, 4), 9)
        if number:
            out += chunk(b"fdAT", struct.pack(">I", sequence) + data)
            sequence += 1
        else:
            out += chunk(b"IDAT", data)
    yield entry("png-animation", "png", out + chunk(b"IEND", b""), "rgba8", frames, delays=[100, 200, 300, 400, 500, 600])


# Files with chroma. Both decoders round every sample of a component to a whole number, and where they round one the other way red or blue moves by 1.4 or
# 1.8, which is 2 or 3 after the last rounding. Files of gray, red, green and blue, and inks are within 1.
CHROMA = {
    *(f"jpeg-{name}" for name in ("444", "422", "440", "420", "411", "optimized", "restart-row", "restart-block", "progressive-420", "progressive-444", "progressive-restart",
                                  "arithmetic", "arithmetic-progressive", "truncated", "ycck-adobe")),
    *(f"exif-orientation-{orientation}" for orientation in range(1, 9)), "tiff-jpeg-ycbcr", "tiff-jpeg-tiles",
}


def main():
    version = subprocess.run(["cjpeg", "-version"], capture_output=True, text=True)
    turbo_version = re.search(r"version ([\d.]+)", version.stdout + version.stderr).group(1)
    usage = subprocess.run(["tiffcp", "-h"], capture_output=True, text=True)
    libtiff = re.search(r"LIBTIFF, Version ([\d.]+)", usage.stdout + usage.stderr).group(1)
    entries = [*jpegs(), *gifs(), *bmps(), *tiffs(), *pngs()]
    for item in entries:
        if item["name"] in CHROMA:
            item.update(open="A sample of chroma that is rounded the other way moves red or blue by more than the 1 of 255 that TR-IMG-003 allows.", openTolerance=3)
    print('{\n  "schemaVersion": 1,\n  "license": "MIT",\n  "author": "PowerSharp team",')
    print('  "purpose": "Image files made by code with the pixels they hold (T14.26.01, TR-IMG-002 to TR-IMG-007). file: base64. frames: names of pictures. pictures: pixels, compressed with zlib, in base64; layout: rgba8, rgba16 (least significant byte first) or cmyk8 (255 is full ink). tolerance: the largest difference of a sample. rows: only the rows before it count, as the file is cut off. orientation: the frames are upright. open: what the decoder does not do yet; openTolerance: the difference that it stays within. generate.py makes this file.",')
    print(f'  "references": {{"jpeg": "libjpeg-turbo {turbo_version}, floating-point transform", "tiff": "libtiff {libtiff}", "others": "computed by generate.py"}},')
    print('  "files": [\n' + ",\n".join("    " + json.dumps(item) for item in entries) + "\n  ],")
    print('  "pictures": {\n' + ",\n".join(f'    "{name}": "{data}"' for name, data in PICTURES.items()) + "\n  }\n}")


if __name__ == "__main__":
    main()
