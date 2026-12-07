"""Regler för agentsessionen: regelfilen, aliaset eye-claude och kontrollen av agentens kommandorad.

Reglerna är ask-regler för Claude Code. De laddas bara när agenten startas med
`claude --settings <regelfilen>`, vilket aliaset eye-claude gör. Andra Claude-sessioner påverkas inte.
Bevakaren kontrollerar att agenten den väcker har regelfilen laddad. Se README, "Regler för agenten".
"""
import json
import os
from dataclasses import dataclass, field
from pathlib import Path

from . import herdr
from . import protocol as p

MODES = ("warn", "strict", "off")
FILE_NAME = "agent-settings.json"

# Det som är svårt att ångra eller lämnar datorn. Inte rm eller mv: det blir för många frågor, och git
# skyddar det som är incheckat.
ASK = [
    # lämnar datorn
    "Bash(git push *)", "Bash(gh *)", "Bash(gt *)", "Bash(ssh *)", "Bash(scp *)", "Bash(rsync *)",
    "Bash(curl *)", "Bash(wget *)", "Bash(nc *)",
    # förstör historik
    "Bash(git reset --hard *)", "Bash(git clean *)", "Bash(git rebase *)", "Bash(git branch -D *)",
    "Bash(git checkout -- *)", "Bash(git restore *)", "Bash(git setauthor *)",
    # hemligheter
    "Read(~/.ssh/**)", "Read(~/.config/gh/**)", "Read(~/.config/rigg/**)", "Bash(printenv *)", "Bash(env)",
    # ändrar reglerna själva
    "Edit(~/.claude/**)", "Edit(~/.gitconfig)", "Edit(**/.git/config)",
    # installationer
    "Bash(sudo *)", "Bash(pacman *)", "Bash(yay *)", "Bash(pip install *)", "Bash(npm install *)",
    # inkorgen: det som kommit från VM:n läses med Read, aldrig körs, kopieras, flyttas eller tas bort.
    # Fångar kommandon som nämner sökvägen (~/, /home/…, $HOME). Inte en säkerhetsgräns: en omskrivning
    # (en variabel, en relativ sökväg efter cd) tar sig runt den. Skillen och att filerna saknar
    # exekveringsbit är de andra lagren.
    "Bash(*.local/state/agentic-eye/*)", "Edit(~/.local/state/agentic-eye/**)",
]

# Flaggor som tar bort frågorna helt, oavsett regelfil.
UNSAFE_FLAGS = ("--dangerously-skip-permissions", "--allow-dangerously-skip-permissions")


def path():
    return p.config_dir() / FILE_NAME


def alias_line():
    return f"alias eye-claude='claude --settings {_tilde(path())}'"


def _tilde(target):
    home = str(Path.home())
    s = str(target)
    return "~" + s[len(home):] if s == home or s.startswith(home + "/") else s


def template():
    return json.dumps({"permissions": {"ask": ASK}}, indent=2, ensure_ascii=False) + "\n"


def add_missing():
    """
    Lägger till regler från ASK som saknas i en befintlig regelfil (nya versioner har fler). Tar aldrig
    bort något användaren lagt till. Returnerar reglerna som lades till, tom lista om inget behövdes
    eller filen inte gick att läsa (då lämnas den orörd).
    """
    target = path()
    try:
        data = json.loads(target.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return []
    if not isinstance(data, dict):
        return []
    permissions = data.setdefault("permissions", {})
    ask = permissions.setdefault("ask", []) if isinstance(permissions, dict) else None
    if not isinstance(ask, list):
        return []
    added = [rule for rule in ASK if rule not in ask]
    if added:
        ask.extend(added)
        p.atomic_write(target, (json.dumps(data, indent=2, ensure_ascii=False) + "\n").encode(), overwrite=True)
    return added


def ensure_file():
    """Skapar regelfilen från mallen om den saknas. Skriver aldrig över. True om den skapades."""
    target = path()
    if target.exists():
        return False
    target.parent.mkdir(parents=True, exist_ok=True)
    try:
        p.atomic_write(target, template().encode())
    except FileExistsError:
        return False
    return True


@dataclass
class Check:
    """
    Resultatet av en kontroll. state: ok, missing (regelfilen är inte laddad) eller unknown (gick inte
    att kontrollera, reason säger varför). problems: farliga flaggor, oavsett state.
    """
    state: str
    pid: int | None = None
    problems: list = field(default_factory=list)
    reason: str = ""

    @property
    def ok(self):
        return self.state == "ok" and not self.problems


def inspect_argv(argv, rules_path=None):
    """Kontrollerar en Claude-kommandorad. Returnerar (har regelfilen, problem)."""
    want = os.path.realpath(rules_path or path())
    loaded = False
    problems = []
    for i, arg in enumerate(argv):
        value = None
        if arg == "--settings" and i + 1 < len(argv):
            value = argv[i + 1]
        elif arg.startswith("--settings="):
            value = arg.split("=", 1)[1]
        if value is not None and os.path.realpath(os.path.expanduser(value)) == want:
            loaded = True
        if arg in UNSAFE_FLAGS:
            problems.append(f"kör med {arg}")
    return loaded, problems


def _is_claude(proc):
    argv = proc.get("argv") or []
    names = [str(proc.get("name") or "")] + [os.path.basename(str(a)) for a in argv[:2]]
    return any(n == "claude" or n.startswith("claude-") for n in names)


def check_pane(pane_id, rules_path=None):
    """Läser agentens process i pane:n via herdr och kontrollerar kommandoraden."""
    try:
        procs = herdr.process_info(pane_id)
    except herdr.HerdrError as e:
        return Check("unknown", reason=f"herdr: {e}")
    claude = next((proc for proc in procs if _is_claude(proc)), None)
    if claude is None:
        return Check("unknown", reason="hittar ingen Claude-process i pane:n")
    argv = [str(a) for a in claude.get("argv") or []]
    loaded, problems = inspect_argv(argv, rules_path)
    pid = claude.get("pid") if isinstance(claude.get("pid"), int) else None
    return Check("ok" if loaded else "missing", pid=pid, problems=problems)


def describe(check):
    """En kort rad för loggen och notisen."""
    parts = []
    if check.state == "missing":
        parts.append("kör utan agentic-eye-reglerna")
    elif check.state == "unknown":
        parts.append(f"reglerna gick inte att kontrollera ({check.reason})")
    parts.extend(check.problems)
    return ", ".join(parts)
