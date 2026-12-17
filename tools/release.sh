#!/usr/bin/env bash
# Bygger en release och lägger upp den som utkast på GitHub.
#   tools/release.sh            kontrollera, bygg, skapa utkastet
#   tools/release.sh --no-gh    bara kontrollera och bygga (dist/)
#
# Kräver: ren arbetskatalog, HEAD taggad v<version> och taggen pushad, samma version i
# win/AgenticEye.csproj och host/agentic_eye/__init__.py, och ett avsnitt "## <version>" i
# CHANGELOG.md (blir release-texten). Utkastet publiceras för hand på GitHub, eller med
#   gh release edit v<version> --draft=false
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
cd "$ROOT"

GH=1
case ${1:-} in
    "") ;;
    --no-gh) GH=0 ;;
    -h|--help) sed -n '2,9p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "FEL: okänt argument $1 (se --help)" >&2; exit 2 ;;
esac

fail() { echo "FEL: $1" >&2; exit 1; }

VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' win/AgenticEye.csproj)
HOST_VERSION=$(sed -n 's/^VERSION = "\(.*\)"$/\1/p' host/agentic_eye/__init__.py)
TAG="v$VERSION"
[[ -n $VERSION ]] || fail "ingen <Version> i win/AgenticEye.csproj"
[[ $VERSION == "$HOST_VERSION" ]] || fail "versionerna skiljer: appen $VERSION, värden ${HOST_VERSION:-saknas}"
[[ -z $(git status --porcelain) ]] || fail "arbetskatalogen är inte ren"
[[ $(git rev-parse HEAD) == $(git rev-parse -q --verify "$TAG^{commit}" 2>/dev/null) ]] \
    || fail "HEAD är inte taggad $TAG (git tag -a $TAG -m \"agentic-eye $VERSION\")"

# Release-texten: avsnittet för versionen i CHANGELOG.md, fram till nästa "## ".
NOTES=$(awk -v v="## $VERSION" '$0 == v || index($0, v " ") == 1 { on = 1; next } on && /^## / { exit } on' CHANGELOG.md)
[[ -n ${NOTES//[[:space:]]/} ]] || fail "inget avsnitt \"## $VERSION\" i CHANGELOG.md"

if [[ $GH == 1 ]]; then
    command -v gh >/dev/null || fail "gh saknas (eller kör med --no-gh)"
    git ls-remote --exit-code --tags origin "refs/tags/$TAG" >/dev/null || fail "taggen $TAG är inte pushad (git push origin $TAG)"
    ! gh release view "$TAG" >/dev/null 2>&1 || fail "releasen $TAG finns redan"
fi

"$ROOT/tools/build.sh" all
rm -rf dist
mkdir dist
EXE="agentic-eye-$VERSION.exe"
cp bin/agentic-eye.exe "dist/$EXE"
(cd dist && sha256sum "$EXE" > SHA256SUMS)
echo "→ dist/$EXE"
cat dist/SHA256SUMS

if [[ $GH == 1 ]]; then
    printf '%s\n' "$NOTES" | gh release create "$TAG" "dist/$EXE" dist/SHA256SUMS \
        --draft --verify-tag --title "agentic-eye $VERSION" --notes-file -
    echo "Utkastet är skapat. Läs igenom det på GitHub och publicera."
fi
