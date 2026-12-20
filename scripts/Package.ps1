#requires -Version 5.1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$output = Join-Path $root 'artifacts'
$stage = Join-Path $output 'win-x64'
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
$zip = Join-Path $output "HWM-Portable-$version-win-x64.zip"
$runtime = '10.0.16'

dotnet publish (Join-Path $root 'src\Hwm') -c Release -r win-x64 --self-contained -o $stage `
    -p:RuntimeFrameworkVersion=$runtime -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None
if ($LASTEXITCODE) { throw 'Windows publish failed.' }

if ((Get-Item (Join-Path $stage 'Hwm.exe')).VersionInfo.ProductVersion -ne $version) {
    throw 'The executable version does not match the package.'
}

# Include notices from the exact packages used by publish. The SSH.NET NuGet
# package identifies its license but ships the text only in the source tree.
$assets = Get-Content (Join-Path $root 'src\Hwm\obj\project.assets.json') -Raw | ConvertFrom-Json
$packages = $assets.packageFolders.PSObject.Properties.Name
$notices = Join-Path $stage 'THIRD-PARTY-NOTICES.txt'
$parts = @((Join-Path $root 'docs\SSH.NET-LICENSE.txt'))
foreach ($name in "microsoft.netcore.app.runtime.win-x64/$runtime", "microsoft.windowsdesktop.app.runtime.win-x64/$runtime",
        'BouncyCastle.Cryptography', 'Microsoft.Extensions.DependencyInjection.Abstractions', 'Microsoft.Extensions.Logging.Abstractions',
        'System.Management', 'System.ServiceProcess.ServiceController') {
    if ($name -notlike '*/*') {
        $name = ($assets.libraries.PSObject.Properties | Where-Object Name -like "$name/*").Value.path
    }
    if (!$name) { throw 'Could not identify a published dependency.' }
    $dir = $packages | ForEach-Object { Join-Path $_ $name } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    $licenses = Get-ChildItem -LiteralPath $dir -File | Where-Object Name -Match '^(LICENSE(\.txt|\.md)?|THIRD-PARTY-NOTICES\.TXT)$'
    if (!$licenses) { throw "Missing notices for $name." }
    $parts += $licenses.FullName
}
$text = foreach ($part in $parts) { [IO.File]::ReadAllText($part).Trim() }
[IO.File]::WriteAllText($notices, (($text | Select-Object -Unique) -join "`r`n`r`n"))

# Package only the documented entry points, even when reusing the output folder.
$files = @((Join-Path $stage 'Hwm.exe'))
foreach ($item in 'Service.ps1','OpenRGB.ps1','Setup-Linux.ps1','LinuxAction.ps1','VirtualMachine.ps1','Guest.ps1','Import-Linux.ps1','Installers.json') {
    $files += Join-Path $PSScriptRoot $item
}
$files += Join-Path $root 'guest\policy.py'
$files += Join-Path $root 'guest\install.sh'
$files += Join-Path $root 'docs\START.txt'
$files += $notices
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
$digest = Get-FileHash -LiteralPath $zip -Algorithm SHA256
"$($digest.Hash.ToLowerInvariant())  $(Split-Path $zip -Leaf)" |
    Set-Content -LiteralPath "$zip.sha256" -Encoding ASCII
$digest
