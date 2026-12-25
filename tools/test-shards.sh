#!/usr/bin/env bash
# Runs the integration tests in parallel shards: each shard is its own dotnet test process (its own server fixture on
# ephemeral ports, its own static game clock), so test classes of different shards never share state. Inside a shard the
# tests run one after another as in a plain "dotnet test". The Protocol and Formats tests run beside them.
#
#   tools/test-shards.sh [-n SHARDS] [-t TIMINGS.trx] [-o OUT_DIR] [-c Debug|Release] [-- extra dotnet test args]
#
# -t balances the shards on the per-test durations of an earlier TRX (a plain run's --logger trx); without it the class
# weights of tools/test-weights.txt (seconds a class took, from a full run) are used, and a class not listed there weighs
# 5 s. Heavy classes go first, each onto the lightest shard. Every test has a hard limit (OPENVCO_TEST_HANG, default 15
# minutes, a dotnet test --blame-hang-timeout): a test that hangs past it ends its shard's test host instead of holding
# the run. Needs VCO_CLIENT_PATH (or the usual client install lookup) as the tests do. Exit code: 0 when every
# shard passed. A passed test's own scratch folders (openvco-* in the temp folder, TestFolders) are deleted soon after it; a failed test's
# stay for their server logs, with the shared server's of that shard. OPENVCO_KEEP_TEST_FOLDERS=1 keeps them all.
set -euo pipefail

shards=4
timings=""
out="TestResults/shards"
config="Debug"
while [ $# -gt 0 ]; do
  case "$1" in
    -n) shards="$2"; shift 2 ;;
    -t) timings="$2"; shift 2 ;;
    -o) out="$2"; shift 2 ;;
    -c) config="$2"; shift 2 ;;
    --) shift; break ;;
    *) echo "unknown option $1" >&2; exit 2 ;;
  esac
done

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
mkdir -p "$out"
it=tests/OpenVCO.Integration.Tests
ns=OpenVCO.Integration.Tests

dotnet build "$it" -c "$config" -v q -nologo
dotnet build tests/OpenVCO.Protocol.Tests -c "$config" -v q -nologo
dotnet build tests/OpenVCO.Formats.Tests -c "$config" -v q -nologo

# test classes and their weights (seconds from the timings TRX, else 1 a test)
dotnet test "$it" -c "$config" --no-build --list-tests -nologo \
  | sed -n "s/^ *\($ns\.[A-Za-z0-9_]*\)\..*/\1/p" | sort | uniq -c | awk '{print $2, $1}' > "$out/classes.txt"
if [ -n "$timings" ]; then
  grep -o 'testName="[^"]*"[^>]*duration="[0-9:.]*"' "$timings" \
    | sed 's/testName="\([^"(]*\)[^"]*".*duration="\([0-9]*\):\([0-9]*\):\([0-9.]*\)"/\1 \2 \3 \4/' \
    | awk '{ n = split($1, p, "."); cls = p[1]; for (i = 2; i < n; i++) cls = cls "." p[i]; s[cls] += $2 * 3600 + $3 * 60 + $4 }
           END { for (c in s) print c, s[c] }' > "$out/weights.txt"
  awk 'NR == FNR { w[$1] = $2; next } { print $1, ($1 in w ? w[$1] + 1 : 5) }' "$out/weights.txt" "$out/classes.txt" > "$out/classes.w"
elif [ -f tools/test-weights.txt ]; then
  awk 'NR == FNR { if ($0 !~ /^#/ && NF >= 2) w[$1] = $2; next } { print $1, ($1 in w ? w[$1] + 1 : 5) }' tools/test-weights.txt "$out/classes.txt" > "$out/classes.w"
else
  cp "$out/classes.txt" "$out/classes.w"
fi
hang="${OPENVCO_TEST_HANG:-15min}"

# longest first onto the lightest shard
sort -k2 -g -r "$out/classes.w" | awk -v n="$shards" '
  { best = 0; for (i = 1; i < n; i++) if (load[i] < load[best]) best = i; load[best] += $2; print best, $1 }' > "$out/plan.txt"

pids=()
for ((i = 0; i < shards; i++)); do
  filter=$(awk -v s="$i" '$1 == s { printf "%sFullyQualifiedName~%s.", (n++ ? "|" : ""), $2 }' "$out/plan.txt")
  [ -z "$filter" ] && continue
  dotnet test "$it" -c "$config" --no-build -nologo --filter "$filter" \
    --logger "trx;LogFileName=shard$i.trx" --logger "console;verbosity=normal" --results-directory "$out" \
    --blame-hang-timeout "$hang" --blame-hang-dump-type none "$@" \
    > "$out/shard$i.log" 2>&1 &
  pids+=($!)
done
dotnet test tests/OpenVCO.Protocol.Tests -c "$config" --no-build -nologo --logger "trx;LogFileName=protocol.trx" --results-directory "$out" "$@" > "$out/protocol.log" 2>&1 &
pids+=($!)
dotnet test tests/OpenVCO.Formats.Tests -c "$config" --no-build -nologo --logger "trx;LogFileName=formats.trx" --results-directory "$out" "$@" > "$out/formats.log" 2>&1 &
pids+=($!)

status=0
for pid in "${pids[@]}"; do wait "$pid" || status=1; done
grep -h -E "^(Passed!|Failed!)|Łączna|Total tests|Zakończone|Passed:|Failed:" "$out"/*.log || true
echo "results in $out (shard*.log, *.trx)"
exit $status
