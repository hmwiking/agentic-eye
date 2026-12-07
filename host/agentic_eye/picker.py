"""Interaktiv väljare för herdr-agenter, i terminalstil.

Nya agenter i herdr heter alltid samma sak, så valet sparas inte mellan körningar. Den valda agenten
får ett eget namn, och bevakaren binder sig till namnet: en ny session i samma pane heter "claude" igen
och räknas som en annan agent.
"""
import os
import select
import shutil
import sys
import termios
import tty

from . import herdr, rules
from .style import BRIGHT, DARK, DIM, MAIN, MID, PALE, AMBER, Paint, use_color

STATUS_COLOR = {"idle": BRIGHT, "done": BRIGHT, "working": MAIN, "blocked": AMBER}


class Cancelled(Exception):
    pass


def _short(path):
    home = os.path.expanduser("~")
    return "~" + path[len(home):] if path.startswith(home) else path


def _fit(text, width):
    return text if len(text) <= width else text[: width - 1] + "…"


def render(agents, cursor, paint, title, width=None):
    """Raderna kortas till terminalens bredd: en radbruten rad förstör omritningen."""
    width = width or shutil.get_terminal_size((100, 24)).columns
    usable = max(width - 1, 20)

    def cells(parts):
        """parts: (text, färg, fet). Kortar den synliga texten till usable tecken."""
        out, used = "", 0
        for text, color, bold in parts:
            room = usable - used
            if room <= 0:
                break
            piece = text if len(text) <= room else text[: max(room - 1, 0)] + "…"
            out += paint(piece, color, bold) if color is not None else piece
            used += len(piece)
        return out

    head = f"  ┌─ {title} "
    lines = [cells([(head, MID, False), ("─" * max(usable - len(head), 0), DARK, False)])]
    if not agents:
        lines.append(cells([("  │ ", MID, False), ("inga agenter i herdr, starta en och tryck u", AMBER, False)]))
    for i, a in enumerate(agents):
        selected = i == cursor
        lines.append(cells([
            ("  │", MID, False), ("▸" if selected else " ", BRIGHT, True), (f"{i + 1:>2}  ", None, False),
            (_fit(a.name or "(namnlös)", 16).ljust(16), BRIGHT if selected else PALE, selected), ("  ", None, False),
            (_fit(a.status, 8).ljust(8), STATUS_COLOR.get(a.status, DIM), False), ("  ", None, False),
            (_fit(a.title, 22).ljust(22), PALE, False), ("  ", None, False),
            (_fit(_short(a.cwd), 20).ljust(20), DIM, False), ("  ", None, False),
            (a.pane_id, DARK, False),
            *([("  ⚠ utan regler", AMBER, False)] if a.rules == "missing" else []),
        ]))
    lines.append(cells([("  └─ ", MID, False), ("↑↓/jk/1-9 välj · enter · r byt namn · u uppdatera · q avbryt", DIM, False)]))
    return lines


ARROWS = {b"[A": "up", b"[B": "down", b"OA": "up", b"OB": "down"}


def _read_key(fd):
    """
    En tangent. Pilarna kommer som ESC [ A eller, i "application cursor mode" (som ett annat program i
    samma pane kan ha lämnat påslaget), ESC O A. Sekvensen kan komma i flera delar, så resten väntas in
    en kort stund. Ett ensamt ESC är esc.
    """
    ch = os.read(fd, 1)
    if ch != b"\x1b":
        return {"k": "up", "j": "down"}.get(ch.decode("utf-8", "replace"), ch.decode("utf-8", "replace"))
    seq = b""
    while len(seq) < 2 and select.select([fd], [], [], 0.05)[0]:
        more = os.read(fd, 1)
        if not more:  # filslut: inget mer kommer
            break
        seq += more
    return ARROWS.get(seq, "esc")


def _ask_line(prompt, default):
    """Radinmatning med ett förifyllt förslag (readline om det finns)."""
    try:
        import readline

        readline.set_startup_hook(lambda: readline.insert_text(default))
        try:
            return input(prompt).strip()
        finally:
            readline.set_startup_hook()
    except ImportError:
        answer = input(f"{prompt}[{default}] ").strip()
        return answer or default


def ask_rename(agent, suggestion, agents, paint, out):
    """Frågar efter ett nytt namn och byter. Returnerar namnet eller None."""
    while True:
        name = _ask_line(paint("  namn ▸ ", BRIGHT), agent.name or suggestion)
        if not name or name == agent.name:
            return None
        if any(ch.isspace() for ch in name) or name.startswith("-") or len(name) > 40:
            print(paint("  ogiltigt namn: inga mellanslag, inte '-' först, högst 40 tecken", AMBER), file=out)
            continue
        others = [a for a in agents if a.name == name and a.pane_id != agent.pane_id]
        if others:
            print(paint(f"  '{name}' används redan av {others[0].pane_id}: välj ett annat namn", AMBER), file=out)
            continue
        herdr.rename(agent.pane_id, name)
        print(paint(f"  ✓ {agent.pane_id} heter nu {name}", BRIGHT), file=out)
        return name


def annotate(agents):
    """Markerar Claude-agenter som kör utan regelfilen (rules.py)."""
    for a in agents:
        if a.agent == "claude":
            a.rules = rules.check_pane(a.pane_id).state
    return agents


def pick(suggestion, title="VÄLJ AGENT", out=None, check_rules=False):
    """Visar listan och returnerar vald Agent (med uppdaterat namn). Kastar Cancelled."""
    out = out or sys.stderr
    if not sys.stdin.isatty():
        raise Cancelled("ingen terminal: ange --agent <namn> eller --pane <id>")
    out.write("\x1b[?1049h")  # egen skärmyta: ritas om från toppen, och terminalen återställs efteråt
    try:
        return _pick(suggestion, title, out, check_rules)
    finally:
        out.write("\x1b[?1049l")
        out.flush()


def _pick(suggestion, title, out, check_rules=False):
    paint = Paint(use_color(out))
    fd = sys.stdin.fileno()

    def load():
        found = herdr.list_agents()
        return annotate(found) if check_rules else found

    agents = load()
    cursor = next((i for i, a in enumerate(agents) if a.focused), 0)
    while True:
        lines = render(agents, cursor, paint, title)
        out.write("\x1b[H\x1b[J\n" + "\n".join(lines) + "\n")
        out.flush()

        old = termios.tcgetattr(fd)
        try:
            tty.setcbreak(fd)
            key = _read_key(fd)
        finally:
            termios.tcsetattr(fd, termios.TCSADRAIN, old)

        if key in ("q", "esc", "\x03", "\x04"):
            raise Cancelled("avbrutet")
        if key == "u":
            agents = load()
            cursor = min(cursor, max(len(agents) - 1, 0))
        elif key in ("up", "k") and agents:
            cursor = (cursor - 1) % len(agents)
        elif key in ("down", "j") and agents:
            cursor = (cursor + 1) % len(agents)
        elif key.isdigit() and 1 <= int(key) <= len(agents):
            cursor = int(key) - 1
        elif key == "r" and agents:
            name = ask_rename(agents[cursor], suggestion, agents, paint, out)
            if name:
                agents[cursor].name = name
        elif key in ("\n", "\r") and agents:
            chosen = agents[cursor]
            if not chosen.name or chosen.name == chosen.agent:
                print(paint("  agenten har inget eget namn, ge den ett (Enter = förslaget):", DIM), file=out)
                name = ask_rename(chosen, suggestion, agents, paint, out)
                if name:
                    chosen.name = name
            return chosen
