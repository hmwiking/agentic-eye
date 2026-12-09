"""Protokollet i den delade mappen (se PROTOCOL.md). Delas av bevakaren, eye och vm_sim.

Allt som kommer från VM:n är opålitligt: ID och filnamn kontrolleras mot strikta mönster innan de
används i en sökväg, länkar och annat än vanliga filer avvisas, och storlek och sha256 måste stämma
med manifestet.
"""
import hashlib
import json
import os
import re
import secrets
import shutil
import string
import time
import tomllib
from dataclasses import dataclass, field, fields
from datetime import datetime, timezone
from pathlib import Path

PROTOCOL_VERSION = 1
ID_RE = re.compile(r"^\d{8}T\d{6}Z-[a-z0-9]{6}$")
NAME_RE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._ ()-]{0,99}$")
WINDOWS_RESERVED = re.compile(r"^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\..*)?$", re.IGNORECASE)
KINDS = ("screenshot", "clipboard", "selection", "note", "files", "answer")
ACTIONS = ("clip", "notify", "ask", "file")
RECEIPTS = ("queued", "sent", "read", "failed")
MAX_MANIFEST = 256 * 1024
MAX_COMMENT = 16 * 1024
TEXT_TYPES = ("text/plain",)
# Skript och körbara filer: bilagor med de här ändelserna märks i eye read, och VM-appen varnar när de
# bifogas (win/SafePaths.cs, RiskySuffixes). Samma lista på båda sidor.
RISKY_SUFFIXES = (".exe", ".dll", ".msi", ".scr", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".js",
                  ".jse", ".wsf", ".hta", ".lnk", ".jar", ".sh", ".bash", ".zsh", ".fish", ".py", ".pl", ".rb",
                  ".php", ".appimage", ".deb", ".rpm", ".run", ".bin", ".elf", ".so", ".desktop")

TO_AGENT = "to-agent"
TO_USER = "to-user"
STATUS_PREFIX = "status-"
VM_STATUS = "vm.json"

# {vm} byts mot VM:ns namn ur värdens konfiguration (VM_RE: a-z, 0-9 och -), aldrig mot något från VM:n.
# Då vet agenten vem som väckte den när flera VM:ar delar samma agent.
DEFAULT_PROMPT = ('[agentic-eye] Användaren har skickat något från VM:n {vm}. '
                  'Kör "eye read --vm {vm}" och följ skillen agentic-eye.')


class ProtocolError(Exception):
    """Ett meddelande som inte går att ta emot. retry=True: kan vara en gammal läsning från hgfs."""

    def __init__(self, reason, retry=False):
        super().__init__(reason)
        self.reason = reason
        self.retry = retry


# ---------------------------------------------------------------- ID, namn och tid

def utc_now():
    return datetime.now(timezone.utc)


def iso(dt):
    return dt.strftime("%Y-%m-%dT%H:%M:%SZ")


def parse_iso(text):
    if not isinstance(text, str) or not re.fullmatch(r"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z", text):
        raise ValueError(f"ogiltig tid: {text!r}")
    return datetime.strptime(text, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)


def new_id(now=None):
    now = now or utc_now()
    alphabet = string.ascii_lowercase + string.digits
    return now.strftime("%Y%m%dT%H%M%SZ-") + "".join(secrets.choice(alphabet) for _ in range(6))


def valid_id(text):
    return isinstance(text, str) and bool(ID_RE.fullmatch(text))


def valid_name(text):
    """Ett filnamn som är säkert på både Linux och Windows."""
    return (isinstance(text, str) and bool(NAME_RE.fullmatch(text)) and not text.endswith((".", " "))
            and ".." not in text and not WINDOWS_RESERVED.match(text))


def clean_text(text, limit):
    """Tar bort styrtecken (utom radbrytning och tab) och kortar. För titlar och kommentarer."""
    if not isinstance(text, str):
        return ""
    text = "".join(ch for ch in text if ch in "\n\t" or _printable(ch))
    return text if len(text) <= limit else text[:limit] + "…"


# Styrtecken, och riktningstecken som kan få text att se ut att stå i en annan ordning.
_BIDI = set("‪‫‬‭‮⁦⁧⁨⁩‎‏")


def _printable(ch):
    code = ord(ch)
    return code >= 32 and code != 127 and not 0x80 <= code < 0xA0 and ch not in _BIDI


# ---------------------------------------------------------------- Konfiguration

