$ErrorActionPreference = 'Stop'

$source = Join-Path $PSScriptRoot 'RogBatteryProbe.cs'
$output = Join-Path $PSScriptRoot 'RogBatteryProbe.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

& $compiler /nologo /target:exe /platform:x64 /optimize+ /out:$output $source

if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Built $output"
