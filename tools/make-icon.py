#!/usr/bin/env python3
"""Skriver win/agentic-eye.ico: samma öga som win/PixelIcon.cs, i flera storlekar.

Pixelkonst skalas med hela faktorer (inga suddiga kanter). 16-48 som BMP (fungerar
med System.Drawing.Icon i .NET Framework), 256 som PNG. Kör om när ögat ändras.
"""
import pathlib
import struct
import zlib

EYE = [
    "................",
    "................",
    "................",
    ".....######.....",
    "...##......##...",
    "..#....##....#..",
    ".#....####....#.",
    "#....##..##....#",
    "#....##..##....#",
    ".#....####....#.",
    "..#....##....#..",
    "...##......##...",
    ".....######.....",
    "................",
    "................",
    "................",
]
EYE_COLOR = (0x00, 0xFF, 0x00, 0xFF)      # Theme.Bright
BACKGROUND = (0x05, 0x0A, 0x05, 0xFF)     # Theme.Background
CLEAR = (0, 0, 0, 0)


def cell(x, y):
    if EYE[y][x] == "#":
        return EYE_COLOR
    if min(x, 15 - x) + min(y, 15 - y) < 2:   # rundade hörn, som PixelIcon.Corner
        return CLEAR
    return BACKGROUND


def pixels(size):
    f = size // 16
    return [[cell(x // f, y // f) for x in range(size)] for y in range(size)]


def bmp(size):
    rows = pixels(size)
    header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    color = b"".join(bytes((b, g, r, a)) for row in reversed(rows) for (r, g, b, a) in row)
    stride = ((size + 31) // 32) * 4
    mask = bytearray()
    for row in reversed(rows):
        line = bytearray(stride)
        for x, (_, _, _, a) in enumerate(row):
            if a == 0:
                line[x // 8] |= 0x80 >> (x % 8)
        mask += line
    return header + color + bytes(mask)


def png(size):
    raw = b"".join(b"\0" + b"".join(bytes(p) for p in row) for row in pixels(size))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def main():
    images = [(s, bmp(s)) for s in (16, 32, 48, 64)] + [(256, png(256))]
    offset = 6 + 16 * len(images)
    out = bytearray(struct.pack("<HHH", 0, 1, len(images)))
    for size, data in images:
        out += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, data in images:
        out += data
    target = pathlib.Path(__file__).resolve().parent.parent / "win" / "agentic-eye.ico"
    target.write_bytes(out)
    print(f"{target} ({len(out)} byte)")


if __name__ == "__main__":
    main()
