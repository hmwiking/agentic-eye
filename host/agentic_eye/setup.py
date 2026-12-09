"""Första start: en guide som skapar ~/.config/agentic-eye/<vm>.toml och rotmapparna i den delade mappen.

Körs av agentic-eye-watch när ingen konfiguration finns (i en terminal), eller med
`agentic-eye-watch init`. Med flera konfigurationer och utan --vm visas en väljare i stället.
"""
import json
import os
import sys
from pathlib import Path

from . import protocol as p
from . import rules
from .style import AMBER, BRIGHT, DARK, DIM, MID, PALE, RED, Paint, use_color

# Vanliga platser för den delade mappen: dockur/windows (Samba) och VMware (hgfs).
CANDIDATES = ("~/Windows", "/mnt/hgfs/Claude")

TEMPLATE = """\
# Skapad av agentic-eye-watch init. Se host/config.example.toml för alla inställningar.
# Filen får INTE ligga på den delade mappen: prompttexten här är det enda agenten får som prompt.

share = {share}

# {{vm}} blir VM:ns namn, så att agenten vet vem som väckte den när flera VM:ar delar samma agent.
# prompt = '[agentic-eye] Användaren har skickat något från VM:n {{vm}}. Kör "eye read --vm {{vm}}" och följ skillen agentic-eye.'
# max_wait = 600
# receipt_days = 7
# keep_days = 14
# rules = "strict"    # strict | warn | off: kontrollen av agentens regler, se README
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
    _check_not_shared(share_path, vm)

    # Samma kontroll som när konfigurationen läses: den får inte gå att ändra från VM:n.
    probe = p.Config(vm=vm, path=path, share=share_path)
    try:
        p.check_config_location(probe)
    except ValueError as e:
        raise SetupError(str(e)) from None

    # VM:n skriver som en annan användare via Samba: mapparna måste vara skrivbara för den.
    _ensure_root(share_path)

    path.parent.mkdir(parents=True, exist_ok=True)
    p.atomic_write(path, TEMPLATE.format(share=_toml_string(str(share_path))).encode())
    p.load_config(vm)  # samma validering som vid start
    rules.ensure_file() or rules.add_missing()
    return path


def _check_not_shared(share_path, vm):
    others = p.vms_sharing(share_path, exclude=vm)
    if others:
        raise SetupError(f"{', '.join(others)} använder redan {share_path} (eller en mapp i eller runt den). "
                         "Varje VM behöver en egen delad mapp, till exempel …/agentic-eye-<vm>")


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
    if p.list_vms():
        print("  " + paint("┌─ LÄGG TILL VM ", MID) + paint("─" * 44, DARK), file=out)
        print("  " + paint("│ ", MID) + paint("Finns redan: ", PALE) + paint(", ".join(p.list_vms()), DIM), file=out)
    else:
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
    print("  " + paint("✓ ", BRIGHT) + paint("regler för agenten ", PALE) + paint(str(rules.path()), DIM), file=out)
    print("  " + paint("» ", BRIGHT) + paint("i ~/.bashrc: ", PALE) + paint(rules.alias_line(), BRIGHT, bold=True), file=out)
    print("  " + paint("» ", BRIGHT) + paint("starta agenten med eye-claude (också eye-claude --resume)", PALE), file=out)
    print(rule, file=out)
    return vm


def choose_vm(vms, inp=None, out=None, color=None, is_running=None):
    """
    Välj VM vid start: alla konfigurationer med delad mapp, och om en bevakare redan kör för dem (och
    vilken agent den är bunden till). n lägger till en ny VM med guiden. Enter tar den första som inte
    redan har en bevakare, eller n om alla har det. Visas också med en enda VM, så att det syns vilken
    mapp som gäller.
    """
    inp, out = inp or sys.stdin, out or sys.stdout
    paint = Paint(use_color(out) if color is None else color)
    is_running = is_running or (lambda share: False)
    running = {}
    print("", file=out)
    print("  " + paint("┌─ VÄLJ VM ", MID) + paint("─" * 49, DARK), file=out)
    for i, vm in enumerate(vms, 1):
        try:
            share = p.load_config(vm).share
            running[vm] = is_running(share)
            text = str(share)
        except (ValueError, OSError) as e:
            running[vm], text = False, f"fel: {e}"
        mark = paint(f"  ● kör{_bound(vm)}", BRIGHT) if running[vm] else ""
        print("  " + paint("│ ", MID) + paint(f"{i:>2}  ", BRIGHT) + paint(vm.ljust(16), PALE) + paint(text, DIM) + mark,
              file=out)
    print("  " + paint("│ ", MID) + paint(" n  ", BRIGHT) + paint("ny VM …", PALE), file=out)
    default = next((vm for vm in vms if not running.get(vm)), "n")
    while True:
        answer = _ask("nummer, namn eller n", default, paint, inp, out)
        if answer.lower() == "n":
            return wizard(inp, out, color)
        vm = None
        if answer in vms:
            vm = answer
        elif answer.isdigit() and 1 <= int(answer) <= len(vms):
            vm = vms[int(answer) - 1]
        if vm is None:
            print("  " + paint("✗ ", RED) + paint("finns inte i listan", AMBER), file=out)
        elif running.get(vm):
            print("  " + paint("✗ ", RED) + paint(f"{vm} har redan en bevakare{_bound(vm)}. Stoppa den för att byta "
                                                  "agent, eller välj n för en ny VM med en egen mapp.", AMBER), file=out)
        else:
            return vm


def _bound(vm):
    """" (agent NAMN)" ur bevakarens state.json, eller tom text."""
    try:
        agent = json.loads((p.state_dir(vm) / "state.json").read_text(encoding="utf-8")).get("agent") or {}
    except (OSError, ValueError, AttributeError):
        return ""
    return f" (agent {agent['name']})" if isinstance(agent, dict) and agent.get("name") else ""


# ---------------------------------------------------------------- Lista, ändra, ta bort

def _ensure_root(share_path):
    for sub in ("", p.TO_AGENT, p.TO_USER):
        folder = share_path / sub
        if folder.is_symlink():
            raise SetupError(f"{folder} är en symlänk")
        folder.mkdir(exist_ok=True)
        try:
            os.chmod(folder, 0o2777)
        except OSError:
            pass


def list_vms(is_running, out=None, color=None):
    """Alla konfigurationer med delad mapp och om bevakaren kör för dem."""
    out = out or sys.stdout
    paint = Paint(use_color(out) if color is None else color)
    vms = p.list_vms()
    print("", file=out)
    print("  " + paint("┌─ VM:AR ", MID) + paint(str(p.config_dir()) + " ", DIM) + paint("─" * 20, DARK), file=out)
    if not vms:
        print("  " + paint("│ ", MID) + paint("inga ännu: agentic-eye-watch init lägger till en", AMBER), file=out)
    for vm in vms:
        try:
            config = p.load_config(vm)
        except (ValueError, OSError) as e:
            print("  " + paint("│ ", MID) + paint(vm.ljust(16), PALE) + paint(f"fel: {e}", RED), file=out)
            continue
        ok = (config.share / p.TO_AGENT).is_dir() and (config.share / p.TO_USER).is_dir()
        state = ("bevakaren kör", BRIGHT) if is_running(config.share) else ("stoppad", DIM)
        print("  " + paint("│ ", MID) + paint(vm.ljust(16), PALE) + paint(state[0].ljust(15), state[1])
              + paint(str(config.share), DIM if ok else AMBER) + ("" if ok else paint("  (mappen saknas)", AMBER)),
              file=out)
    print("  " + paint("└─ ", MID) + paint("init lägger till · edit <vm> ändrar · remove <vm> tar bort", DIM), file=out)
    return 0


def edit(vm, is_running, inp=None, out=None, color=None):
    """Byter delad mapp för en VM. Övriga rader i filen lämnas orörda."""
    inp, out = inp or sys.stdin, out or sys.stdout
    paint = Paint(use_color(out) if color is None else color)
    config = p.load_config(vm)
    if is_running(config.share):
        raise SetupError(f"bevakaren för {vm} kör: stoppa den först")
    print("", file=out)
    print("  " + paint(f"┌─ ÄNDRA {vm} ", MID) + paint(str(config.path), DIM), file=out)
    print("  " + paint("│ ", MID) + paint("Övriga inställningar ändras direkt i filen.", PALE), file=out)
    while True:
        answer = _ask("delad mapp", str(config.share), paint, inp, out)
        share_path = Path(os.path.expanduser(answer))
        if share_path == config.share:
            print("  " + paint("» ", BRIGHT) + paint("oförändrad", PALE), file=out)
            return 0
        try:
            if not share_path.is_absolute():
                raise SetupError("sökvägen måste vara absolut")
            if not share_path.parent.is_dir():
                raise SetupError(f"{share_path.parent} finns inte. Är den delade mappen monterad?")
            try:
                p.check_config_location(p.Config(vm=vm, path=config.path, share=share_path))
            except ValueError as e:
                raise SetupError(str(e)) from None
            _check_not_shared(share_path, vm)
            break
        except SetupError as e:
            print("  " + paint("✗ ", RED) + paint(str(e), AMBER), file=out)

    original = config.path.read_text(encoding="utf-8")
    lines, replaced = [], False
    for line in original.splitlines(keepends=True):
        if not replaced and line.lstrip().startswith("share") and "=" in line and not line.lstrip().startswith("#"):
            lines.append(f"share = {_toml_string(str(share_path))}\n")
            replaced = True
        else:
            lines.append(line)
    if not replaced:
        raise SetupError(f"hittar ingen share-rad i {config.path}")
    _ensure_root(share_path)
    p.atomic_write(config.path, "".join(lines).encode(), overwrite=True)
    try:
        p.load_config(vm)
    except (ValueError, OSError) as e:
        p.atomic_write(config.path, original.encode(), overwrite=True)
        raise SetupError(f"ändringen gav en ogiltig konfiguration och är återställd: {e}") from None
    root = windows_root(str(share_path))
    print("  " + paint("✓ ", BRIGHT) + paint("delad mapp ", PALE) + paint(str(share_path), DIM), file=out)
    if root:
        print("  " + paint("» ", BRIGHT) + paint("i VM:n, Inställningar → rot: ", PALE) + paint(root, BRIGHT, bold=True), file=out)
    return 0


def remove(vm, is_running, inp=None, out=None, color=None):
    """Tar bort konfigurationen (och, om användaren vill, det lokala tillståndet). Rör aldrig den delade mappen."""
    import shutil
    inp, out = inp or sys.stdin, out or sys.stdout
    paint = Paint(use_color(out) if color is None else color)
    if not p.VM_RE.fullmatch(vm or "") or not (p.config_dir() / f"{vm}.toml").is_file():
        raise SetupError(f"ingen konfiguration som heter {vm!r}")
    path = p.config_dir() / f"{vm}.toml"
    try:
        share = p.load_config(vm).share
    except (ValueError, OSError):
        share = None
    if share is not None and is_running(share):
        raise SetupError(f"bevakaren för {vm} kör: stoppa den först")
    state = p.state_dir(vm)
    print("", file=out)
    print("  " + paint(f"┌─ TA BORT {vm} ", MID) + paint("─" * 30, DARK), file=out)
    print("  " + paint("│ ", MID) + paint("konfiguration ", PALE) + paint(str(path), DIM), file=out)
    if share is not None:
        print("  " + paint("│ ", MID) + paint("den delade mappen rörs inte: ", PALE) + paint(str(share), DIM), file=out)
    if _ask(f"skriv {vm} för att ta bort", "", paint, inp, out) != vm:
        print("  " + paint("» ", BRIGHT) + paint("inget borttaget", PALE), file=out)
        return 1
    path.unlink()
    print("  " + paint("✓ ", BRIGHT) + paint("konfigurationen är borttagen", PALE), file=out)
    if state.is_dir() and not state.is_symlink():
        if _ask(f"ta också bort mottagna meddelanden i {state}? (j/N)", "n", paint, inp, out).lower() in ("j", "ja", "y"):
            shutil.rmtree(state)
            print("  " + paint("✓ ", BRIGHT) + paint("lokalt tillstånd borttaget", PALE), file=out)
    return 0
