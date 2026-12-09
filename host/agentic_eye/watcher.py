"""agentic-eye-watch: tar emot meddelanden från VM:n och väcker agenten med en fast text.

  agentic-eye-watch --vm <vm> [--agent <namn> | --pane <id>] [--once] [--dry-run] [--no-banner]
  agentic-eye-watch agents
  agentic-eye-watch alias
  agentic-eye-watch rename <pane-id|nr> <namn>

Inget från VM:n når prompten: agenten väcks med prompttexten ur konfigurationen och läser själv
meddelandena med "eye read". Se PROTOCOL.md.
"""
import argparse
import fcntl
import hashlib
import json
import os
import re
import shutil
import signal
import sys
import time
from collections import deque
from pathlib import Path

from . import VERSION, herdr, picker, rules, setup
from . import protocol as p
from .style import Log, Paint, banner, use_color


class Watcher:
    LOST_GRACE = 10  # sekunder agentens namn får saknas innan den räknas som borta (glapp vid omstart)

    def __init__(self, config, log, pane_id=None, agent_name=None, interactive=False, dry_run=False,
                 exit_when_lost=False):
        self.config = config
        self.log = log
        self.pane_id = pane_id
        self.agent_name = agent_name
        self.interactive = interactive
        self.dry_run = dry_run
        self.exit_when_lost = exit_when_lost
        self.lost_since = None
        self.share = config.share
        self.outbox = self.share / p.TO_AGENT
        self.base = p.state_dir(config.vm)
        self.inbox = self.base / "inbox"
        self.read_dir = self.base / "read"
        self.expired_dir = self.base / "expired"
        self.incoming = self.base / "incoming"
        for d in (self.inbox, self.read_dir, self.expired_dir, self.incoming):
            d.mkdir(parents=True, exist_ok=True)
        self.first_seen = {}
        self.accepted = deque()
        self.said = {}
        self.agent = None
        self.last_cleanup = 0.0
        self.rules_check = None
        self.rules_key = None
        self.rules_checked = 0.0

    # ------------------------------------------------------------ hjälp

    def say_once(self, key, tag, text, level="wait"):
        """Loggar bara när texten för key ändras, så att en väntan inte fyller terminalen."""
        if self.said.get(key) != text:
            self.said[key] = text
            self.log(tag, text, level)

    def forget(self, key):
        self.said.pop(key, None)

    def local(self, msg_id):
        for d in (self.inbox, self.read_dir, self.expired_dir):
            if (d / msg_id).exists():
                return d / msg_id
        return None

    def pending(self):
        """Meddelanden i inkorgen som agenten ännu inte väckts för, äldst först."""
        result = []
        for folder in sorted(self.inbox.iterdir()):
            meta = self.meta(folder)
            if meta is not None and not meta.get("woken"):
                result.append((folder, meta))
        return result

    @staticmethod
    def meta(folder):
        try:
            return json.loads((folder / "meta.json").read_text(encoding="utf-8"))
        except (OSError, ValueError):
            return None

    @staticmethod
    def save_meta(folder, meta):
        p.write_json(folder / "meta.json", meta, overwrite=True)

    def unread(self):
        return sum(1 for f in self.inbox.iterdir() if f.is_dir())

    def remove_payload(self, msg_id):
        folder = self.outbox / msg_id
        if folder.is_symlink():
            folder.unlink(missing_ok=True)
        elif folder.is_dir():
            shutil.rmtree(folder, ignore_errors=True)

    def fail(self, msg_id, reason, file=None):
        self.first_seen.pop(msg_id, None)
        self.log("avvisat", f"{msg_id}: {reason}", "warn")
        if self.dry_run:
            return
        if file is not None:
            try:
                os.replace(file, file.with_suffix(".failed"))
                with open(file.with_suffix(".failed"), "a", encoding="utf-8") as f:
                    f.write(f"\nreason={reason}\n")
            except OSError:
                pass
        else:
            p.set_receipt(self.share, msg_id, "failed", reason)
        if p.valid_id(msg_id):
            self.remove_payload(msg_id)

    # ------------------------------------------------------------ ta emot

    def ingest_all(self):
        if not self.outbox.is_dir():
            self.say_once("outbox", "väntar", f"{self.outbox} finns inte, är den delade mappen monterad?")
            return
        self.forget("outbox")
        for msg in sorted(self.outbox.glob("*.msg")):
            msg_id = msg.name[:-4]
            if msg.is_symlink() or not msg.is_file():
                continue
            if not p.valid_id(msg_id):
                self.fail(msg_id[:40], "ogiltigt ID i filnamnet", file=msg)
                continue
            try:
                self.ingest(msg_id, msg)
            except p.ProtocolError as e:
                if e.retry and time.time() - self.first_seen.setdefault(msg_id, time.time()) < self.config.stale_retry:
                    continue
                self.fail(msg_id, e.reason)
            except OSError as e:
                self.fail(msg_id, f"filfel: {e.strerror or e}")

    def ingest(self, msg_id, msg):
        limits = self.config.limits
        if self.local(msg_id):
            # Redan mottaget (till exempel krasch innan kvittot skrevs).
            if not self.dry_run:
                p.set_receipt(self.share, msg_id, "queued")
                self.remove_payload(msg_id)
            return
        now = time.time()
        while self.accepted and now - self.accepted[0] > 60:
            self.accepted.popleft()

        manifest = p.validate_manifest(p.read_limited(msg, p.MAX_MANIFEST), msg_id, limits)
        if self.unread() >= limits.unread:
            raise p.ProtocolError(f"{limits.unread} olästa meddelanden väntar redan")
        if len(self.accepted) >= limits.per_minute:
            raise p.ProtocolError(f"fler än {limits.per_minute} meddelanden per minut")
        size = sum(a["bytes"] for a in manifest["attachments"])
        if p.dir_bytes(self.base) + size > limits.local_bytes:
            self.prune(force_bytes=size)
            if p.dir_bytes(self.base) + size > limits.local_bytes:
                raise p.ProtocolError("lokala lagringskvoten är full")

        if self.dry_run:
            self.say_once(f"dry-{msg_id}", manifest["kind"], f"{msg_id}: skulle tas emot ({_size(size)})", "info")
            return

        work = self.incoming / msg_id
        if work.exists():
            shutil.rmtree(work)
        (work / "files").mkdir(parents=True)
        try:
            for a in manifest["attachments"]:
                p.copy_verified(self.outbox / msg_id / a["name"], work / "files" / a["name"], a["bytes"], a["sha256"])
            p.write_json(work / "manifest.json", manifest)
            self.save_meta(work, {"received": now, "woken": False})
            os.rename(work, self.inbox / msg_id)
        except BaseException:
            shutil.rmtree(work, ignore_errors=True)
            raise

        self.first_seen.pop(msg_id, None)
        self.accepted.append(now)
        p.set_receipt(self.share, msg_id, "queued")
        self.remove_payload(msg_id)
        detail = f"{len(manifest['attachments'])} bilagor, {_size(size)}" if manifest["attachments"] else "ingen bilaga"
        self.log(manifest["kind"], f"{msg_id} · {detail}", "ok")

    # ------------------------------------------------------------ regler

    RULES_EVERY = 15  # sekunder mellan kontrollerna när inget ska väckas

    def check_rules(self, force=False):
        """
        Kontrollerar att agenten kör med regelfilen (rules.py). Varnar i loggen och i VM:n en gång per
        process och utfall, så att en omstart med vanliga claude --resume också syns. None med rules = off.
        """
        if self.config.rules == "off" or not self.agent:
            return None
        now = time.time()
        if not force and self.rules_check and now - self.rules_checked < self.RULES_EVERY:
            return self.rules_check
        check = rules.check_pane(self.agent.pane_id)
        self.rules_checked = now
        self.rules_check = check
        key = (self.agent.pane_id, check.pid, check.state, tuple(check.problems))
        if key == self.rules_key:
            return check
        first = self.rules_key is None or self.rules_key[0] != self.agent.pane_id
        self.rules_key = key
        if check.ok:
            if not first:
                self.log("regler", f"{self.agent.label} kör med regelfilen", "ok")
            return check
        text = f"{self.agent.label} {rules.describe(check)}"
        self.log("regler", f"{text} · starta den med eye-claude", "error" if self.config.rules == "strict" else "warn")
        if not self.dry_run and self.share.is_dir():
            body = f"{text}. Starta den med eye-claude på värden."
            if self.config.rules == "strict":
                body += " Det du skickar väntar tills dess (rules = strict)."
            try:
                p.write_command(self.share, "notify", {"title": self.config.vm, "body": p.clean_text(body, 2000),
                                                       "level": "warn"})
            except OSError as e:
                self.say_once("rules-notify", "varning", f"kunde inte skicka notisen: {e.strerror or e}", "warn")
        return check

    # ------------------------------------------------------------ utgång och väckning

    def expire(self):
        now = time.time()
        for folder, meta in self.pending():
            if now - meta.get("received", now) > self.config.max_wait:
                reason = f"agenten blev inte ledig inom {self.config.max_wait} s"
                self.log("utgånget", f"{folder.name}: {reason}", "warn")
                if not self.dry_run:
                    os.rename(folder, self.expired_dir / folder.name)
                    p.set_receipt(self.share, folder.name, "failed", reason)

    def resolve(self, agents):
        """
        Hittar agenten vi är bundna till. Namnet binder: pane-id är bara var den senast fanns. En ny
        session i samma pane får namnet "claude" av herdr och räknas då som en annan agent. Sätter
        self.agent, eller None och lost_since med orsaken i loggen.
        """
        reason = None
        agent = herdr.find_pane(agents, self.pane_id) if self.pane_id else None
        if agent is None and self.pane_id:
            reason = f"pane {self.pane_id} finns inte längre"
        elif agent is not None and self.agent_name and agent.name != self.agent_name:
            reason = f"{self.pane_id} heter nu {agent.name or '(namnlös)'}, inte {self.agent_name}"
            agent = None
        if agent is None and self.agent_name:
            found = herdr.find_named(agents, self.agent_name)
            if len(found) == 1:
                agent = found[0]
                if agent.pane_id != self.pane_id:
                    self.pane_id = agent.pane_id
                    self.log("agent", f"bunden till {self.agent_name} ({self.pane_id})", "ok")
            elif found:
                reason = f"{len(found)} agenter heter '{self.agent_name}', det ska vara exakt en"
            else:
                reason = reason or f"ingen agent heter '{self.agent_name}'"
        if agent is not None:
            if self.agent_name is None and agent.name:
                self.agent_name = agent.name  # --pane: namnet vid första träffen binder sedan
            if self.lost_since is not None:
                self.log("agent", f"{agent.label} ({agent.pane_id}) är tillbaka", "ok")
            self.lost_since = None
            self.forget("agent")
            self.agent = agent
            return agent
        if self.lost_since is None:
            self.lost_since = time.time()
        self.say_once("agent", "väntar", reason or "ingen agent", "warn")
        self.agent = None
        return None

    def lost(self):
        """True när agenten varit borta i LOST_GRACE s och bevakaren ska avslutas (bara i en terminal)."""
        return self.exit_when_lost and self.lost_since is not None and \
            time.time() - self.lost_since >= self.LOST_GRACE

    def wake(self):
        pending = self.pending()
        if not pending:
            self.forget("wake")
            return
        with send_lock():
            try:
                agents = herdr.list_agents()
            except herdr.HerdrError as e:
                self.say_once("wake", "väntar", f"herdr: {e}", "warn")
                return
            agent = self.resolve(agents)
            if not agent:
                return
            if agent.status not in herdr.READY:
                self.say_once("wake", "väntar", f"{len(pending)} oläst · agenten är {agent.status}")
                return
            check = self.check_rules(force=True)
            if self.config.rules == "strict" and not check.ok:
                self.say_once("wake", "väntar", f"{len(pending)} oläst · {agent.label} {rules.describe(check)} "
                                                "(rules = strict)", "warn")
                return
            ids = [folder.name for folder, _ in pending]
            if self.dry_run:
                self.say_once("wake", "torrkörning", f"skulle väcka {agent.label} för {len(ids)} meddelanden", "info")
                return
            # Markeras före sändningen: en krasch tappar väckningen i stället för att skicka två.
            for folder, meta in pending:
                meta["woken"] = True
                self.save_meta(folder, meta)
            try:
                herdr.prompt(agent.pane_id, self.config.wake_prompt)
            except herdr.HerdrError as e:
                attempts = max(meta.get("attempts", 0) for _, meta in pending) + 1
                if "agent_prompt_stalled" in str(e) and attempts < 3:
                    # herdr såg aldrig agenten börja arbeta. Försök igen nästa varv, högst tre gånger.
                    for folder, meta in pending:
                        meta["woken"] = False
                        meta["attempts"] = attempts
                        self.save_meta(folder, meta)
                    self.log("försöker", f"{agent.label} reagerade inte, försök {attempts + 1} av 3", "warn")
                    return
                self.log("fel", f"kunde inte väcka {agent.label}: {e}", "error")
                for msg_id in ids:
                    p.set_receipt(self.share, msg_id, "failed", f"herdr: {e}")
                return
        self.forget("wake")
        for msg_id in ids:
            p.set_receipt(self.share, msg_id, "sent")
        self.log("väckt", f"{agent.label} ({agent.pane_id}) · {len(ids)} meddelande{'n' if len(ids) > 1 else ''}", "ok")

    # ------------------------------------------------------------ status och städning

    def write_status(self, running=True):
        agent = self.agent
        status = {"v": p.PROTOCOL_VERSION, "updated": p.iso(p.utc_now()), "vm": self.config.vm,
                  "watcher": {"running": running, "version": VERSION, "pid": os.getpid()},
                  "agent": {"name": agent.label, "status": agent.status, "pane": agent.pane_id} if agent else None,
                  "unread": self.unread(), "pending": len(self.pending())}
        if self.dry_run:
            return
        try:
            p.write_json(self.base / "state.json", {**status, "share": str(self.share)}, overwrite=True)
            if self.share.is_dir():
                p.write_status_file(self.share, status)
        except OSError as e:
            self.say_once("status", "varning", f"kunde inte skriva status: {e.strerror or e}", "warn")

    def cleanup(self):
        now = time.time()
        if now - self.last_cleanup < 600 or self.dry_run:
            return
        self.last_cleanup = now
        if self.outbox.is_dir():
            for f in self.outbox.iterdir():
                old = p.age_seconds(f)
                if f.suffix.lstrip(".") in p.RECEIPTS and old > self.config.receipt_days * 86400:
                    f.unlink(missing_ok=True)
                elif f.name.endswith(".tmp") and old > 86400:
                    f.unlink(missing_ok=True)
                elif f.is_dir() and not f.is_symlink() and old > 86400 and not (self.outbox / f"{f.name}.msg").exists():
                    shutil.rmtree(f, ignore_errors=True)
        to_user = self.share / p.TO_USER
        if to_user.is_dir():
            # Kommandon till VM:n: payload tas bort en timme efter kvittot, allt annat efter receipt_days.
            for f in to_user.iterdir():
                old = p.age_seconds(f)
                stem = f.name.split(".")[0]
                receipted = any((to_user / f"{stem}.{r}").exists() for r in ("done", "failed", "answer"))
                # VM:n kör aldrig ett kommando äldre än ett dygn (ttl_s), så payload utan kvitto är död då.
                if f.is_dir() and not f.is_symlink() and f.name.endswith(".d") and old > (3600 if receipted else 86400 + 3600):
                    shutil.rmtree(f, ignore_errors=True)
                elif old > self.config.receipt_days * 86400:
                    if f.is_dir() and not f.is_symlink():
                        shutil.rmtree(f, ignore_errors=True)
                    else:
                        f.unlink(missing_ok=True)
        # Diagnosrapporter från VM-appen (diag-*.json) i roten.
        for f in self.share.glob("diag-*.json"):
            if f.is_file() and not f.is_symlink() and p.age_seconds(f) > self.config.receipt_days * 86400:
                f.unlink(missing_ok=True)
        for d in (self.read_dir, self.expired_dir):
            for folder in d.iterdir():
                if p.age_seconds(folder) > self.config.keep_days * 86400:
                    shutil.rmtree(folder, ignore_errors=True)
        for leftover in self.incoming.iterdir():
            shutil.rmtree(leftover, ignore_errors=True)

    def prune(self, force_bytes=0):
        """Tar bort de äldsta lästa och utgångna meddelandena tills kvoten räcker."""
        old = sorted((f for d in (self.read_dir, self.expired_dir) for f in d.iterdir()), key=p.age_seconds,
                     reverse=True)
        while old and p.dir_bytes(self.base) + force_bytes > self.config.limits.local_bytes:
            shutil.rmtree(old.pop(0), ignore_errors=True)

    def poll(self):
        self.ingest_all()
        self.expire()
        try:
            # Varje varv: namnet kan ha bytts (ny session i samma pane), och loggen ska visa rätt namn.
            self.resolve(herdr.list_agents())
        except herdr.HerdrError as e:
            self.say_once("herdr", "väntar", f"herdr: {e}", "warn")
        else:
            self.forget("herdr")
        self.wake()
        self.check_rules()
        self.write_status()
        self.cleanup()


