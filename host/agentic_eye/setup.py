"""Första start: en guide som skapar ~/.config/agentic-eye/<vm>.toml och rotmapparna i den delade mappen.

Körs av agentic-eye-watch när ingen konfiguration finns (i en terminal), eller med
`agentic-eye-watch init`. Med flera konfigurationer och utan --vm visas en väljare i stället.
"""
import os
import sys
from pathlib import Path

from . import protocol as p
from .style import AMBER, BRIGHT, DARK, DIM, MID, PALE, RED, Paint, use_color

# Vanliga platser för den delade mappen: dockur/windows (Samba) och VMware (hgfs).
CANDIDATES = ("~/Windows", "/mnt/hgfs/Claude")

TEMPLATE = """\
# Skapad av agentic-eye-watch init. Se host/config.example.toml för alla inställningar.
# Filen får INTE ligga på den delade mappen: prompttexten här är det enda agenten får som prompt.

share = {share}

# prompt = '[agentic-eye] Användaren har skickat något från VM:n. Kör "eye read" och följ skillen agentic-eye.'
# max_wait = 600
# receipt_days = 7
# keep_days = 14
"""


class SetupError(Exception):
    pass


def _toml_string(text):
    return '"' + text.replace("\\", "\\\\").replace('"', '\\"') + '"'


def suggest_share():
    """Första kandidat vars yttre mapp finns, med agentic-eye/ under. None om ingen finns."""
    for candidate in CANDIDATES:
        base = Path(os.path.expanduser(candidate))
        if base.is_dir():
            return str(base / "agentic-eye")
    return None


def suggest_vm(share):
    taken = set(p.list_vms())
    base = "win11" if share and "Windows" in share else "vm"
    name, n = base, 2
    while name in taken:
        name, n = f"{base}-{n}", n + 1
    return name


def windows_root(share):
    """Vad användaren skriver i appens Inställningar i VM:n, om det går att räkna ut. Annars None."""
    share = Path(os.path.expanduser(share))
    home_windows = Path.home() / "Windows"
    if share.is_relative_to(home_windows):
        rest = share.relative_to(home_windows)
        return "C:\\Users\\<användare>\\Desktop\\Shared\\" + "\\".join(rest.parts)
    hgfs = Path("/mnt/hgfs")
    if share.is_relative_to(hgfs) and len(share.relative_to(hgfs).parts) >= 1:
        rest = share.relative_to(hgfs).parts[1:]
        return "Z:\\" + "\\".join(rest)
    return None


def create(vm, share):
    """Skapar konfigurationen och rotmapparna. Skriver aldrig över en befintlig konfiguration."""
    if not p.VM_RE.fullmatch(vm or ""):
        raise SetupError(f"ogiltigt VM-namn {vm!r}: a-z, 0-9 och -, högst 32 tecken")
    share_path = Path(os.path.expanduser(share.strip()))
    if not share_path.is_absolute():
        raise SetupError("sökvägen till den delade mappen måste vara absolut")
    if not share_path.parent.is_dir():
        raise SetupError(f"{share_path.parent} finns inte. Är den delade mappen monterad?")
    path = p.config_dir() / f"{vm}.toml"
    if path.exists():
        raise SetupError(f"{path} finns redan")

    # Samma kontroll som när konfigurationen läses: den får inte gå att ändra från VM:n.
    probe = p.Config(vm=vm, path=path, share=share_path)
    try:
        p.check_config_location(probe)
    except ValueError as e:
        raise SetupError(str(e)) from None

    for sub in ("", p.TO_AGENT, p.TO_USER):
        folder = share_path / sub
        if folder.is_symlink():
            raise SetupError(f"{folder} är en symlänk")
        folder.mkdir(exist_ok=True)
        # VM:n skriver som en annan användare via Samba: mapparna måste vara skrivbara för den.
        try:
            os.chmod(folder, 0o2777)
        except OSError:
            pass

    path.parent.mkdir(parents=True, exist_ok=True)
    p.atomic_write(path, TEMPLATE.format(share=_toml_string(str(share_path))).encode())
    p.load_config(vm)  # samma validering som vid start
    return path


def _ask(prompt, default, paint, inp, out):
    hint = paint(f" [{default}]", DIM) if default else ""
    out.write("  " + paint("▸ ", BRIGHT) + paint(prompt, PALE) + hint + paint(" › ", BRIGHT))
    out.flush()
    line = inp.readline()
    if not line:
        raise SetupError("avbrutet")
    return line.strip() or (default or "")


def wizard(inp=None, out=None, color=None):
    """Interaktiv guide. Returnerar VM-namnet."""
    inp, out = inp or sys.stdin, out or sys.stdout
    paint = Paint(use_color(out) if color is None else color)
    rule = paint("  " + "─" * 60, DARK)
    print("", file=out)
    print("  " + paint("┌─ FÖRSTA START ", MID) + paint("─" * 44, DARK), file=out)
    print("  " + paint("│ ", MID) + paint("Ingen konfiguration hittades i ", PALE) + paint(str(p.config_dir()), DIM), file=out)
    print("  " + paint("│ ", MID) + paint("Två frågor, sedan väljer du agent.", PALE), file=out)
    print(rule, file=out)

    share_default = suggest_share()
    while True:
        try:
            share = _ask("delad mapp på värden (roten för agentic-eye)", share_default, paint, inp, out)
            vm = _ask("namn på VM:n", suggest_vm(share), paint, inp, out)
            path = create(vm, share)
            break
        except SetupError as e:
            if str(e) == "avbrutet":
                raise
            print("  " + paint("✗ ", RED) + paint(str(e), AMBER), file=out)

    root = windows_root(share)
    print(rule, file=out)
    print("  " + paint("✓ ", BRIGHT) + paint("konfiguration ", PALE) + paint(str(path), DIM), file=out)
    print("  " + paint("✓ ", BRIGHT) + paint("rot med to-agent/ och to-user/ ", PALE)
          + paint(str(Path(os.path.expanduser(share))), DIM), file=out)
    if root:
        print("  " + paint("» ", BRIGHT) + paint("i VM:n, Inställningar → rot: ", PALE) + paint(root, BRIGHT, bold=True), file=out)
    else:
        print("  " + paint("» ", BRIGHT) + paint("i VM:n: ange samma mapp som rot i appens Inställningar", PALE), file=out)
    print(rule, file=out)
    return vm


def choose_vm(vms, inp=None, out=None, color=None):
    """Flera konfigurationer: välj med nummer. Enter tar den första."""
    inp, out = inp or sys.stdin, out or sys.stdout
    paint = Paint(use_color(out) if color is None else color)
    print("", file=out)
    print("  " + paint("┌─ VÄLJ VM ", MID) + paint("─" * 49, DARK), file=out)
    for i, vm in enumerate(vms, 1):
        try:
            share = str(p.load_config(vm).share)
        except (ValueError, OSError) as e:
            share = f"fel: {e}"
        print("  " + paint("│ ", MID) + paint(f"{i:>2}  ", BRIGHT) + paint(vm.ljust(16), PALE) + paint(share, DIM), file=out)
    while True:
        answer = _ask("nummer eller namn", vms[0], paint, inp, out)
        if answer in vms:
            return answer
        if answer.isdigit() and 1 <= int(answer) <= len(vms):
            return vms[int(answer) - 1]
        print("  " + paint("✗ ", RED) + paint("finns inte i listan", AMBER), file=out)
