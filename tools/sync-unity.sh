#!/usr/bin/env bash
# Build the engine-agnostic OpenVCO libraries and copy them into the Unity client.
# Usage: tools/sync-unity.sh [UnityProjectPath]
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY="${1:-$ROOT/../../OpenVCO2007Client}"
DEST="$UNITY/Assets/Plugins/OpenVCO"
OUT="$ROOT/artifacts/unity"
mkdir -p "$DEST" "$OUT"
for p in OpenVCO.Bots OpenVCO.Formats; do
  dotnet build "$ROOT/src/$p/$p.csproj" -c Release -o "$OUT" -nologo -v q
done
for d in OpenVCO.Protocol OpenVCO.Client OpenVCO.Bots OpenVCO.Formats; do
  cp "$OUT/$d.dll" "$DEST/"
  [ -f "$OUT/$d.xml" ] && cp "$OUT/$d.xml" "$DEST/" || true
done
echo "synced to $DEST"

# Names of the server-only articles (quest items and Reborn gear, OVR/OVS/OVQ keys) the install's namelist lacks:
# UiText.Get falls back to them (data/game/generated/server-articles.json, written by the content generator).
if [ -f "$ROOT/data/game/generated/server-articles.json" ]; then
  mkdir -p "$UNITY/Assets/StreamingAssets/OpenVCO"
  cp "$ROOT/data/game/generated/server-articles.json" "$UNITY/Assets/StreamingAssets/OpenVCO/"
fi

# What the skills of articles do, for their tooltips (OpenVCO.Formats.I18n.ArticleSkill): keys and numbers only.
if [ -f "$ROOT/data/game/generated/article-skills.json" ]; then
  cp "$ROOT/data/game/generated/article-skills.json" "$UNITY/Assets/StreamingAssets/OpenVCO/"
fi

# The rooms of the land expeditions: the client's build stops when its map files (not in git) are not exactly these.
if [ -d "$UNITY/Assets/OpenVCO/Editor" ]; then
  for f in "$ROOT"/data/trails/*/*.trail.txt; do basename "$f" .trail.txt; done | LC_ALL=C sort > "$UNITY/Assets/OpenVCO/Editor/trail-rooms.txt"
fi

# The list of the townsfolk's voices (docs/voices.md); the clips themselves lie in the client only.
mkdir -p "$UNITY/Assets/StreamingAssets/OpenVCO/voices"
cp "$ROOT/data/voices/voices.csv" "$UNITY/Assets/StreamingAssets/OpenVCO/voices/"

# Translation tables the client shows its own text with (docs/i18n.md): English-keyed machine translations from
# data/i18n/<lang>, the original game's translations (0.70's own Chinese) from data/game/generated/i18n/<lang> as
# official-*.json.
I18N="$UNITY/Assets/StreamingAssets/OpenVCO/i18n"
for lang in de fr es tr zh; do
  mkdir -p "$I18N/$lang"
  rm -f "$I18N/$lang"/*.json
  for f in client-ui company-quests achievements overland-english overland-names names system strings-by-english hover-by-english goods; do
    [ -f "$ROOT/data/i18n/$lang/$f.json" ] && cp "$ROOT/data/i18n/$lang/$f.json" "$I18N/$lang/" || true
  done
  for f in strings names; do
    if [ -f "$ROOT/data/game/generated/i18n/$lang/$f.json" ]; then
      cp "$ROOT/data/game/generated/i18n/$lang/$f.json" "$I18N/$lang/official-$f.json"
    else
      rm -f "$I18N/$lang/official-$f.json" "$I18N/$lang/official-$f.json.meta"
    fi
  done
done
# The names of the quests for the trade route window; their keys are hashes, no text of the original game.
"$(command -v python3 >/dev/null 2>&1 && python3 -c '' 2>/dev/null && echo python3 || echo python)" "$ROOT/tools/i18n/quest_names.py" "$I18N"
echo "translations synced to $I18N"
