#!/usr/bin/env bash
# Installerar agentic-eye på Linux-värden. Går att köra flera gånger.
#   tools/install.sh [--claude-dir DIR]... [--no-init]
#   tools/install.sh --uninstall [--claude-dir DIR]...
#
# Gör:
#   - symlänkar eye och agentic-eye-watch i ~/.local/bin (eller $XDG_BIN_HOME)
#   - symlänkar skillen i <konto>/skills för varje Claude-konto: ~/.claude, $CLAUDE_CONFIG_DIR, ~/.claude-*/
#     som ser ut som ett konto, rigg:s konton (~/.config/rigg/claude) och varje --claude-dir
#   - skapar regelfilen ~/.config/agentic-eye/agent-settings.json (skrivs aldrig över)
#   - lägger aliaset eye-claude i ~/.bashrc, mellan # BEGIN agentic-eye och # END agentic-eye
#   - kör agentic-eye-watch init om ingen VM finns (i en terminal, inte med --no-init)
#
# Skriver aldrig över en fil eller en symlänk som pekar någon annanstans: den hoppas över med en
# varning. --uninstall tar bort symlänkarna som pekar hit och blocket i ~/.bashrc. Konfigurationen,
# regelfilen och mottagna meddelanden lämnas kvar.
# Windows-appen installeras i VM:n, se README.
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/.." && pwd)
BIN_DIR=${XDG_BIN_HOME:-$HOME/.local/bin}
BASHRC=$HOME/.bashrc
BEGIN="# BEGIN agentic-eye"
END="# END agentic-eye"

UNINSTALL=0
INIT=1
CLAUDE_DIRS=("$HOME/.claude")
[[ -n ${CLAUDE_CONFIG_DIR:-} ]] && CLAUDE_DIRS+=("$CLAUDE_CONFIG_DIR")

