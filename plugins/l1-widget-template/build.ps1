param([string]$Launcher = $env:MOONLAUNCHER_EXE)
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $here "src/SampleWidgetPlugin.csproj"
$contract = Join-Path $here "src/lib/MoonLauncher.Abstractions.dll"
if (-not (Test-Path $contract)) {
    $repoContract = Join-Path $here "../../src/MoonLauncher.Abstractions/MoonLauncher.Abstractions.csproj"
    if (-not (Test-Path $repoContract)) {
        if (-not $Launcher) {
            $dev = Join-Path $here "../../src/MoonLauncher.Avalonia/bin/Debug/net8.0/MoonLauncher.Avalonia.exe"
            if (Test-Path $dev) { $Launcher = (Resolve-Path $dev).Path }
        }
        if (-not $Launcher) { throw "Pass -Launcher <MoonLauncher.exe> to export MoonLauncher.Abstractions.dll" }
        & $Launcher --widget export-contract --output (Join-Path $here "src/lib")
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}
& dotnet build $project -c Release --nologo -v minimal
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item (Join-Path $here "src/bin/Release/netstandard2.0/SampleWidgetPlugin.dll") (Join-Path $here "package/SampleWidgetPlugin.dll") -Force
Write-Host "Built package/SampleWidgetPlugin.dll"
