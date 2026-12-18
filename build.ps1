param(
    [string]$Target = "",
    [string]$Output = "dist"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$validTargets = @("", "wpf", "avalonia", "windows-x64-avalonia", "macos-arm64-avalonia", "macos-x64-avalonia", "linux-x64-avalonia")
if ($validTargets -notcontains $Target) {
    Write-Host "不支持的目标 '$Target'"
    Write-Host "用法: build.ps1 [-Target <target>] [-Output dist]"
    exit 1
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Write-Host "找不到 dotnet，需要 .NET SDK 8"; exit 1 }
$sdk = & dotnet --version
if ($LASTEXITCODE -ne 0) { Write-Host "找不到 dotnet，需要 .NET SDK 8"; exit 1 }
if (-not $sdk.StartsWith("8.")) { Write-Host "需要 .NET SDK 8，当前 $sdk"; exit 1 }

[xml]$props = Get-Content "Directory.Build.props"
$propertyGroup = @($props.Project.PropertyGroup) | Where-Object { $_.Version } | Select-Object -First 1
if (-not $propertyGroup) { Write-Host "Directory.Build.props 缺少 Version"; exit 1 }
$version = $propertyGroup.Version

New-Item -ItemType Directory -Force -Path $Output | Out-Null
$Output = (Resolve-Path $Output).Path

Write-Host "MoonLauncher $version (windows)"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$script:packages = @()

function Get-Sha256([string]$Path) {
    return (Get-FileHash -Path $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Invoke-Publish([string]$Project, [string]$OutputDir, [string]$Rid) {
    # NU1900 漏洞审计要联网取数据，离线环境会被 TreatWarningsAsErrors 提升成错误
    if ($Rid) {
        # 自包含单文件：原生库打进 exe，首次运行自解压
        & dotnet publish $Project -c Release -o $OutputDir -p:NuGetAudit=false -r $Rid --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
    }
    else {
        & dotnet publish $Project -c Release -o $OutputDir -p:NuGetAudit=false
    }
    if ($LASTEXITCODE -ne 0) { throw "发布失败: $Project" }
}

function Write-Plist([string]$Path) {
    $content = @"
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
"@
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $content, $utf8)
}

# zip 条目需要 Unix 权限位，否则 macOS 解压出的 .app 无法启动
function New-Zip([string]$SourceDir, [string]$Destination, [string]$ArchiveRoot) {
    if (Test-Path $Destination) { Remove-Item $Destination -Force }

    $stream = [System.IO.File]::Open($Destination, [System.IO.FileMode]::Create)
    try {
        $archive = New-Object System.IO.Compression.ZipArchive($stream, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in Get-ChildItem -Path $SourceDir -Recurse -File) {
                $relative = $file.FullName.Substring($SourceDir.Length).TrimStart('\', '/') -replace '\\', '/'
                $entryName = if ($ArchiveRoot) { "$ArchiveRoot/$relative" } else { $relative }

                $entry = $archive.CreateEntry($entryName)
                $entry.LastWriteTime = $file.LastWriteTime

                $executable = $file.Name -eq "MoonLauncher.Avalonia" -or $file.Name -match '\.(dylib|so)$'
                $unixMode = if ($executable) { 0x81ED } else { 0x81A4 }
                $entry.ExternalAttributes = $unixMode -shl 16

                $input = [System.IO.File]::OpenRead($file.FullName)
                try {
                    $outputStream = $entry.Open()
                    try { $input.CopyTo($outputStream) } finally { $outputStream.Dispose() }
                }
                finally { $input.Dispose() }
            }
        }
        finally { $archive.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Build-Wpf {
    $dir = Join-Path $Output "windows-x64-wpf"
    $exe = Join-Path $dir "MoonLauncher.Wpf.exe"
    $package = Join-Path $Output "MoonLauncher-windows-x64-wpf.exe"

    Write-Host "== MoonLauncher-windows-x64-wpf"
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    Invoke-Publish "src/MoonLauncher.Wpf/MoonLauncher.Wpf.csproj" $dir $null

    if (-not (Test-Path $exe)) { throw "未能生成 $exe" }

    Copy-Item $exe $package -Force
    $script:packages += $package
}

function Build-Avalonia([string]$Rid, [string]$Os, [string]$Arch, [string]$Format) {
    $dir = Join-Path $Output "$Os-$Arch-avalonia"
    $name = "MoonLauncher-$Os-$Arch-avalonia"
    $package = $null

    Write-Host "== $name ($Rid)"
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    Invoke-Publish "src/MoonLauncher.Avalonia/MoonLauncher.Avalonia.csproj" $dir $Rid
    Get-ChildItem -Path $dir -Recurse -Filter *.pdb | Remove-Item -Force

    if ($Os -eq "macos") {
        $app = Join-Path $dir "MoonLauncher.app"
        $macosDir = Join-Path $app "Contents/MacOS"
        $resourcesDir = Join-Path $app "Contents/Resources"
        New-Item -ItemType Directory -Force -Path $macosDir, $resourcesDir | Out-Null

        Get-ChildItem -Path $dir -Force | Where-Object { $_.Name -ne "MoonLauncher.app" } | ForEach-Object {
            Move-Item $_.FullName $macosDir
        }
        Write-Plist (Join-Path $app "Contents/Info.plist")

        $package = Join-Path $Output "$name.zip"
        New-Zip $dir $package ""
    }
    elseif ($Format -eq "exe") {
        $package = Join-Path $Output "$name.exe"
        Copy-Item (Join-Path $dir "MoonLauncher.Avalonia.exe") $package -Force
    }
    elseif ($Format -eq "zip") {
        $package = Join-Path $Output "$name.zip"
        New-Zip $dir $package ""
    }
    else {
        $package = Join-Path $Output "$name.tar.gz"
        if (Test-Path $package) { Remove-Item $package -Force }
        # Git Bash 的 GNU tar 会把带盘符的绝对路径当远程主机，压缩包参数改传相对路径
        $tarPackage = $package
        $here = (Get-Location).Path
        if ($tarPackage.StartsWith($here, [StringComparison]::OrdinalIgnoreCase)) {
            $tarPackage = $tarPackage.Substring($here.Length).TrimStart('\', '/')
        }
        # publish 刚结束时有文件锁残留，tar 偶发失败，重试三次
        $tarOk = $false
        foreach ($attempt in 1..3) {
            tar -czf $tarPackage -C $dir .
            if ($LASTEXITCODE -eq 0) { $tarOk = $true; break }
            Start-Sleep -Seconds 2
        }
        if (-not $tarOk) { throw "打包失败: $name" }
    }

    $script:packages += $package
}

function Build-AllAvalonia {
    Build-Avalonia "win-x64" "windows" "x64" "exe"
    Build-Avalonia "osx-arm64" "macos" "arm64" "zip"
    Build-Avalonia "osx-x64" "macos" "x64" "zip"
    Build-Avalonia "linux-x64" "linux" "x64" "targz"
}

switch ($Target) {
    "wpf" { Build-Wpf }
    "avalonia" { Build-AllAvalonia }
    "windows-x64-avalonia" { Build-Avalonia "win-x64" "windows" "x64" "exe" }
    "macos-arm64-avalonia" { Build-Avalonia "osx-arm64" "macos" "arm64" "zip" }
    "macos-x64-avalonia" { Build-Avalonia "osx-x64" "macos" "x64" "zip" }
    "linux-x64-avalonia" { Build-Avalonia "linux-x64" "linux" "x64" "targz" }
    default {
        Build-Wpf
        Build-AllAvalonia
    }
}

Write-Host ""
foreach ($package in $script:packages) {
    Write-Host ("{0}  {1}" -f (Split-Path -Leaf $package), (Get-Sha256 $package))
}
