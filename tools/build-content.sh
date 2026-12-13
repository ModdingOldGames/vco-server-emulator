#!/usr/bin/env bash
# Rebuilds data/game/generated (or generated-121) from your own Voyage Century Online client install.
# The generated content is extracted from the original client's data files, so it is not part of this repository.
# Usage: tools/build-content.sh "<path to the client's voyage folder>" [0.70|1.21]
#        (or set VCO_CLIENT_PATH). Requires the .NET 9 SDK.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
CLIENT="${1:-${VCO_CLIENT_PATH:-}}"
VERSION="${2:-}"
if [ -z "$CLIENT" ]; then
  echo "usage: tools/build-content.sh <voyage folder of your Voyage Century Online 0.70 install> [0.70|1.21]" >&2
  exit 1
fi
if [ ! -d "$CLIENT/resource" ]; then
  echo "error: '$CLIENT' has no 'resource' folder; point it at the client's 'voyage' folder" >&2
  exit 1
fi
ARGS=(generate --client "$CLIENT" --repo "$ROOT")
[ -n "$VERSION" ] && ARGS+=(--version "$VERSION")
dotnet run --project "$ROOT/tools/OpenVCO.ContentGen" -c Release -- "${ARGS[@]}"
echo "Done. Generated content is in data/game/generated (never commit it; it is git-ignored)."
