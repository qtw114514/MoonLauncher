param(
    [string]$Launcher = $env:MOONLAUNCHER_EXE,
    [string]$Output = "sample-l0-card.mlp"
)
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Launcher) {
    $dev = Join-Path $here "../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.exe"
    if (Test-Path $dev) { $Launcher = (Resolve-Path $dev).Path }
}
if (-not $Launcher) { throw "Pass -Launcher <MoonLauncher.exe> or set MOONLAUNCHER_EXE" }
foreach ($cliArgs in @(
    @("--widget", "pack", (Join-Path $here "package"), "--output", (Join-Path $here $Output)),
    @("--widget", "verify", (Join-Path $here $Output))
)) {
    $p = Start-Process -FilePath $Launcher -ArgumentList $cliArgs -Wait -PassThru -NoNewWindow
    if ($p.ExitCode -ne 0) { exit $p.ExitCode }
}
