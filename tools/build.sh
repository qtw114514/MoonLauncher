#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"

usage() {
  cat >&2 <<'EOF'
用法: tools/build.sh [target] [output]

  target                留空                构建当前宿主可产出的全部产物
                        wpf                 仅 Windows x64 WPF
                        avalonia            仅 Avalonia 全平台
                        windows-x64-avalonia
                        macos-arm64-avalonia
                        macos-x64-avalonia
                        linux-x64-avalonia
  output                输出目录，默认 dist
EOF
}

target="${1:-}"
output="${2:-dist}"

case "$target" in
  "" | wpf | avalonia | windows-x64-avalonia | macos-arm64-avalonia | macos-x64-avalonia | linux-x64-avalonia) ;;
  *)
    echo "不支持的目标 '$target'" >&2
    usage
    exit 1
    ;;
esac

if ! command -v dotnet >/dev/null 2>&1; then
  echo "找不到 dotnet，需要 .NET SDK 8" >&2
  exit 1
fi

sdk="$(dotnet --version)"
case "$sdk" in
  8.*) ;;
  *)
    echo "需要 .NET SDK 8，当前 $sdk" >&2
    exit 1
    ;;
esac

version="$(sed -n 's:.*<Version>\([^<]*\)</Version>.*:\1:p' Directory.Build.props | head -n 1)"
if [ -z "$version" ]; then
  echo "Directory.Build.props 缺少 Version" >&2
  exit 1
fi

case "$(uname -s)" in
  Darwin) host=macos ;;
  Linux) host=linux ;;
  MINGW* | MSYS* | CYGWIN*) host=windows ;;
  *)
    echo "未知宿主 $(uname -s)" >&2
    exit 1
    ;;
esac

mkdir -p "$output"
output="$(cd "$output" && pwd)"

echo "MoonLauncher $version ($host)"

hash_of() {
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$1" | awk '{print $1}'
  else
    shasum -a 256 "$1" | awk '{print $1}'
  fi
}

packages=()

write_plist() {
  local path="$1"
  cat >"$path" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key><string>en</string>
  <key>CFBundleExecutable</key><string>MoonLauncher.Avalonia</string>
  <key>CFBundleIdentifier</key><string>com.moonlauncher.avalonia</string>
  <key>CFBundleName</key><string>MoonLauncher</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>CFBundleVersion</key><string>$version</string>
  <key>LSMinimumSystemVersion</key><string>10.15</string>
</dict>
</plist>
PLIST
}

build_wpf() {
  local dir="$output/windows-x64-wpf"
  local exe="$dir/MoonLauncher.Wpf.exe"
  local package="$output/MoonLauncher-windows-x64-wpf.exe"

  echo "== MoonLauncher-windows-x64-wpf"
  rm -rf "$dir"
  # NU1900 漏洞审计要联网取数据，离线环境会被 TreatWarningsAsErrors 提升成错误
  dotnet publish src/MoonLauncher.Wpf/MoonLauncher.Wpf.csproj -c Release -p:NuGetAudit=false -o "$dir"

  if [ ! -f "$exe" ]; then
    echo "未能生成 $exe" >&2
    exit 1
  fi

  cp "$exe" "$package"
  packages+=("$package")
}

build_avalonia() {
  local rid="$1" os="$2" arch="$3" format="$4"
  local dir="$output/$os-$arch-avalonia"
  local name="MoonLauncher-$os-$arch-avalonia"
  local package

  echo "== $name ($rid)"
  rm -rf "$dir"
  # 自包含单文件：原生库打进二进制，首次运行自解压
  # NU1900 漏洞审计要联网取数据，离线环境会被 TreatWarningsAsErrors 提升成错误
  dotnet publish src/MoonLauncher.Avalonia/MoonLauncher.Avalonia.csproj \
    -c Release -r "$rid" --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:NuGetAudit=false -o "$dir"

  find "$dir" -name '*.pdb' -delete

  if [ "$os" = macos ]; then
    local app="$dir/MoonLauncher.app"
    mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
    find "$dir" -maxdepth 1 -mindepth 1 ! -name 'MoonLauncher.app' -exec mv {} "$app/Contents/MacOS/" \;
    write_plist "$app/Contents/Info.plist"
    package="$output/$name.zip"
    rm -f "$package"
    # ditto 保留资源叉与权限位，zip 会丢
    if command -v ditto >/dev/null 2>&1; then
      ditto -c -k --sequesterRsrc --keepParent "$app" "$package"
    else
      (cd "$dir" && zip -qry "$package" MoonLauncher.app)
    fi
  elif [ "$format" = exe ]; then
    package="$output/$name.exe"
    cp "$dir/MoonLauncher.Avalonia.exe" "$package"
  elif [ "$format" = zip ]; then
    package="$output/$name.zip"
    rm -f "$package"
    (cd "$dir" && zip -qr "$package" .)
  else
    package="$output/$name.tar.gz"
    rm -f "$package"
    tar -czf "$package" -C "$dir" .
  fi

  packages+=("$package")
}

build_all_avalonia() {
  build_avalonia win-x64 windows x64 exe
  build_avalonia osx-arm64 macos arm64 zip
  build_avalonia osx-x64 macos x64 zip
  build_avalonia linux-x64 linux x64 targz
}

case "$target" in
  wpf) build_wpf ;;
  avalonia) build_all_avalonia ;;
  windows-x64-avalonia) build_avalonia win-x64 windows x64 exe ;;
  macos-arm64-avalonia) build_avalonia osx-arm64 macos arm64 zip ;;
  macos-x64-avalonia) build_avalonia osx-x64 macos x64 zip ;;
  linux-x64-avalonia) build_avalonia linux-x64 linux x64 targz ;;
  *)
    if [ "$host" = windows ]; then
      build_wpf
    fi
    build_all_avalonia
    ;;
esac

echo
for package in "${packages[@]}"; do
  printf '%s  %s\n' "$(basename "$package")" "$(hash_of "$package")"
done
