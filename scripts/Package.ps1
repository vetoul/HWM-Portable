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
$files = @((Join-Path $stage 'Hwm.exe'))
foreach ($item in 'Service.ps1','OpenRGB.ps1','Setup-Linux.ps1','LinuxAction.ps1','VirtualMachine.ps1','Guest.ps1','Import-Linux.ps1','Installers.json') {
    $files += Join-Path $PSScriptRoot $item
}
$files += Join-Path $root 'guest\policy.py'
$files += Join-Path $root 'guest\install.sh'
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
Get-FileHash -LiteralPath $zip -Algorithm SHA256
