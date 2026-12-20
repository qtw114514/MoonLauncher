#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
LAUNCHER="${1:-${MOONLAUNCHER_EXE:-}}"
DATA_DIR="${2:-}"
if [[ -z "$LAUNCHER" && -f "$HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll" ]]; then
  LAUNCHER="dotnet $HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll"
fi
if [[ -z "$LAUNCHER" ]]; then
  echo "Usage: ./install.sh <MoonLauncher executable or dll> [data-dir]" >&2
  exit 2
fi
"$HERE/pack.sh" "$LAUNCHER" "$DATA_DIR"
EXTRA=()
if [[ -n "$DATA_DIR" ]]; then EXTRA+=(--data-dir "$DATA_DIR"); fi
$LAUNCHER --widget install "$HERE/sample-l1-counter.mlp" "${EXTRA[@]}"
$LAUNCHER --widget list "${EXTRA[@]}"
