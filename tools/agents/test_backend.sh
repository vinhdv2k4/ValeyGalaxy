#!/usr/bin/env bash
# Usage: test_backend.sh <agent-name> [test-filter]
# Builds and tests the backend into a private folder (never touches the running backend's bin/).
# Without a filter the whole suite runs as 5 processes at once: most classes share one xUnit collection
# (process-wide state), so they cannot run side by side in one process. The last part is "everything the
# others do not name", so no test is ever left out.
set -u
NAME="${1:?agent name}"
FILTER="${2:-}"
# On D: the tests' databases once filled drive C:.
OUT="${DOAN_BUILDS:-/d/claude-tmp/doan-agent-builds}/backend-$NAME"
PROJECT=GameBackend.Tests/GameBackend.Tests.csproj
PARTS=5
cd /d/DoAn/DoAN/Backend || exit 1
LOGS="$OUT/logs"
# The tests' temporary databases: SQLite still holds many when a test ends, so they go when the run is over.
RUNTMP="$OUT/tmp-$$"
mkdir -p "$LOGS" "$RUNTMP"
trap 'rm -rf "$RUNTMP"' EXIT
if ! dotnet build $PROJECT -nologo -v q --artifacts-path "$OUT" > "$LOGS/build.txt" 2>&1; then
  grep -E " error " "$LOGS/build.txt" | sort -u | head -40
  echo "Build FAILED."
  exit 1
fi

run() { # <log> <filter>
  TMP="$(cygpath -w "$RUNTMP")" TEMP="$(cygpath -w "$RUNTMP")" timeout 900 dotnet test $PROJECT --no-build -nologo --logger "console;verbosity=normal" \
    --artifacts-path "$OUT" --filter "$2" > "$1" 2>&1
  echo "exit $?" >> "$1"
}

rm -f "$LOGS"/part*.txt
if [ -n "$FILTER" ]; then
  run "$LOGS/part1.txt" "$FILTER"
else
  declare -a named
  rest=""
  i=0
  for file in GameBackend.Tests/*Tests.cs; do
    class=$(basename "$file" .cs)
    # "EquipmentTests." also matches CoopBarnEquipmentTests: such a class is left to the last part.
    ls GameBackend.Tests | grep -qE ".$class\.cs$" && continue
    part=$((i % PARTS))
    i=$((i + 1))
    [ $part -eq $((PARTS - 1)) ] && continue
    named[$part]="${named[$part]:-}|FullyQualifiedName~$class."
    rest="$rest&FullyQualifiedName!~$class."
  done
  for ((p = 0; p < PARTS - 1; p++)); do run "$LOGS/part$p.txt" "${named[$p]:1}" & done
  run "$LOGS/part$((PARTS - 1)).txt" "${rest:1}" &
  wait
fi

total=0 passed=0 failed=0 broken=0
for log in "$LOGS"/part*.txt; do
  t=$(sed -nE 's/^ *Total tests: ([0-9]+).*/\1/p' "$log"); total=$((total + ${t:-0}))
  t=$(sed -nE 's/^ *Passed: ([0-9]+).*/\1/p' "$log"); passed=$((passed + ${t:-0}))
  t=$(sed -nE 's/^ *Failed: ([0-9]+).*/\1/p' "$log"); failed=$((failed + ${t:-0}))
  grep -A14 -E "^ *Failed [A-Za-z]" "$log" | head -60
  grep -q "^exit 0" "$log" || { broken=1; [ "${t:-0}" = 0 ] && tail -5 "$log"; }
done
if [ $broken -eq 0 ] && [ $total -gt 0 ]; then echo "Passed! - Failed: 0, Passed: $passed, Total: $total"; exit 0; fi
echo "Failed! - Failed: $failed, Passed: $passed, Total: $total"
exit 1
