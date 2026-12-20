param(
    [string]$Launcher = $env:MOONLAUNCHER_EXE,
    [string]$Package = "sample-l0-card.mlp",
    [string]$DataDir = ""
)
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Launcher) {
    $dev = Join-Path $here "../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.exe"
    if (Test-Path $dev) { $Launcher = (Resolve-Path $dev).Path }
}
if (-not $Launcher) { throw "Pass -Launcher <MoonLauncher.exe> or set MOONLAUNCHER_EXE" }
$extra = @()
if ($DataDir) { $extra += @("--data-dir", $DataDir) }
foreach ($cliArgs in @(
    @("--widget", "install", (Join-Path $here $Package)) + $extra,
    @("--widget", "list") + $extra
)) {
    $p = Start-Process -FilePath $Launcher -ArgumentList $cliArgs -Wait -PassThru -NoNewWindow
    if ($p.ExitCode -ne 0) { exit $p.ExitCode }
}
