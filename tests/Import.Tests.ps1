#requires -Version 5.1
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot\..\scripts\VirtualMachine.ps1"
. "$PSScriptRoot\..\scripts\Import-Linux.ps1"

function Get-SetupFolder { $script:testRoot }
function Get-VM { if ($script:registered) { $script:registered } }
function Compare-VM {
    param($Path,[switch]$Copy,[switch]$GenerateNewId,$VirtualMachinePath,$SmartPagingFilePath,
          $SnapshotFilePath,$VhdSourcePath,$VhdDestinationPath)
    if (!$Copy -or !$GenerateNewId -or $VirtualMachinePath -ne $VhdDestinationPath -or
        $SmartPagingFilePath -ne $VirtualMachinePath -or $SnapshotFilePath -ne $VirtualMachinePath) {
        throw 'Expected an isolated copy'
    }
    [pscustomobject]@{ Incompatibilities = @(); Folder = $VirtualMachinePath }
}
function Import-VM {
    param($CompatibilityReport)
    $script:copies++
    if ($script:copies -eq 1) {
        $script:partial = Join-Path $CompatibilityReport.Folder 'partial.vhdx'
        Set-Content -LiteralPath $script:partial -Value 'unchanged'
        throw 'Interrupted'
    }
    $script:localDisk = Join-Path $CompatibilityReport.Folder 'copy.vhdx'
    Set-Content -LiteralPath $script:localDisk -Value 'copy'
    $script:attachment = $script:localDisk
    $script:registered = [pscustomobject]@{ Path = $CompatibilityReport.Folder; Id = [guid]::NewGuid(); State = 'Off' }
    if ($script:copies -eq 2) { throw 'Interrupted after registration' }
    $script:registered
}
function Get-VMHardDiskDrive { param($VM) [pscustomobject]@{ Path = $script:attachment } }
function Get-VHD {
    param($Path)
    if ($Path -ne $script:localDisk) { throw 'A disk outside the copy was opened' }
    [pscustomobject]@{ ParentPath = $script:parentDisk }
}
function Set-VM { param($VM,$AutomaticStartAction) if ($VM.Id -eq $script:original) { throw 'Source edited' } }
function Get-VMNetworkAdapter {}

$testRoot = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
$export = Join-Path $testRoot 'export'
$destination = Join-Path $testRoot 'destination'
$config = Join-Path $export 'Virtual Machines'
$disks = Join-Path $export 'Virtual Hard Disks'
$original = [guid]::NewGuid()
$copies = 0
$registered = $null
$partial = $null
$localDisk = $null
$parentDisk = $null
$marker = Join-Path $destination 'neighbor'
$vmcx = Join-Path $config "$original.vmcx"
$vhd = Join-Path $disks 'disk.vhdx'
try {
    foreach ($path in $testRoot,$export,$destination,$config,$disks) { [IO.Directory]::CreateDirectory($path) | Out-Null }
    foreach ($path in $marker,$vmcx,$vhd) { Set-Content -LiteralPath $path -Value 'unchanged' }

    try { Copy-LinuxExport $export $export; throw 'Nested copy allowed' }
    catch { if ($_.Exception.Message -notlike '*outside*') { throw } }
    try { Copy-LinuxExport $export $destination -ExpectedId $original; throw 'Created a new VM on connect' }
    catch { if ($_.Exception.Message -notlike '*previous copy*') { throw } }
    try { Copy-LinuxExport $export $destination; throw 'Expected interruption' }
    catch { if ($_.Exception.Message -ne 'Interrupted') { throw } }
    try { Copy-LinuxExport $export $destination; throw 'Expected interruption after registration' }
    catch { if ($_.Exception.Message -ne 'Interrupted after registration') { throw } }
    $result = Copy-LinuxExport $export $destination
    $attachment = $vhd
    try { Copy-LinuxExport $export $destination; throw 'Accepted a disk from the export' }
    catch { if ($_.Exception.Message -notlike '*outside its folder*') { throw } }
    $attachment = $localDisk
    $parentDisk = $vhd
    try { Copy-LinuxExport $export $destination; throw 'Accepted a parent in the export' }
    catch { if ($_.Exception.Message -notlike '*outside its folder*') { throw } }
    $parentDisk = $localDisk
    try { Copy-LinuxExport $export $destination; throw 'Accepted a circular chain' }
    catch { if ($_.Exception.Message -notlike '*invalid virtual disk chain*') { throw } }
    $parentDisk = $null
    $result.State = 'Running'
    try { Copy-LinuxExport $export $destination -ExpectedId $original; throw 'Accepted a different copy' }
    catch { if ($_.Exception.Message -notlike '*previous copy*') { throw } }
    $retry = Copy-LinuxExport $export $destination -ExpectedId $result.Id
    if ($copies -ne 2 -or $result.Id -eq $original -or $result.Id -ne $retry.Id) { throw 'Incorrect identity or retry' }
    foreach ($path in $marker,$vmcx,$vhd,$partial) {
        if ((Get-Content -LiteralPath $path) -ne 'unchanged') { throw 'Fixture modified' }
    }
    'Export copy and retry tests passed.'
} finally {
    $record = Join-Path $testRoot "import-$original.json"
    if ($localDisk) { Remove-Item -LiteralPath $localDisk }
    if ($partial) { Remove-Item -LiteralPath $partial }
    foreach ($path in $vmcx,$vhd,$marker,$record,"$record.lock","$record.tmp") {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    foreach ($folder in (Get-ChildItem -LiteralPath $destination -Directory -Filter 'HWM-copy-*')) {
        [IO.Directory]::Delete($folder.FullName)
    }
    foreach ($path in $config,$disks,$destination,$export,$testRoot) { [IO.Directory]::Delete($path) }
}
