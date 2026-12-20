param(
    [string]$Launcher = $env:MOONLAUNCHER_EXE,
    [string]$DataDir = "",
    [switch]$Build
)
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Launcher) {
    $dev = Join-Path $here "../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.exe"
    if (Test-Path $dev) { $Launcher = (Resolve-Path $dev).Path }
}
if (-not $Launcher) { throw "Pass -Launcher <MoonLauncher.exe> or set MOONLAUNCHER_EXE" }
if ($Build -or -not (Test-Path (Join-Path $here "package/SampleWidgetPlugin.dll"))) {
    & (Join-Path $here "build.ps1") -Launcher $Launcher
}
$devDir = Join-Path $here ".dev"
New-Item -ItemType Directory -Force -Path $devDir | Out-Null
$priv = Join-Path $devDir "dev-private.xml"
$pub = Join-Path $devDir "dev-public.xml"
if (-not (Test-Path $priv)) {
    $p = Start-Process -FilePath $Launcher -ArgumentList @("--widget", "keygen", "--output", $priv, "--public-output", $pub) -Wait -PassThru -NoNewWindow
    if ($p.ExitCode -ne 0) { exit $p.ExitCode }
}
$trustArgs = @("--widget", "trust", "--key", $pub, "--key-id", "dev-local")
if ($DataDir) { $trustArgs += @("--data-dir", $DataDir) }
$verifyArgs = @("--widget", "verify", (Join-Path $here "sample-l1-counter.mlp"))
if ($DataDir) { $verifyArgs += @("--data-dir", $DataDir) }
foreach ($cliArgs in @(
    $trustArgs,
    @("--widget", "pack", (Join-Path $here "package"), "--output", (Join-Path $here "sample-l1-counter.mlp"), "--key", $priv, "--key-id", "dev-local"),
    $verifyArgs
)) {
    $p = Start-Process -FilePath $Launcher -ArgumentList $cliArgs -Wait -PassThru -NoNewWindow
    if ($p.ExitCode -ne 0) { exit $p.ExitCode }
}
