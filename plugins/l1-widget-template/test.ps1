param([string]$Launcher = $env:MOONLAUNCHER_EXE)
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Launcher) {
    $dev = Join-Path $here "../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.exe"
    if (Test-Path $dev) { $Launcher = (Resolve-Path $dev).Path }
}
if (-not $Launcher) { throw "Pass -Launcher <MoonLauncher.exe> or set MOONLAUNCHER_EXE" }
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("mlp-l1-test-" + [Guid]::NewGuid().ToString("N"))
$pkg = Join-Path $temp "sample-l1-counter.mlp"
$outFile = Join-Path $temp "rpc.txt"
New-Item -ItemType Directory -Force -Path $temp | Out-Null
try {
    foreach ($cliArgs in @(
        @("--widget", "keygen", "--output", (Join-Path $temp "priv.xml"), "--public-output", (Join-Path $temp "pub.xml")),
        @("--widget", "trust", "--key", (Join-Path $temp "pub.xml"), "--key-id", "test-key", "--data-dir", $temp),
        @("--widget", "pack", (Join-Path $here "package"), "--output", $pkg, "--key", (Join-Path $temp "priv.xml"), "--key-id", "test-key"),
        @("--widget", "verify", $pkg, "--data-dir", $temp),
        @("--widget", "install", $pkg, "--data-dir", $temp)
    )) {
        $p = Start-Process -FilePath $Launcher -ArgumentList $cliArgs -Wait -PassThru -NoNewWindow
        if ($p.ExitCode -ne 0) { throw "command failed ($($p.ExitCode)): $($cliArgs -join ' ')" }
    }
    foreach ($expected in @('{"count":1}', '{"count":2}')) {
        $p = Start-Process -FilePath $Launcher -ArgumentList @("--widget", "run", "sample-l1-counter", "--widget", "sample-widget", "--rpc", "increment", "--data-dir", $temp) -Wait -PassThru -NoNewWindow -RedirectStandardOutput $outFile
        $result = (Get-Content $outFile -Raw).Trim()
        if ($p.ExitCode -ne 0 -or $result -ne $expected) { throw "unexpected counter RPC: $result (exit $($p.ExitCode))" }
    }
    Write-Host "L1 template self-test passed: $result"
}
finally {
    if (Test-Path $temp) { Remove-Item $temp -Recurse -Force }
}
