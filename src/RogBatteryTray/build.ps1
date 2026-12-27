$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dist = Join-Path $PSScriptRoot 'dist'
$output = Join-Path $dist 'RogBatteryTray.exe'
$sources = Get-ChildItem $PSScriptRoot -Filter '*.cs' | Select-Object -ExpandProperty FullName

$workspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$resolvedDist = [IO.Path]::GetFullPath($dist)
if (-not $resolvedDist.StartsWith($workspace, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to clean outside the workspace: $resolvedDist"
}

if (Test-Path $resolvedDist) {
    Remove-Item -LiteralPath $resolvedDist -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null

& $compiler `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    /win32manifest:"$PSScriptRoot\app.manifest" `
    /r:System.Windows.Forms.dll `
    /r:System.Drawing.dll `
    /out:$output `
    $sources

if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Built $output"
