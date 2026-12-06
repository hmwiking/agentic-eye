"""Grön fosfor i terminalen: färger, pixelbanner och loggrader.

Färg bara när strömmen är en tty, och aldrig när NO_COLOR är satt (https://no-color.org).
"""
import os
import sys
import time

# 256-färgspaletten, från ljusast till mörkast.
BRIGHT, MAIN, MID, DIM, DARK, PALE = 46, 40, 34, 28, 22, 157
AMBER, RED = 214, 196


def use_color(stream=None):
    stream = stream or sys.stdout
    if "NO_COLOR" in os.environ or os.environ.get("TERM") == "dumb":
        return False
    try:
        return stream.isatty()
    except (AttributeError, ValueError):
        return False


class Paint:
    """Färgar text om färg är påslagen, annars lämnas texten orörd."""

    def __init__(self, enabled):
        self.enabled = enabled

    def __call__(self, text, color, bold=False):
        if not self.enabled:
            return text
        return f"\x1b[{'1;' if bold else ''}38;5;{color}m{text}\x1b[0m"


# Bitmappar ritas med halvblock: två pixelrader blir en textrad, så pixlarna blir ungefär kvadratiska.
EYE = [
    "........#########........",
    ".....###.........###.....",
    "...##.....#####.....##...",
    ".##......#######......##.",
    "#.......###...###.......#",
    "#.......###...###.......#",
    ".##......#######......##.",
    "...##.....#####.....##...",
    ".....###.........###.....",
    "........#########........",
]

FONT = {
    "A": [".#.", "#.#", "###", "#.#", "#.#"],
    "C": [".##", "#..", "#..", "#..", ".##"],
    "E": ["###", "#..", "##.", "#..", "###"],
    "G": [".##", "#..", "#.#", "#.#", ".##"],
    "I": ["###", ".#.", ".#.", ".#.", "###"],
    "N": ["#.#", "###", "###", "#.#", "#.#"],
    "T": ["###", ".#.", ".#.", ".#.", ".#."],
    "Y": ["#.#", "#.#", ".#.", ".#.", ".#."],
    "-": ["...", "...", "###", "...", "..."],
    " ": ["...", "...", "...", "...", "..."],
}


def text_bitmap(text):
    rows = [""] * 5
    for i, ch in enumerate(text.upper()):
        glyph = FONT.get(ch, FONT[" "])
        for r in range(5):
            rows[r] += ("." if i else "") + glyph[r]
    return rows


def half_blocks(bitmap):
    """Bitmapp ('#' = tänd) till textrader med ▀ ▄ █."""
    rows = list(bitmap)
    if len(rows) % 2:
        rows.append("." * len(rows[0]))
    lines = []
    for top, bottom in zip(rows[::2], rows[1::2]):
        line = ""
        for a, b in zip(top, bottom):
            line += {(True, True): "█", (True, False): "▀", (False, True): "▄"}.get((a == "#", b == "#"), " ")
        lines.append(line.rstrip())
    return lines


def _middle(text, room):
    """Kortar i mitten: början och slutet av en sökväg är det intressanta."""
    text = str(text)
    if len(text) <= room:
        return text
    if room <= 1:
        return "…"[:room]
    head = (room - 1) // 2
    return text[:head] + "…" + text[len(text) - (room - 1 - head):]


def banner(paint, version, fields, width=None):
    """
    Ögat till vänster, loggan och fälten till höger. fields är (etikett, värde)-par.
    Anpassar sig efter terminalens bredd: utan öga, och till sist bara en textrad, så att inget bryts.
    """
    import shutil
    width = width or shutil.get_terminal_size((100, 24)).columns
    eye = half_blocks(EYE)
    logo = half_blocks(text_bitmap("agentic-eye"))
    eye_width = max(len(line) for line in eye)
    logo_width = max(len(line) for line in logo)
    subtitle = f"v{version} · delning mellan VM och agent"
    out = [""]
    if width >= 2 + eye_width + 4 + logo_width + 1:
        right = [""] + logo + [paint(subtitle, DIM)]
        shades = [MID, MAIN, BRIGHT, BRIGHT, MAIN, MID]
        for i in range(max(len(eye), len(right))):
            left = eye[i] if i < len(eye) else ""
            shade = shades[i] if i < len(shades) else MID
            text = right[i] if i < len(right) else ""
            if 1 <= i <= len(logo):
                text = paint(text, BRIGHT, bold=True)
            out.append("  " + paint(left.ljust(eye_width), shade) + "    " + text)
        rule = eye_width + 4 + 44
    elif width >= 2 + logo_width + 1:
        out += ["  " + paint(line, BRIGHT, bold=True) for line in logo]
        out.append("  " + paint(_middle(subtitle, width - 3), DIM))
        rule = logo_width
    else:
        out.append("  " + paint("◉ AGENTIC-EYE", BRIGHT, bold=True) + paint(_middle(f" v{version}", max(width - 16, 0)), DIM))
        rule = 13
    rule = max(min(rule, width - 3), 1)
    out.append("  " + paint("─" * rule, DARK))
    label_width = max((len(k) for k, _ in fields), default=0)
    room = width - 3 - label_width - 4
    for key, value in fields:
        if room >= 8:
            out.append("  " + paint(f"{key.upper():<{label_width}}", DIM) + paint("  ▸ ", DARK)
                       + paint(_middle(value, room), PALE))
        else:
            out.append("  " + paint(_middle(f"{key}: {value}", max(width - 3, 1)), PALE))
    out.append("  " + paint("─" * rule, DARK))
    return "\n".join(out)


LEVELS = {"info": MAIN, "ok": BRIGHT, "wait": DIM, "warn": AMBER, "error": RED}


class Log:
    """Loggrader i terminalstil: [ 10:12:30 ] » TAGG  text"""

    def __init__(self, stream=None, color=None):
        self.stream = stream or sys.stdout
        self.paint = Paint(use_color(self.stream) if color is None else color)

    def __call__(self, tag, text, level="info"):
        stamp = time.strftime("%H:%M:%S")
        color = LEVELS.get(level, MAIN)
        line = (self.paint(f"[ {stamp} ]", DARK) + " " + self.paint("»", color) + " "
                + self.paint(f"{tag.upper():<10}", color, bold=True) + " " + self.paint(text, PALE))
        print(line, file=self.stream, flush=True)
