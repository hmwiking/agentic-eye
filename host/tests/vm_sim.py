#!/usr/bin/env python3
"""Låtsas-VM: skriver meddelanden till den delade mappen som Windows-appen gör.

  python3 host/tests/vm_sim.py --share <mapp> [--kind note] [--comment TEXT] [--text TEXT] [FIL ...]

--text blir bilagan clipboard.txt, precis som när appen skickar urklippet.
"""
import argparse
import mimetypes
import os
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from agentic_eye import protocol as p  # noqa: E402


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--share", required=True)
    parser.add_argument("--kind", default="note", choices=p.KINDS)
    parser.add_argument("--comment", default="")
    parser.add_argument("--text", help="text som blir bilagan clipboard.txt")
    parser.add_argument("--window", help="fönstertitel i source")
    parser.add_argument("files", nargs="*")
    args = parser.parse_args(argv)

    attachments = []
    tmp = None
    if args.text is not None:
        tmp = tempfile.NamedTemporaryFile("w", encoding="utf-8", delete=False, suffix=".txt")
        tmp.write(args.text)
        tmp.close()
        attachments.append(("clipboard.txt", tmp.name, "text/plain"))
    for f in args.files:
        mime = mimetypes.guess_type(f)[0] or "application/octet-stream"
        attachments.append((Path(f).name, f, mime))
    source = {"window_title": args.window, "process": "sim.exe"} if args.window else {}
    try:
        msg_id = p.write_message(args.share, args.kind, args.comment, attachments, source)
    finally:
        if tmp:
            os.unlink(tmp.name)
    print(msg_id)
    return 0


if __name__ == "__main__":
    sys.exit(main())
