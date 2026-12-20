#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
LAUNCHER="${1:-${MOONLAUNCHER_EXE:-}}"
DATA_DIR="${2:-}"
if [[ -z "$LAUNCHER" && -f "$HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll" ]]; then
  LAUNCHER="dotnet $HERE/../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.dll"
fi
if [[ -z "$LAUNCHER" ]]; then
  echo "Usage: ./pack.sh <MoonLauncher executable or dll> [data-dir]" >&2
  exit 2
fi
if [[ "${BUILD:-0}" == "1" || ! -f "$HERE/package/SampleWidgetPlugin.dll" ]]; then
  "$HERE/build.sh" "$LAUNCHER"
fi
DEV_DIR="$HERE/.dev"
mkdir -p "$DEV_DIR"
if [[ ! -f "$DEV_DIR/dev-private.xml" ]]; then
  $LAUNCHER --widget keygen --output "$DEV_DIR/dev-private.xml" --public-output "$DEV_DIR/dev-public.xml"
fi
TRUST_ARGS=(--widget trust --key "$DEV_DIR/dev-public.xml" --key-id dev-local)
if [[ -n "$DATA_DIR" ]]; then TRUST_ARGS+=(--data-dir "$DATA_DIR"); fi
$LAUNCHER "${TRUST_ARGS[@]}"
$LAUNCHER --widget pack "$HERE/package" --output "$HERE/sample-l1-counter.mlp" --key "$DEV_DIR/dev-private.xml" --key-id dev-local
VERIFY_ARGS=(--widget verify "$HERE/sample-l1-counter.mlp")
if [[ -n "$DATA_DIR" ]]; then VERIFY_ARGS+=(--data-dir "$DATA_DIR"); fi
$LAUNCHER "${VERIFY_ARGS[@]}"
