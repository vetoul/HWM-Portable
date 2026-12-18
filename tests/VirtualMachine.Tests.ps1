#requires -Version 5.1
# Run without administrator rights. The tests never invoke the Hyper-V module.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot\..\scripts\VirtualMachine.ps1"

function Assert-True([bool]$Condition, [string]$Label) {
    if (!$Condition) { throw $Label }
}

function Assert-Fails([scriptblock]$Action, [string]$Pattern) {
    try { & $Action } catch {
        if ($_.Exception.Message -like $Pattern) { return }
        throw
    }
    throw "Expected failure matching $Pattern"
}

foreach ($total in 8, 12, 16, 24, 32, 64, 128) {
    $plan = Get-MemoryPlan ($total * 1GB) 4GB
    Assert-True ($plan.TargetGiB -lt $plan.MaximumGiB) 'The guest needs room outside the service target.'
    Assert-True ($plan.MaximumGiB -le $plan.LargestGiB -and $plan.LargestGiB -le $total - 4) 'Windows reserve'
    Assert-True ($plan.StartupGiB -le $plan.MaximumGiB) 'Startup memory'
}
Assert-Fails { Get-MemoryPlan 4GB 1GB } '*installed RAM*'

$testRoot = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot | Out-Null
$marker = Join-Path $testRoot 'keep.txt'
$media = Join-Path $testRoot 'sample.iso'
try {
    Set-Content -LiteralPath $marker -Value 'preserve'
    Set-Content -LiteralPath $media -Value 'fixture'
    $entry = @{ Bytes = (Get-Item $media).Length; Sha256 = (Get-FileHash $media).Hash }
    Assert-True ((Confirm-Installer $media $entry) -eq $media) 'Matching installer'
    Set-Content -LiteralPath $media -Value 'altered'
    Assert-Fails { Confirm-Installer $media $entry } '*does not match*'
    Assert-Fails { Test-VmDestination $testRoot ([long]::MaxValue) } '*Insufficient*'
    Assert-True ((Test-VmDestination $testRoot 1) -eq $testRoot) 'Populated destination'

    function Get-VM { param($Id) $script:fakeVm }
    function Get-SetupFolder { $script:testRoot }
    function Get-VMHardDiskDrive { param($VM) [pscustomobject]@{ Path = 'system.vhdx' } }
    function Get-VMDvdDrive { param($VM) [pscustomobject]@{ Path = $script:dvd } }
    function Set-VMDvdDrive { param($VMDvdDrive, $Path) $script:dvd = $Path }
    function Set-VMFirmware { param($VM, $FirstBootDevice) $script:boot = $FirstBootDevice.Path }
    function Start-VM { param($VM) $VM.State = 'Running' }

    $fakeVm = [pscustomobject]@{ Id = [guid]::NewGuid(); State = 'Off' }
    $dvd = 'other.iso'
    Assert-Fails { Complete-LinuxInstall $fakeVm } '*pending*'
    Save-PendingInstall $fakeVm 2 'system.vhdx' $media
    Assert-Fails { Complete-LinuxInstall $fakeVm } '*changed*'
    $dvd = $media
    Complete-LinuxInstall $fakeVm
    Assert-True (!$dvd -and $boot -eq 'system.vhdx' -and $fakeVm.State -eq 'Running') 'Disk boot'
    Assert-Fails { Complete-LinuxInstall $fakeVm } '*Shut down*'
    Assert-True ((Get-Content $marker) -eq 'preserve') 'Neighboring file changed'
    'VM setup tests passed.'
} finally {
    foreach ($file in $marker, $media) { if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file } }
    if (Test-Path variable:fakeVm) {
        $record = Join-Path $testRoot "$($fakeVm.Id).json"
        if (Test-Path -LiteralPath $record) { Remove-Item -LiteralPath $record }
    }
    [IO.Directory]::Delete($testRoot)
}
