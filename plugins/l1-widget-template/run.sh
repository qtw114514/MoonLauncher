#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
LAUNCHER="${1:-${MOONLAUNCHER_EXE:-}}"
RPC="${2:-increment}"
DATA_DIR="${3:-}"
if [[ -z "$LAUNCHER" && -f "$HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll" ]]; then
  LAUNCHER="dotnet $HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll"
fi
if [[ -z "$LAUNCHER" ]]; then
  echo "Usage: ./run.sh <MoonLauncher executable or dll> [increment|decrement|get|reset] [data-dir]" >&2
  exit 2
fi
EXTRA=()
if [[ -n "$DATA_DIR" ]]; then EXTRA+=(--data-dir "$DATA_DIR"); fi
$LAUNCHER --widget run sample-l1-counter --widget sample-widget --rpc "$RPC" "${EXTRA[@]}"