@dataclass
class Limits:
    attachment_bytes: int = 25 * 1024 * 1024
    message_bytes: int = 60 * 1024 * 1024
    attachments: int = 20
    text_bytes: int = 2 * 1024 * 1024
    unread: int = 30
    per_minute: int = 6
    local_bytes: int = 1024 * 1024 * 1024


@dataclass
class Config:
    vm: str
    path: Path
    share: Path
    prompt: str = DEFAULT_PROMPT
    max_wait: int = 600
    poll: float = 2.0
    stale_retry: int = 30
    receipt_days: int = 7
    keep_days: int = 14
    rules: str = "strict"
    limits: Limits = field(default_factory=Limits)

    @property
    def wake_prompt(self):
        """Prompttexten som agenten väcks med, med VM:ns namn i stället för {vm}."""
        return self.prompt.replace("{vm}", self.vm)


VM_RE = re.compile(r"^[a-z0-9][a-z0-9-]{0,31}$")


def config_dir():
    return Path(os.environ.get("AGENTIC_EYE_CONFIG_DIR")
                or Path(os.environ.get("XDG_CONFIG_HOME") or Path.home() / ".config") / "agentic-eye")


def state_root():
    return Path(os.environ.get("AGENTIC_EYE_STATE_DIR")
                or Path(os.environ.get("XDG_STATE_HOME") or Path.home() / ".local" / "state") / "agentic-eye")


def runtime_dir():
    return Path(os.environ.get("XDG_RUNTIME_DIR") or "/tmp")


def list_vms():
    directory = config_dir()
    return sorted(p.stem for p in directory.glob("*.toml") if VM_RE.fullmatch(p.stem)) if directory.is_dir() else []


def load_config(vm):
    if not VM_RE.fullmatch(vm or ""):
        raise ValueError(f"ogiltigt VM-namn: {vm!r} (a-z, 0-9 och -)")
    path = config_dir() / f"{vm}.toml"
    if not path.is_file():
        raise ValueError(f"hittar ingen konfiguration för '{vm}': {path}")
    with open(path, "rb") as f:
        data = tomllib.load(f)
    if "share" not in data:
        raise ValueError(f"{path}: share saknas")
    limits_data = data.pop("limits", {}) or {}
    known = {f.name for f in fields(Limits)}
    unknown = set(limits_data) - known
    if unknown:
        raise ValueError(f"{path}: okända gränser: {', '.join(sorted(unknown))}")
    allowed = {"share", "prompt", "max_wait", "poll", "stale_retry", "receipt_days", "keep_days", "rules"}
    unknown = set(data) - allowed
    if unknown:
        raise ValueError(f"{path}: okända nycklar: {', '.join(sorted(unknown))}")
    config = Config(vm=vm, path=path, share=Path(os.path.expanduser(data.pop("share"))),
                    limits=Limits(**limits_data), **data)
    check_config_location(config)
    if not config.prompt.strip() or config.prompt.lstrip().startswith("-"):
        raise ValueError(f"{path}: prompt får inte vara tom eller börja med '-'")
    if config.rules not in ("warn", "strict", "off"):
        raise ValueError(f"{path}: rules ska vara warn, strict eller off, inte {config.rules!r}")
    return config


def check_config_location(config):
    """Konfigurationen (och prompttexten) får inte kunna ändras från VM:n."""
    conf = Path(os.path.realpath(config.path))
    share = Path(os.path.realpath(config.share))
    home = Path(os.path.realpath(Path.home()))
    if conf.is_relative_to(Path("/mnt/hgfs")) or conf.is_relative_to(share):
        raise ValueError(f"konfigurationen får inte ligga på den delade mappen: {config.path}")
    common = Path(os.path.commonpath([conf, share]))
    if common != home and common.is_relative_to(home):
        raise ValueError(f"konfigurationen delar mappen {common} med den delade mappen, flytta den")


def state_dir(vm):
    return state_root() / vm


def vms_sharing(share, exclude=None):
    """
    VM:ar vars delade mapp är share, ligger i den eller innehåller den. En bevakare per delad mapp:
    två VM:ar i samma mapp skulle läsa varandras meddelanden.
    """
    want = os.path.realpath(os.path.expanduser(str(share)))
    found = []
    for vm in list_vms():
        if vm == exclude:
            continue
        try:
            other = os.path.realpath(str(load_config(vm).share))
        except (ValueError, OSError):
            continue
        if other == want or other.startswith(want + os.sep) or want.startswith(other + os.sep):
            found.append(vm)
    return found


