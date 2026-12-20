#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
LAUNCHER="${1:-${MOONLAUNCHER_EXE:-}}"
if [[ ! -f "$HERE/src/lib/MoonLauncher.Abstractions.dll" && ! -f "$HERE/../../src/MoonLauncher.Abstractions/MoonLauncher.Abstractions.csproj" ]]; then
  if [[ -z "$LAUNCHER" ]]; then
    echo "Usage: ./build.sh <MoonLauncher executable> (needed once to export MoonLauncher.Abstractions.dll)" >&2
    exit 2
  fi
  $LAUNCHER --widget export-contract --output "$HERE/src/lib"
fi
dotnet build "$HERE/src/SampleWidgetPlugin.csproj" -c Release --nologo -v minimal
cp "$HERE/src/bin/Release/netstandard2.0/SampleWidgetPlugin.dll" "$HERE/package/SampleWidgetPlugin.dll"
echo "Built package/SampleWidgetPlugin.dll"
