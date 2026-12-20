param(
    [string]$Launcher = $env:MOONLAUNCHER_EXE,
    [string]$DataDir = ""
)
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
& (Join-Path $here "pack.ps1") -Launcher $Launcher -DataDir $DataDir
$extra = @()
if ($DataDir) { $extra += @("--data-dir", $DataDir) }
foreach ($cliArgs in @(
    @("--widget", "install", (Join-Path $here "sample-l1-counter.mlp")) + $extra,
    @("--widget", "list") + $extra
)) {
    $p = Start-Process -FilePath $Launcher -ArgumentList $cliArgs -Wait -PassThru -NoNewWindow
    if ($p.ExitCode -ne 0) { exit $p.ExitCode }
}
