#!/usr/bin/env bash
# Usage: test_backend.sh <agent-name> [test-filter]
# Builds and tests the backend into a private folder (never touches the running backend's bin/).
set -u
NAME="${1:?agent name}"
FILTER="${2:-}"
OUT="${TEMP:-/tmp}/doan-agent-builds/backend-$NAME"
cd /d/DoAn/DoAN/Backend || exit 1
if [ -n "$FILTER" ]; then
  timeout 900 dotnet test GameBackend.Tests/GameBackend.Tests.csproj -nologo -v q --artifacts-path "$OUT" --filter "$FILTER" 2>&1 | grep -E " error |Passed!|Failed!|\[FAIL\]|Error Message" -A4 | head -60
else
  timeout 900 dotnet test GameBackend.Tests/GameBackend.Tests.csproj -nologo -v q --artifacts-path "$OUT" 2>&1 | grep -E " error |Passed!|Failed!|\[FAIL\]|Error Message" -A4 | head -60
fi