def risky_name(name):
    """Ett skript eller en körbar fil, bedömt efter filnamnets ändelse (innehållet läses inte)."""
    return str(name).lower().endswith(RISKY_SUFFIXES)


# ---------------------------------------------------------------- Filer

def atomic_write(path, data, overwrite=False):
    """Skriver till .tmp och döper om. Skriver aldrig över om inte overwrite=True."""
    path = Path(path)
    if not overwrite and path.exists():
        raise FileExistsError(path)
    tmp = path.with_name(f"{path.name}.{secrets.token_hex(4)}.tmp")
    if isinstance(data, str):
        data = data.encode("utf-8")
    with open(tmp, "xb") as f:
        f.write(data)
        f.flush()
        os.fsync(f.fileno())
    os.replace(tmp, path)


def write_json(path, obj, overwrite=False):
    atomic_write(path, json.dumps(obj, ensure_ascii=False, indent=1) + "\n", overwrite=overwrite)


def read_limited(path, limit):
    """Läser en vanlig fil, aldrig via en länk, och högst limit byte."""
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW)
    with os.fdopen(fd, "rb") as f:
        if not _is_regular(f):
            raise ProtocolError("inte en vanlig fil")
        data = f.read(limit + 1)
    if len(data) > limit:
        raise ProtocolError(f"större än {limit} byte")
    return data


def _is_regular(f):
    import stat
    return stat.S_ISREG(os.fstat(f.fileno()).st_mode)


def copy_verified(src, dst, size, sha256):
    """Kopierar src till en ny fil dst och kontrollerar storlek och sha256 under tiden."""
    try:
        fd = os.open(src, os.O_RDONLY | os.O_NOFOLLOW)
    except FileNotFoundError:
        raise ProtocolError(f"bilagan saknas: {Path(src).name}", retry=True)
    except OSError as e:
        raise ProtocolError(f"kan inte öppna {Path(src).name}: {e.strerror}")
    digest = hashlib.sha256()
    copied = 0
    with os.fdopen(fd, "rb") as f:
        if not _is_regular(f):
            raise ProtocolError(f"inte en vanlig fil: {Path(src).name}")
        with open(dst, "xb") as out:
            while chunk := f.read(1024 * 1024):
                copied += len(chunk)
                if copied > size:
                    break
                digest.update(chunk)
                out.write(chunk)
    if copied != size:
        raise ProtocolError(f"{Path(src).name}: {copied} byte, manifestet säger {size}", retry=True)
    if digest.hexdigest() != sha256:
        raise ProtocolError(f"{Path(src).name}: sha256 stämmer inte", retry=True)


def sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as f:
        while chunk := f.read(1024 * 1024):
            digest.update(chunk)
    return digest.hexdigest()


def dir_bytes(path):
    total = 0
    for root, _, files in os.walk(path):
        for name in files:
            try:
                total += os.lstat(os.path.join(root, name)).st_size
            except OSError:
                pass
    return total


# ---------------------------------------------------------------- Manifest (VM → agent)

