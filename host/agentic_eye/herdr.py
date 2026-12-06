"""Tunna anrop till herdr. Alltid en argumentlista, aldrig ett skal, och alltid med tidsgräns."""
import json
import os
import subprocess
from dataclasses import dataclass

READY = ("idle", "done")


class HerdrError(Exception):
    pass


@dataclass
class Agent:
    pane_id: str
    agent: str
    name: str
    status: str
    cwd: str
    title: str
    focused: bool = False
    rules: str = ""  # ok, missing eller unknown när picker har kontrollerat, annars tom

    @property
    def label(self):
        return self.name or self.agent


def binary():
    return os.environ.get("HERDR_BIN_PATH") or "herdr"


def run(*args, timeout=10):
    try:
        result = subprocess.run([binary(), *args], capture_output=True, text=True, timeout=timeout,
                                stdin=subprocess.DEVNULL)
    except FileNotFoundError:
        raise HerdrError("hittar inte herdr")
    except subprocess.TimeoutExpired:
        raise HerdrError(f"herdr svarade inte inom {timeout} s")
    if result.returncode != 0:
        text = (result.stdout + " " + result.stderr).strip().replace("\n", " ")
        raise HerdrError(text[:200] or f"herdr avslutades med {result.returncode}")
    return result.stdout


def list_agents():
    out = run("agent", "list")
    try:
        items = json.loads(out)["result"]["agents"]
    except (ValueError, KeyError, TypeError):
        raise HerdrError("oväntat svar från herdr agent list")
    agents = []
    for a in items:
        if not isinstance(a, dict) or not a.get("pane_id"):
            continue
        agents.append(Agent(pane_id=str(a["pane_id"]), agent=str(a.get("agent") or "?"),
                            name=str(a.get("name") or ""), status=str(a.get("agent_status") or "unknown"),
                            cwd=str(a.get("cwd") or ""),
                            title=str(a.get("terminal_title_stripped") or a.get("terminal_title") or ""),
                            focused=bool(a.get("focused"))))
    return agents


def process_info(pane_id):
    """Förgrundsprocesserna i en pane: lista med {"pid", "name", "argv", ...}."""
    out = run("pane", "process-info", "--pane", pane_id)
    try:
        procs = json.loads(out)["result"]["process_info"]["foreground_processes"]
    except (ValueError, KeyError, TypeError):
        raise HerdrError("oväntat svar från herdr pane process-info")
    return [proc for proc in procs if isinstance(proc, dict)] if isinstance(procs, list) else []


def find_pane(agents, pane_id):
    return next((a for a in agents if a.pane_id == pane_id), None)


def find_named(agents, name):
    return [a for a in agents if a.name == name]


def rename(pane_id, name):
    run("agent", "rename", pane_id, name)


def prompt(pane_id, text):
    """Skickar en fast text. Väntar tills agenten börjar arbeta, så att vi vet att den kom fram."""
    if text.startswith("-"):
        raise HerdrError("prompttexten får inte börja med '-'")
    run("agent", "prompt", pane_id, text, "--wait", "--until", "working", "--until", "blocked",
        "--timeout", "10000", timeout=20)