# ---------------------------------------------------------------- lås

LOCK_PREFIX = "agent-inbox"


class send_lock:
    """Samma globala lås som agent-inbox.sh: två bevakare får inte båda se agenten ledig och skicka."""

    def __enter__(self):
        self.f = open(p.runtime_dir() / f"{LOCK_PREFIX}-{os.getuid()}-send.lock", "a")
        fcntl.flock(self.f, fcntl.LOCK_EX)
        return self

    def __exit__(self, *exc):
        self.f.close()


def share_running(share):
    """True om en bevakare håller låset för den här delade mappen."""
    f = share_lock(share)
    if f is None:
        return True
    f.close()
    return False


def share_lock(share):
    key = hashlib.sha256(os.path.realpath(share).encode()).hexdigest()[:16]
    f = open(p.runtime_dir() / f"agentic-eye-{os.getuid()}-{key}.lock", "a")
    try:
        fcntl.flock(f, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError:
        f.close()
        return None
    return f


# ---------------------------------------------------------------- kommandon

def _size(n):
    for unit in ("B", "KB", "MB", "GB"):
        if n < 1024 or unit == "GB":
            return f"{n:.0f} {unit}" if unit == "B" else f"{n:.1f} {unit}"
        n /= 1024


def cmd_agents(out):
    paint = Paint(use_color(out))
    agents = herdr.list_agents()
    for line in picker.render(agents, -1, paint, "AGENTER I HERDR")[:-1]:
        print(line, file=out)
    print(paint("  └─", picker.MID), file=out)
    return 0


def cmd_rename(target, name, out):
    agents = herdr.list_agents()
    if target.isdigit() and 1 <= int(target) <= len(agents):
        agent = agents[int(target) - 1]
    else:
        agent = herdr.find_pane(agents, target)
    if not agent:
        print(f"FEL: hittar ingen agent '{target}' (ange pane-id eller nummer från 'agents')", file=sys.stderr)
        return 1
    if any(a.name == name and a.pane_id != agent.pane_id for a in agents):
        print(f"FEL: '{name}' används redan av en annan agent", file=sys.stderr)
        return 1
    herdr.rename(agent.pane_id, name)
    print(f"{agent.pane_id} heter nu {name}", file=out)
    return 0


def parse_age(text):
    """'0', '90s', '30m', '12h', '7d' till sekunder. ValueError om formatet är fel."""
    match = re.fullmatch(r"(\d+)([smhd]?)", text.strip())
    if not match:
        raise ValueError(f"okänd ålder: {text} (till exempel 0, 30m, 12h eller 7d)")
    return int(match.group(1)) * {"": 1, "s": 1, "m": 60, "h": 3600, "d": 86400}[match.group(2)]


def cmd_purge(argv, out):
    """
    Tar bort lästa och utgångna meddelanden på värden. Olästa (inbox/) rörs aldrig: de ska läsas först.
    Det här är användarens kommando. Agenten städar inte i inkorgen (se skillen).
    """
    parser = argparse.ArgumentParser(prog="agentic-eye-watch purge",
                                     description="Ta bort lästa och utgångna meddelanden på värden.")
    parser.add_argument("vm", nargs="?", help="VM-namnet (behövs bara om det finns flera)")
    parser.add_argument("--older-than", default="0", metavar="ÅLDER",
                        help="bara meddelanden äldre än så här: 30m, 12h, 7d (standard 0: alla)")
    parser.add_argument("--dry-run", action="store_true", help="visa bara vad som skulle tas bort")
    args = parser.parse_args(argv)
    try:
        age = parse_age(args.older_than)
    except ValueError as e:
        parser.error(str(e))
    vm = args.vm
    if vm is None:
        vms = p.list_vms()
        if len(vms) != 1:
            parser.error("ange VM:en (" + (", ".join(vms) if vms else "ingen VM konfigurerad") + ")")
        vm = vms[0]
    if not p.VM_RE.fullmatch(vm):
        parser.error(f"ogiltigt VM-namn: {vm}")
    base = p.state_dir(vm)
    removed, size = 0, 0
    for sub in ("read", "expired", "incoming"):
        folder = base / sub
        if not folder.is_dir() or folder.is_symlink():
            continue
        for entry in sorted(folder.iterdir()):
            # Halvfärdiga kopior i incoming/ tas alltid bort. Annars bara det som är gammalt nog.
            if sub != "incoming" and p.age_seconds(entry) < age:
                continue
            removed += 1
            if entry.is_symlink() or not entry.is_dir():
                size += entry.lstat().st_size
                if not args.dry_run:
                    entry.unlink(missing_ok=True)
            else:
                size += p.dir_bytes(entry)
                if not args.dry_run:
                    shutil.rmtree(entry, ignore_errors=True)
    verb = "skulle ta bort" if args.dry_run else "tog bort"
    unread = len(list((base / "inbox").iterdir())) if (base / "inbox").is_dir() else 0
    print(f"agentic-eye · {vm}: {verb} {removed} meddelanden ({size / 1024:.0f} KB) i {base}", file=out)
    if unread:
        print(f"  {unread} olästa i inbox/ rördes inte: läs dem med eye read först", file=out)
    return 0


def _bound_to(vm):
    """" (bunden till NAMN i PANE)" ur bevakarens state.json, eller tom text."""
    try:
        agent = json.loads((p.state_dir(vm) / "state.json").read_text(encoding="utf-8")).get("agent") or {}
    except (OSError, ValueError, AttributeError):
        return ""
    return f" (bunden till {agent.get('name')} i {agent.get('pane')})" if agent.get("pane") else ""


def main(argv=None):
    argv = list(sys.argv[1:] if argv is None else argv)
    out = sys.stdout
    try:
        if argv[:1] == ["agents"]:
            return cmd_agents(out)
        if argv[:1] == ["alias"]:
            if rules.ensure_file():
                print(f"# skapade {rules.path()}", file=sys.stderr)
            elif added := rules.add_missing():
                print(f"# lade till i {rules.path()}: {', '.join(added)}", file=sys.stderr)
            print(rules.alias_line(), file=out)
            return 0
        if argv[:1] == ["purge"]:
            return cmd_purge(argv[1:], out)
        if argv[:1] == ["vms"]:
            return setup.list_vms(share_running, out)
        if argv[:1] in (["edit"], ["remove"]):
            if len(argv) != 2:
                print(f"Användning: agentic-eye-watch {argv[0]} <vm>", file=sys.stderr)
                return 2
            try:
                return (setup.edit if argv[0] == "edit" else setup.remove)(argv[1], share_running)
            except (setup.SetupError, ValueError) as e:
                print(f"FEL: {e}", file=sys.stderr)
                return 1
            except (KeyboardInterrupt, EOFError):
                print("\n  avbrutet", file=sys.stderr)
                return 1
        if argv[:1] == ["init"]:
            vm = setup.wizard()
            print(f"  starta bevakaren med: agentic-eye-watch --vm {vm}", file=out)
            return 0
        if argv[:1] == ["rename"]:
            if len(argv) != 3:
                print("Användning: agentic-eye-watch rename <pane-id|nr> <namn>", file=sys.stderr)
                return 2
            return cmd_rename(argv[1], argv[2], out)
    except herdr.HerdrError as e:
        print(f"FEL: herdr: {e}", file=sys.stderr)
        return 1

    parser = argparse.ArgumentParser(
        prog="agentic-eye-watch", description="Bevakar den delade mappen och väcker agenten.",
        formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog="andra kommandon:\n"
               "  agentic-eye-watch vms                 lista VM:ar\n"
               "  agentic-eye-watch init                lägg till en VM\n"
               "  agentic-eye-watch edit <vm>           byt delad mapp\n"
               "  agentic-eye-watch remove <vm>         ta bort en VM\n"
               "  agentic-eye-watch purge [<vm>] [--older-than 7d]  ta bort lästa meddelanden\n"
               "  agentic-eye-watch agents              lista herdr-agenter\n"
               "  agentic-eye-watch alias               skriv ut aliaset eye-claude\n"
               "  agentic-eye-watch rename <nr> <namn>  byt namn på en agent")
    parser.add_argument("--vm", help="VM-namnet, det vill säga ~/.config/agentic-eye/<vm>.toml")
    target = parser.add_mutually_exclusive_group()
    target.add_argument("--agent", help="herdr-namnet på agenten (måste vara unikt)")
    target.add_argument("--pane", help="herdr pane-id")
    parser.add_argument("--once", action="store_true", help="en runda, sedan avsluta")
    parser.add_argument("--dry-run", action="store_true", help="ändra ingenting, logga bara")
    parser.add_argument("--no-banner", action="store_true")
    args = parser.parse_args(argv)

    vms = p.list_vms()
    if not args.vm:
        interactive = sys.stdin.isatty() and sys.stdout.isatty()
        try:
            if interactive and vms:
                # Alltid en lista, också med en VM: den visar mappen, vilka som redan kör, och n för en ny.
                args.vm = setup.choose_vm(vms, is_running=share_running)
            elif interactive:
                args.vm = setup.wizard()
            elif len(vms) == 1:
                args.vm = vms[0]
            else:
                parser.error("ange --vm (" + (", ".join(vms) if vms else
                             f"ingen konfiguration i {p.config_dir()}: kör agentic-eye-watch init") + ")")
        except (setup.SetupError, KeyboardInterrupt, EOFError):
            print("\n  avbrutet", file=sys.stderr)
            return 1
    try:
        config = p.load_config(args.vm)
    except (ValueError, OSError) as e:
        print(f"FEL: {e}", file=sys.stderr)
        return 1

    lock = None
    if not args.dry_run:
        lock = share_lock(config.share)
        if lock is None:
            print(f"FEL: agentic-eye-watch körs redan för {config.vm} ({config.share}){_bound_to(config.vm)}.",
                  file=sys.stderr)
            print("  En bevakare per VM och delad mapp. Stoppa den för att byta agent. En agent till behöver "
                  "en VM till, med en egen delad mapp.", file=sys.stderr)
            print("  Lägg till en VM: starta agentic-eye-watch utan --vm och välj n, eller kör agentic-eye-watch init",
                  file=sys.stderr)
            return 1

    log = Log(out)
    interactive = not (args.agent or args.pane)
    pane = args.pane
    agent_label = args.agent or pane
    agent_name = None
    if interactive and not args.once:
        try:
            chosen = picker.pick(f"eye-{config.vm}", title=f"VÄLJ AGENT FÖR {config.vm.upper()} · {config.share}",
                                 check_rules=config.rules != "off")
        except picker.Cancelled as e:
            print(f"FEL: {e}", file=sys.stderr)
            return 2
        except herdr.HerdrError as e:
            print(f"FEL: herdr: {e}", file=sys.stderr)
            return 1
        pane, agent_label = chosen.pane_id, f"{chosen.label} ({chosen.pane_id})"
        agent_name = chosen.name or None
    elif interactive:
        print("FEL: --once kräver --agent eller --pane", file=sys.stderr)
        return 2

    if not args.no_banner:
        print(banner(log.paint, VERSION, [("vm", config.vm), ("delad mapp", config.share),
                                          ("agent", agent_label), ("läge", "torrkörning" if args.dry_run else "live")]),
              file=out)
    watcher = Watcher(config, log, pane_id=pane, agent_name=args.agent or agent_name, interactive=interactive,
                      dry_run=args.dry_run, exit_when_lost=interactive and not args.once)
    log("bevakar", f"{watcher.outbox} · poll {config.poll:g} s")
    if config.rules != "off":
        if not args.dry_run and rules.ensure_file():
            log("regler", f"skapade {rules.path()}", "ok")
            log("regler", f"lägg till i ~/.bashrc: {rules.alias_line()}", "info")
        elif not args.dry_run:
            added = rules.add_missing()
            if added:
                log("regler", f"lade till {len(added)} nya regler i {rules.path()}: {', '.join(added)} · "
                              "gäller agenter som startas efter det här", "ok")
        log("regler", f"rules = {config.rules} · {rules.path()}")

    stop = {"now": False}
    code = 0

    def handle_signal(*_):
        stop["now"] = True

    signal.signal(signal.SIGTERM, handle_signal)
    try:
        while True:
            watcher.poll()
            if args.once or stop["now"]:
                break
            if watcher.lost():
                # En bevakare hör till en agentsession. Startas agenten om, startas bevakaren om, och då
                # väljer användaren medvetet igen. VM:n ser att bevakaren inte kör.
                log("borta", f"{watcher.agent_name or 'agenten'} har varit borta i {watcher.LOST_GRACE} s · "
                             "starta om bevakaren och välj agent", "error")
                code = 3
                break
            time.sleep(config.poll)
    except KeyboardInterrupt:
        pass
    finally:
        watcher.write_status(running=False)
        log("stoppad", "bevakaren avslutades", "warn")
        if lock:
            lock.close()
    return code


if __name__ == "__main__":
    sys.exit(main())
