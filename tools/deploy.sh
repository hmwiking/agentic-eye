#!/usr/bin/env bash
# Bygger och lägger exe-filen i den delade mappen, där VM:n kan hämta den.
#   tools/deploy.sh --out <mapp>   till exempel --out ~/Windows/agentic-eye-app
#
# Varje bygge får ett NYTT filnamn (agentic-eye-<version>-<sha8>.exe), och äldre tas bort. Windows
# kan cacha filer från delningen (Samba i en Docker-VM märker inte ändringar på disken), så en fil
# som skrivs om under samma namn kan ge VM:n en gammal eller trasig kopia. Samma princip som
# PROTOCOL.md: värden skriver aldrig om en fil som VM:n läser.
#
# Kör den nyaste exe-filen en gång och välj Inställningar → Installera, så kopieras den till
# %LOCALAPPDATA%\Programs\agentic-eye och startar automatiskt.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
usage() {
    echo "Användning: tools/deploy.sh --out <mapp>" >&2
    echo "  till exempel --out ~/Windows/agentic-eye-app (dockur) eller --out /mnt/hgfs/Claude/agentic-eye-app (VMware)" >&2
    exit 2
}

OUT=""
while [[ $# -gt 0 ]]; do
    case $1 in
        --out) [[ $# -ge 2 ]] || usage; OUT=$2; shift 2 ;;
        --out=*) OUT=${1#--out=}; shift ;;
        -h|--help) usage ;;
        *) echo "okänt argument: $1" >&2; usage ;;
    esac
done
[[ -n $OUT ]] || usage
# Mappen ovanför målet måste finnas: annars är den delade mappen troligen inte monterad.
if [[ ! -d $(dirname -- "$OUT") ]]; then
    echo "FEL: $(dirname -- "$OUT") finns inte. Är den delade mappen monterad?" >&2
    exit 1
fi

"$ROOT/tools/build.sh" win
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/win/AgenticEye.csproj")
SHA=$(sha256sum "$ROOT/bin/agentic-eye.exe" | cut -c1-8)
NAME="agentic-eye-$VERSION-$SHA.exe"
mkdir -p "$OUT"
if [[ ! -e $OUT/$NAME ]]; then
    cp "$ROOT/bin/agentic-eye.exe" "$OUT/$NAME.tmp"
    mv "$OUT/$NAME.tmp" "$OUT/$NAME"
fi
# Äldre byggen (och det gamla fasta namnet) tas bort. En fil som körs i VM:n kan vara låst: då får
# den ligga kvar till nästa gång.
for old in "$OUT"/agentic-eye*.exe; do
    [[ $old == "$OUT/$NAME" ]] || rm -f -- "$old" 2>/dev/null || true
done
rm -f "$OUT/SHA256SUMS"
echo "→ $OUT/$NAME"
