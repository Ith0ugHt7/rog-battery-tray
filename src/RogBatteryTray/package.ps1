$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$outputRoot = Join-Path $root '..\..\outputs\RogBatteryTray'
$zipPath = Join-Path $root '..\..\outputs\RogBatteryTray.zip'

& (Join-Path $root 'build.ps1')

$workspace = [IO.Path]::GetFullPath((Join-Path $root '..\..'))
$resolvedOutput = [IO.Path]::GetFullPath($outputRoot)
if (-not $resolvedOutput.StartsWith($workspace, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to clean outside the workspace: $resolvedOutput"
}

New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
Get-ChildItem $outputRoot -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
Copy-Item (Join-Path $dist '*') $outputRoot -Recurse -Force
Copy-Item (Join-Path $root 'README.md') $outputRoot -Force

Remove-Item $zipPath -ErrorAction SilentlyContinue
Compress-Archive -Path (Join-Path $outputRoot '*') -DestinationPath $zipPath -CompressionLevel Optimal

Write-Host "Packaged $zipPath"
