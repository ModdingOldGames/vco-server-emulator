# the approved reward tables into the data; run after a change of a table or a join, then commit.
#   pieces.sh [suits|no-suits] [--yes]
# First everything is made in a copy. When that changes a value of the data, the changes are shown and nothing is written; --yes writes them.
# A list you did not expect means that somebody changed the data and not the tables: put the change into docs/design/expedition-gear-raises.csv
# or expedition-ceiling-corrections.csv, else the next run takes it back.
set -euo pipefail
export W=${W:-$(cd "$(dirname "$0")/../.." && pwd -W 2>/dev/null || pwd)}; cd "$W"
export PYTHONUTF8=1 PYTHONDONTWRITEBYTECODE=1 PYTHONHASHSEED=0
set=no-suits; yes=
for a in "$@"; do case $a in --yes) yes=1;; suits|no-suits) set=$a;; *) echo "pieces.sh [suits|no-suits] [--yes]"; exit 2;; esac; done
copy=$(mktemp -d); trap 'rm -rf "$copy"' EXIT
touched="data/game/overland data/game/item-looks.json docs/values"
mkdir -p "$copy/data/game" "$copy/docs"
cp -r data/game/overland data/game/item-looks.json data/game/itemprops.json data/game/overland-articles.json "$copy/data/game/"; cp -r docs/values docs/design "$copy/docs/"
export GIT_DIR=$(git rev-parse --absolute-git-dir) # the old values come out of git
root=$(cd "$copy" && pwd -W 2>/dev/null || (cd "$copy" && pwd))
python tools/overland/rewards.py "$root" > "$copy/rewards.log" || { cat "$copy/rewards.log"; exit 1; }
python -X utf8 tools/expedition_clothes_set.py $set --root "$root" > "$copy/set.log" || { cat "$copy/set.log"; exit 1; }
unset GIT_DIR
changes=0
for t in $touched data/game/overland-articles.json; do git --no-pager diff --no-index --ignore-cr-at-eol -U0 -- "$t" "$copy/$t" > "$copy/diff.txt" 2>/dev/null || { changes=1; grep -E '^(\+\+\+|[-+] )|^[-+][a-z"]' "$copy/diff.txt" | cut -c1-600 || true; }; done
if [ $changes = 0 ]; then echo "the data are what the tables say"
elif [ -z "$yes" ]; then echo "NOTHING WRITTEN. The lines above would change; if that is meant: pieces.sh $set --yes"; exit 1
else for t in $touched data/game/overland-articles.json; do cp -r "$copy/$t" "$(dirname $t)/"; done; echo "written"; fi
bash tools/overland/join.sh 2>&1 | grep -v "rules of writing kept" | tail -40
