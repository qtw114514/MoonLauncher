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
$LAUNCHER --widget keygen --output "$TEMP_DIR/priv.xml" --public-output "$TEMP_DIR/pub.xml"
$LAUNCHER --widget trust --key "$TEMP_DIR/pub.xml" --key-id test-key --data-dir "$TEMP_DIR"
$LAUNCHER --widget pack "$HERE/package" --output "$TEMP_DIR/sample-l1-counter.mlp" --key "$TEMP_DIR/priv.xml" --key-id test-key
$LAUNCHER --widget verify "$TEMP_DIR/sample-l1-counter.mlp" --data-dir "$TEMP_DIR"
$LAUNCHER --widget install "$TEMP_DIR/sample-l1-counter.mlp" --data-dir "$TEMP_DIR"
R1="$($LAUNCHER --widget run sample-l1-counter --widget sample-widget --rpc increment --data-dir "$TEMP_DIR")"
R2="$($LAUNCHER --widget run sample-l1-counter --widget sample-widget --rpc increment --data-dir "$TEMP_DIR")"
[[ "$R1" == *'"count":1'* && "$R2" == *'"count":2'* ]] || { echo "unexpected counter RPC: $R1 / $R2" >&2; exit 1; }
echo "L1 template self-test passed: $R2"
