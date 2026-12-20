#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
LAUNCHER="${1:-${MOONLAUNCHER_EXE:-}}"
OUTPUT="${2:-sample-l0-card.mlp}"
if [[ -z "$LAUNCHER" && -f "$HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll" ]]; then
  LAUNCHER="dotnet $HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll"
fi
if [[ -z "$LAUNCHER" ]]; then
  echo "Usage: ./pack.sh <MoonLauncher executable or dll> [output.mlp]" >&2
  exit 2
fi
$LAUNCHER --widget pack "$HERE/package" --output "$HERE/$OUTPUT"
$LAUNCHER --widget verify "$HERE/$OUTPUT"
