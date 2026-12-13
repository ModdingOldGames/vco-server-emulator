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
