$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $PSScriptRoot 'AppBatteryTest.exe'
$sourceRoot = Join-Path $PSScriptRoot '..\..\src\RogBatteryTray'

& $compiler `
    /nologo `
    /target:exe `
    /platform:x64 `
    /out:$output `
    (Join-Path $PSScriptRoot 'AppBatteryTest.cs') `
    (Join-Path $sourceRoot 'HidNative.cs') `
    (Join-Path $sourceRoot 'BatteryService.cs')

if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Built $output"
