#!/usr/bin/env bash
# Usage: bash check_client.sh <agent-name>
# Compiles the Unity client scripts without Unity: a private copy of Assembly-CSharp.csproj that
# also lists every new Runtime .cs file, built into a private folder, then removed again.
set -u
NAME="${1:?agent name}"
SCRATCH="/d/DoAn/DoAN/tools/agents"; OUTDIR="${DOAN_BUILDS:-/d/claude-tmp/doan-agent-builds}"
cd /d/DoAn/DoAN || exit 1
PROJ="TmpCheck_$NAME.csproj"
# "python" may be the Microsoft Store stub on this PC: prefer the py launcher when it exists.
if command -v py >/dev/null 2>&1; then PY=(py -3); else PY=(python); fi
"${PY[@]}" -I "$SCRATCH/make_csproj.py" "$PROJ" | cut -c1-300
timeout 600 dotnet build "$PROJ" -nologo -v q --artifacts-path "$OUTDIR/build-$NAME" 2>&1 | grep -E " error |Build succeeded" | sort -u | head -40
rm -f "$PROJ"
find obj -maxdepth 3 -iname "*TmpCheck_$NAME*" -exec rm -rf {} + 2>/dev/null
exit 0
