#!/bin/bash
# After a change of monsters, drops or quests: can every quest still be done, does every link lead there, how long does it take.
#   tools/quest-audit.sh            runs the quest tests, writes docs/quest-audit* anew and says what is new and what is gone since HEAD
#   tools/quest-audit.sh --compare  only compares the files that are there with HEAD
# Needs a finished build of the tests (dotnet build tests/OpenVCO.Integration.Tests -c Release) and, after a change of generated data,
# a run of the content generator before it. It takes a few minutes and a server: on the shared machine only in a slot of one's own.
cd "$(dirname "$0")/.." || exit 2
code=0
if [ "$1" != "--compare" ]; then
  log=$(mktemp)
  VCO_WRITE_QUEST_AUDIT=1 nice -n 10 dotnet test tests/OpenVCO.Integration.Tests -c Release --no-build \
    --filter "QuestAuditTests|RouteAuditTests|QuestPlayAuditTests|StoryFoesTests|FleetQuestFightTests|QuestOrderTests|JournalObjectivesTests" \
    --logger 'console;verbosity=normal' -- xunit.maxParallelThreads=2 > "$log" 2>&1
  code=$?
  grep -E "\[FAIL\]|^ *(Passed|Failed|Total)" "$log" | sort -u
  echo "whole output: $log"
fi
python -X utf8 - <<'E'
import csv, io, json, subprocess
def old(path):
    r = subprocess.run(['git', 'show', 'HEAD:' + path], capture_output=True)
    return r.stdout.decode('utf-8-sig') if r.returncode == 0 else ''
def now(path):
    try: return open(path, encoding='utf-8-sig').read()
    except FileNotFoundError: return ''
def bad(text):
    # the words of a finding hold numbers that move with every change: the same check of the same quest at the same grade is the same finding
    found = {}
    for r in csv.DictReader(io.StringIO(text)):
        if r.get('grade') in ('stop', 'hard', 'said'):
            found.setdefault((r['grade'], r.get('check') or r.get('kind'), r.get('id') or r.get('quest'), r.get('name', '')), r.get('detail', ''))
    return found
for path in ('docs/quest-audit-quests.csv', 'docs/quest-audit-routes.csv', 'docs/quest-audit-play.csv'):
    a, b = bad(old(path)), bad(now(path))
    print(f'{path}: {len(b)} findings, was {len(a)}')
    for k in sorted(b.keys() - a.keys()): print('  NEW ', *k, '|', b[k][:200])
    for k in sorted(a.keys() - b.keys()): print('  gone', *k)
a, b = (json.loads(t or '{}') for t in (old('data/game/quest-advice.json'), now('data/game/quest-advice.json')))
for k in sorted(set(a) | set(b)):
    if a.get(k) != b.get(k): print('  the offer of', k, 'warns otherwise:', a.get(k), '->', b.get(k))
E
exit $code
