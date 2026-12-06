#!/usr/bin/env bash
# Bygger Windows-appen på Linux-värden och kör värdens tester.
#   tools/build.sh [win|test|all]   (standard: all)
# Resultat: bin/agentic-eye.exe
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
WHAT=${1:-all}

if [[ $WHAT == test || $WHAT == all ]]; then
    python3 -m unittest discover -s "$ROOT/host/tests"
fi

if [[ $WHAT == win || $WHAT == all ]]; then
    dotnet build "$ROOT/win/AgenticEye.csproj" -c Release -nologo -v quiet \
        -p:EnableSourceControlManagerQueries=false -o "$ROOT/win/bin/out"
    mkdir -p "$ROOT/bin"
    cp "$ROOT/win/bin/out/agentic-eye.exe" "$ROOT/bin/agentic-eye.exe"
    # hgfs kan sätta skrivskydd på filer som gästen rört: håll byggmapparna skrivbara.
    chmod -R u+w "$ROOT/win/obj" "$ROOT/win/bin" 2>/dev/null || true
    echo "bin/agentic-eye.exe ($(stat -c %s "$ROOT/bin/agentic-eye.exe") byte)"
fi
