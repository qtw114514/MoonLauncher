param([string]$Launcher = $env:MOONLAUNCHER_EXE)
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Launcher) {
    $dev = Join-Path $here "../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.exe"
    if (Test-Path $dev) { $Launcher = (Resolve-Path $dev).Path }
}
if (-not $Launcher) { throw "Pass -Launcher <MoonLauncher.exe> or set MOONLAUNCHER_EXE" }
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("mlp-l0-test-" + [Guid]::NewGuid().ToString("N"))
$pkg = Join-Path $temp "sample-l0-card.mlp"
$outFile = Join-Path $temp "list.txt"
try {
    foreach ($cliArgs in @(
        @("--widget", "pack", (Join-Path $here "package"), "--output", $pkg),
        @("--widget", "verify", $pkg),
        @("--widget", "install", $pkg, "--data-dir", $temp)
    )) {
        $p = Start-Process -FilePath $Launcher -ArgumentList $cliArgs -Wait -PassThru -NoNewWindow
        if ($p.ExitCode -ne 0) { throw "command failed ($($p.ExitCode)): $($cliArgs -join ' ')" }
    }
    $p = Start-Process -FilePath $Launcher -ArgumentList @("--widget", "list", "--data-dir", $temp) -Wait -PassThru -NoNewWindow -RedirectStandardOutput $outFile
    $list = Get-Content $outFile -Raw
    if ($p.ExitCode -ne 0 -or $list -notmatch "sample-l0-card/welcome-card") { throw "list verification failed: $list" }
    Write-Host "L0 template self-test passed: $($list.Trim())"
}
finally {
    if (Test-Path $temp) { Remove-Item $temp -Recurse -Force }
}