while [[ $# -gt 0 ]]; do
    case $1 in
        --uninstall) UNINSTALL=1 ;;
        --no-init) INIT=0 ;;
        --claude-dir)
            [[ $# -ge 2 ]] || { echo "FEL: --claude-dir behöver en mapp" >&2; exit 2; }
            CLAUDE_DIRS+=("${2/#\~/$HOME}"); shift ;;
        -h|--help) sed -n '2,17p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) echo "FEL: okänt argument $1 (se --help)" >&2; exit 2 ;;
    esac
    shift
done

if [[ -t 1 && -z ${NO_COLOR:-} ]]; then
    G=$'\e[38;5;46m' P=$'\e[38;5;157m' D=$'\e[38;5;28m' A=$'\e[38;5;214m' R=$'\e[0m'
else
    G= P= D= A= R=
fi
ok()   { echo "  ${G}✓${R} ${P}$1${R} ${D}${2:-}${R}"; }
skip() { echo "  ${A}!${R} ${P}$1${R} ${D}${2:-}${R}"; }
head_() { echo; echo "  ${G}┌─ $1${R}"; }

# Andra Claude-konton: ~/.claude-*/ med settings.json, .credentials.json eller projects/ (t.ex.
# ~/.claude-personal), och rigg:s konton (~/.config/rigg/claude: "<identitet> <mapp>" per rad).
for d in "$HOME"/.claude-*/; do
    d=${d%/}
    [[ -L $d ]] && continue
    [[ -e $d/settings.json || -e $d/.credentials.json || -d $d/projects ]] && CLAUDE_DIRS+=("$d")
done
RIGG_CLAUDE=${XDG_CONFIG_HOME:-$HOME/.config}/rigg/claude
if [[ -f $RIGG_CLAUDE ]]; then
    while read -r _ d _; do
        [[ -n ${d:-} ]] && CLAUDE_DIRS+=("${d/#\~/$HOME}")
    done < "$RIGG_CLAUDE"
fi

# Unika Claude-mappar, i ordning.
declare -A seen=()
dirs=()
for d in "${CLAUDE_DIRS[@]}"; do
    d=${d%/}
    [[ -n ${seen[$d]:-} ]] && continue
    seen[$d]=1
    dirs+=("$d")
done

# link <mål> <länk>: skapar länken, eller lämnar den om den redan pekar rätt.
link() {
    local target=$1 path=$2
    if [[ -L $path && ! -e $path ]]; then
        # Pekar på något som inte finns längre, till exempel ett repo som flyttats.
        local old
        old=$(readlink "$path")
        ln -sfn "$target" "$path"
        ok "ersatt, pekade på $old som inte finns" "$path → $target"
    elif [[ -L $path ]]; then
        if [[ $(readlink -f "$path") == "$(readlink -f "$target")" ]]; then
            ok "finns redan" "$path"
        else
            skip "hoppar över, pekar på $(readlink "$path")" "$path"
        fi
    elif [[ -e $path ]]; then
        skip "hoppar över, finns redan och är ingen symlänk" "$path"
    else
        mkdir -p "$(dirname "$path")"
        ln -s "$target" "$path"
        ok "länkad" "$path → $target"
    fi
}

# unlink_ours <länk>: tar bort länken bara om den pekar in i det här repot.
unlink_ours() {
    local path=$1
    if [[ -L $path && $(readlink -f "$path") == "$ROOT"/* ]]; then
        rm "$path"
        ok "borttagen" "$path"
    elif [[ -e $path || -L $path ]]; then
        skip "lämnad, hör inte till $ROOT" "$path"
    fi
}

# Skriver om blocket i ~/.bashrc (tomt innehåll tar bort det). Säkerhetskopia före första ändringen.
bashrc_block() {
    local content=$1 tmp
    [[ -e $BASHRC || -n $content ]] || return 0
    touch "$BASHRC"
    tmp=$(mktemp)
    awk -v b="$BEGIN" -v e="$END" '$0 == b { skip = 1; next } $0 == e { skip = 0; next } !skip' "$BASHRC" > "$tmp"
    local outside
    outside=$(grep -n '^[[:space:]]*alias eye-claude=' "$tmp" | cut -d: -f1 | paste -sd, || true)
    [[ -z $outside || -z $content ]] || skip "aliaset finns också utanför blocket, rad $outside: ta bort det" "$BASHRC"
    if [[ -n $content ]]; then
        [[ -s $tmp && $(tail -c1 "$tmp") != "" ]] && echo >> "$tmp"
        printf '%s\n%s\n%s\n' "$BEGIN" "$content" "$END" >> "$tmp"
    fi
    if cmp -s "$tmp" "$BASHRC"; then
        rm "$tmp"
        ok "oförändrad" "$BASHRC"
        return 0
    fi
    cp "$BASHRC" "$BASHRC.bak.$(date +%Y%m%d-%H%M%S)"
    cat "$tmp" > "$BASHRC"
    rm "$tmp"
    ok "${2:-uppdaterad}" "$BASHRC"
}

if [[ $UNINSTALL == 1 ]]; then
    head_ "AVINSTALLERAR AGENTIC-EYE"
    unlink_ours "$BIN_DIR/eye"
    unlink_ours "$BIN_DIR/agentic-eye-watch"
    for d in "${dirs[@]}"; do unlink_ours "$d/skills/agentic-eye"; done
    bashrc_block "" "aliaset borttaget"
    echo "  ${D}kvar: ~/.config/agentic-eye/ (konfiguration och regelfil) och ~/.local/state/agentic-eye/${R}"
    exit 0
fi

head_ "INSTALLERAR AGENTIC-EYE"

# Python 3.11 eller senare (tomllib).
if ! python3 -c 'import sys; sys.exit(sys.version_info < (3, 11))' 2>/dev/null; then
    echo "FEL: agentic-eye behöver python3 3.11 eller senare" >&2
    exit 1
fi
command -v herdr >/dev/null || skip "herdr finns inte i PATH: bevakaren behöver den"

link "$ROOT/host/bin/eye" "$BIN_DIR/eye"
link "$ROOT/host/bin/agentic-eye-watch" "$BIN_DIR/agentic-eye-watch"
for d in "${dirs[@]}"; do link "$ROOT/agent/skills/agentic-eye" "$d/skills/agentic-eye"; done

# Regelfilen och aliaset. Aliaset (inte ett skript), så att en shell-funktion claude() från t.ex. rigg
# fortfarande används.
alias_line=$("$ROOT/host/bin/agentic-eye-watch" alias 2>/dev/null)
ok "regelfil" "${AGENTIC_EYE_CONFIG_DIR:-${XDG_CONFIG_HOME:-$HOME/.config}/agentic-eye}/agent-settings.json"
bashrc_block "$alias_line" "aliaset eye-claude"

case ":$PATH:" in
    *":$BIN_DIR:"*) ;;
    *) skip "$BIN_DIR finns inte i PATH" "lägg till: export PATH=\"$BIN_DIR:\$PATH\"" ;;
esac

if [[ $INIT == 1 ]] && ! compgen -G "${AGENTIC_EYE_CONFIG_DIR:-${XDG_CONFIG_HOME:-$HOME/.config}/agentic-eye}/*.toml" >/dev/null; then
    if [[ -t 0 && -t 1 ]]; then
        "$ROOT/host/bin/agentic-eye-watch" init
    else
        skip "ingen VM ännu" "kör: agentic-eye-watch init"
    fi
fi

echo
echo "  ${G}» ${P}nästa steg:${R}"
echo "    ${P}source ~/.bashrc${R}"
echo "    ${P}eye-claude${R}              ${D}starta agenten med reglerna (också eye-claude --resume)${R}"
echo "    ${P}agentic-eye-watch${R}       ${D}i en egen herdr-pane: välj agenten${R}"
echo "    ${D}Windows-appen: se README, Kom igång i VM:n${R}"
