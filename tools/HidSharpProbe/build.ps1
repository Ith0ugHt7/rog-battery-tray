$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$hidSharp = Join-Path $PSScriptRoot '..\..\libs\HidSharp\lib\net35\HidSharp.dll'
$output = Join-Path $PSScriptRoot 'HidSharpProbe.exe'

& $compiler `
    /nologo `
    /target:exe `
    /platform:x64 `
    /out:$output `
    /r:"$hidSharp" `
    (Join-Path $PSScriptRoot 'HidSharpProbe.cs')

if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE"
}

Copy-Item $hidSharp (Join-Path $PSScriptRoot 'HidSharp.dll') -Force
Write-Host "Built $output"