def validate_manifest(raw, expected_id, limits):
    """Kontrollerar ett manifest. Returnerar en rensad dict. Kastar ProtocolError."""
    if len(raw) > MAX_MANIFEST:
        raise ProtocolError(f"manifestet är större än {MAX_MANIFEST} byte")
    try:
        data = json.loads(raw.decode("utf-8"))
    except (UnicodeDecodeError, json.JSONDecodeError):
        # En halvskriven fil från hgfs ser ut så här.
        raise ProtocolError("manifestet är inte giltig JSON", retry=True)
    if not isinstance(data, dict):
        raise ProtocolError("manifestet är inte ett JSON-objekt")
    if data.get("v") != PROTOCOL_VERSION:
        raise ProtocolError(f"okänd protokollversion {data.get('v')!r}")
    if data.get("id") != expected_id:
        raise ProtocolError("id i manifestet stämmer inte med filnamnet")
    kind = data.get("kind")
    if kind not in KINDS:
        raise ProtocolError(f"okänd kind {kind!r}")
    # created är VM:ns klocka och bara information. Klockorna kan skilja timmar (fel tidszon i en VM),
    # så all tidsberäkning på värden utgår från när värden själv såg meddelandet.
    try:
        created = parse_iso(data.get("created"))
    except ValueError as e:
        raise ProtocolError(str(e))

    comment = data.get("comment", "")
    if not isinstance(comment, str) or len(comment.encode("utf-8")) > MAX_COMMENT:
        raise ProtocolError(f"comment saknas eller är längre än {MAX_COMMENT} byte")

    source = data.get("source") or {}
    if not isinstance(source, dict):
        raise ProtocolError("source är inte ett objekt")
    clean_source = {}
    for key in ("capture", "window_title", "process"):
        if key in source:
            clean_source[key] = clean_text(source[key], 200)
    rect = source.get("rect")
    if isinstance(rect, list) and len(rect) == 4 and all(isinstance(v, int) for v in rect):
        clean_source["rect"] = rect

    attachments = data.get("attachments", [])
    if not isinstance(attachments, list) or len(attachments) > limits.attachments:
        raise ProtocolError(f"attachments saknas eller fler än {limits.attachments}")
    seen = set()
    total = 0
    clean_attachments = []
    for a in attachments:
        if not isinstance(a, dict):
            raise ProtocolError("en bilaga är inte ett objekt")
        name, size, sha, mime = a.get("name"), a.get("bytes"), a.get("sha256"), a.get("type", "application/octet-stream")
        if not valid_name(name) or name.lower() in seen:
            raise ProtocolError(f"ogiltigt eller dubbelt filnamn {name!r}")
        seen.add(name.lower())
        if not isinstance(size, int) or size < 0 or size > limits.attachment_bytes:
            raise ProtocolError(f"{name}: storleken saknas eller är över {limits.attachment_bytes} byte")
        if not isinstance(sha, str) or not re.fullmatch(r"[0-9a-f]{64}", sha):
            raise ProtocolError(f"{name}: ogiltig sha256")
        if not isinstance(mime, str) or not re.fullmatch(r"[a-z]+/[a-z0-9.+-]{1,60}", mime):
            raise ProtocolError(f"{name}: ogiltig typ")
        if mime in TEXT_TYPES and size > limits.text_bytes:
            raise ProtocolError(f"{name}: text större än {limits.text_bytes} byte")
        total += size
        clean_attachments.append({"name": name, "type": mime, "bytes": size, "sha256": sha})
    if total > limits.message_bytes:
        raise ProtocolError(f"meddelandet är större än {limits.message_bytes} byte")

    reply = data.get("in_reply_to")
    if reply is not None and not valid_id(reply):
        raise ProtocolError("ogiltigt in_reply_to")

    return {"v": PROTOCOL_VERSION, "id": expected_id, "created": iso(created), "kind": kind,
            "comment": clean_text(comment, MAX_COMMENT), "source": clean_source,
            "attachments": clean_attachments, "in_reply_to": reply}


def build_manifest(msg_id, kind, comment="", attachments=(), source=None, in_reply_to=None, created=None):
    """Bygger ett manifest. attachments: (namn, sökväg, typ). Används av vm_sim och testerna."""
    return {"v": PROTOCOL_VERSION, "id": msg_id, "created": iso(created or utc_now()), "kind": kind,
            "comment": comment, "source": source or {},
            "attachments": [{"name": name, "type": mime, "bytes": os.path.getsize(path),
                             "sha256": sha256_file(path)} for name, path, mime in attachments],
            "in_reply_to": in_reply_to}


def write_message(share, kind, comment="", attachments=(), source=None, in_reply_to=None, msg_id=None,
                  created=None):
    """Skriver ett meddelande som VM:n gör: bilagorna först, manifestet sist. Returnerar ID."""
    msg_id = msg_id or new_id()
    outbox = Path(share) / TO_AGENT
    folder = outbox / msg_id
    folder.mkdir()
    for name, path, _ in attachments:
        atomic_write(folder / name, Path(path).read_bytes())
    manifest = build_manifest(msg_id, kind, comment, attachments, source, in_reply_to, created)
    write_json(outbox / f"{msg_id}.msg", manifest)
    return msg_id


# ---------------------------------------------------------------- Kvitton i den delade mappen

