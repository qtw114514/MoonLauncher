param(
    [string]$Launcher = $env:MOONLAUNCHER_EXE,
    [string]$Rpc = "increment",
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
$p = Start-Process -FilePath $Launcher -ArgumentList (@("--widget", "run", "sample-l1-counter", "--widget", "sample-widget", "--rpc", $Rpc) + $extra) -Wait -PassThru -NoNewWindow
exit $p.ExitCode
