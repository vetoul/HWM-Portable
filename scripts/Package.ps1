#requires -Version 5.1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$output = Join-Path $root 'artifacts'
$stage = Join-Path $output 'win-x64'
$zip = Join-Path $output 'Hwm-Portable-win-x64.zip'

dotnet publish (Join-Path $root 'src\Hwm') -c Release -r win-x64 --self-contained -o $stage `
    -p:RuntimeFrameworkVersion=10.0.16 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None
if ($LASTEXITCODE) { throw 'Windows publish failed.' }

# Package only the documented entry points, even when reusing the output folder.
$files = @((Join-Path $stage 'Hwm.exe'), (Join-Path $PSScriptRoot 'Service.ps1'))
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
Get-FileHash -LiteralPath $zip -Algorithm SHA256
