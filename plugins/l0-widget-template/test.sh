#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
LAUNCHER="${1:-${MOONLAUNCHER_EXE:-}}"
if [[ -z "$LAUNCHER" && -f "$HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll" ]]; then
  LAUNCHER="dotnet $HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll"
fi
if [[ -z "$LAUNCHER" ]]; then
  echo "Usage: ./test.sh <MoonLauncher executable or dll>" >&2
  exit 2
fi
TEMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TEMP_DIR"' EXIT
$LAUNCHER --widget pack "$HERE/package" --output "$TEMP_DIR/sample-l0-card.mlp"
$LAUNCHER --widget verify "$TEMP_DIR/sample-l0-card.mlp"
$LAUNCHER --widget install "$TEMP_DIR/sample-l0-card.mlp" --data-dir "$TEMP_DIR"
LIST="$($LAUNCHER --widget list --data-dir "$TEMP_DIR")"
[[ "$LIST" == *"sample-l0-card/welcome-card"* ]] || { echo "unexpected list: $LIST" >&2; exit 1; }
echo "L0 template self-test passed: $LIST"