def set_receipt(share, msg_id, state, reason=None):
    """Döper om meddelandets kvitto (eller .msg) till <id>.<state>. Skapar ett om inget finns."""
    outbox = Path(share) / TO_AGENT
    target = outbox / f"{msg_id}.{state}"
    current = None
    for suffix in ("msg", "sending") + RECEIPTS:
        candidate = outbox / f"{msg_id}.{suffix}"
        if candidate.exists() and not candidate.is_symlink():
            current = candidate
            break
    try:
        if current and current != target:
            os.replace(current, target)
        elif not current:
            atomic_write(target, "", overwrite=True)
        if reason:
            with open(target, "a", encoding="utf-8") as f:
                f.write(f"\nreason={clean_text(reason, 300).replace(chr(10), ' ')}\n")
    except OSError:
        return False
    return True


# ---------------------------------------------------------------- Kommandon (agent → VM)

def write_command(share, action, body, payload=(), ttl=600, cmd_id=None):
    """Skriver ett kommando till to-user/: payload först, kommandofilen sist. payload: (namn, sökväg)."""
    if action not in ACTIONS:
        raise ValueError(f"okänd åtgärd {action!r}")
    cmd_id = cmd_id or new_id()
    inbox = Path(share) / TO_USER
    entries = []
    if payload:
        folder = inbox / f"{cmd_id}.d"
        folder.mkdir()
        for name, path in payload:
            if not valid_name(name):
                raise ValueError(f"ogiltigt filnamn {name!r}")
            src = Path(path)
            if src.is_symlink() or not src.is_file():
                raise ValueError(f"inte en vanlig fil: {path}")
            atomic_write(folder / name, src.read_bytes())
            entries.append({"name": name, "bytes": src.stat().st_size, "sha256": sha256_file(src)})
    now = utc_now()
    command = {"v": PROTOCOL_VERSION, "id": cmd_id, "created": iso(now),
               "expires": iso(datetime.fromtimestamp(now.timestamp() + ttl, timezone.utc)), "ttl_s": ttl,
               "action": action, action: body, "payload": entries}
    write_json(inbox / f"{cmd_id}.cmd", command)
    return cmd_id


MAX_CLIP_TEXT = 512 * 1024
MAX_PAYLOAD = 25 * 1024 * 1024


def command_receipt(share, cmd_id):
    """VM:ns kvitto för ett kommando: ("done"|"failed"|"answer", orsak) eller (None, None)."""
    folder = Path(share) / TO_USER
    for state in ("failed", "done", "answer"):
        path = folder / f"{cmd_id}.{state}"
        if path.is_file() and not path.is_symlink():
            reason = None
            try:
                for line in read_limited(path, 64 * 1024).decode("utf-8", "replace").splitlines():
                    if line.startswith("reason="):
                        reason = clean_text(line[7:], 300)
            except (OSError, ProtocolError):
                pass
            return state, reason
    return None, None


def read_answer(share, cmd_id):
    """VM:ns svar på ask: {"choice": str|None, "text": str, "message": id|None}, eller None."""
    path = Path(share) / TO_USER / f"{cmd_id}.answer"
    try:
        data = json.loads(read_limited(path, 64 * 1024))
    except (OSError, ValueError, ProtocolError):
        return None
    if not isinstance(data, dict) or data.get("v") != 1:
        return None
    choice = data.get("choice")
    text = data.get("text") or ""
    message = data.get("message")
    return {"choice": clean_text(choice, 40) if isinstance(choice, str) and choice else None,
            "text": clean_text(text, 4000) if isinstance(text, str) else "",
            "message": message if isinstance(message, str) and valid_id(message) else None}


def write_status_file(share, status):
    """
    Värdens hjärtslag som en NY fil varje gång (status-<ms>.json), och de äldre tas bort.
    Samma princip som tia-connectors kö: en fil som skrivs om under samma namn kan VM:n se en gammal
    kopia av, eftersom Samba i en Docker-VM inte märker ändringar som görs direkt på disken.
    """
    share = Path(share)
    name = f"{STATUS_PREFIX}{int(time.time() * 1000):013d}.json"
    write_json(share / name, status)
    for old in share.glob(f"{STATUS_PREFIX}*.json"):
        if old.name < name:
            old.unlink(missing_ok=True)
    (share / "status.json").unlink(missing_ok=True)  # från v0.1.0


def latest_status_file(share):
    files = sorted(Path(share).glob(f"{STATUS_PREFIX}*.json"))
    return files[-1] if files else None


def remove_tree(path):
    shutil.rmtree(path, ignore_errors=True)


def age_seconds(path):
    try:
        return time.time() - os.lstat(path).st_mtime
    except OSError:
        return 0
