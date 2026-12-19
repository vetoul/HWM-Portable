#requires -Version 5.1
# Run without administrator rights. The tests never invoke the Hyper-V module.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot\..\scripts\VirtualMachine.ps1"
. "$PSScriptRoot\..\scripts\Guest.ps1"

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

$catalog = Get-Content -LiteralPath "$PSScriptRoot\..\scripts\Installers.json" -Raw | ConvertFrom-Json
Assert-True (($catalog.Id -join ',') -eq 'ubuntu,debian,fedora') 'Installer selection order'
foreach ($item in $catalog) {
    Assert-True ($item.Url -match '^https://.+\.iso$' -and $item.Sha256 -match '^[a-f0-9]{64}$' -and $item.Bytes -gt 0) 'Media pin'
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
    $options = Get-BootstrapOptions 2022 $marker
    Assert-True ($options -contains 'Port=2022' -and $options -contains $marker) 'Administrator SSH settings'
    Assert-True ($options -contains 'StrictHostKeyChecking=yes' -and $options -contains 'IdentitiesOnly=yes') 'Pinned setup login'
    Assert-True ((Get-BootstrapOptions 22 '') -notcontains '-i') 'Default authentication'
    Assert-Fails { Get-BootstrapOptions 22 $testRoot } '*identity file*'
    Assert-Fails { Get-BootstrapOptions 65536 '' } '*Port*'
    Set-Content -LiteralPath $media -Value 'fixture'
    $entry = @{ Bytes = (Get-Item $media).Length; Sha256 = (Get-FileHash $media).Hash }
    Assert-True ((Confirm-Installer $media $entry) -eq $media) 'Matching installer'
    Set-Content -LiteralPath $media -Value 'altered'
    Assert-True ((Confirm-Installer $media $null) -eq $media) 'Custom installer'
    Assert-Fails { Confirm-Installer $marker $null } '*installer ISO*'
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

    $fakeVm = [pscustomobject]@{
        Id = [guid]::NewGuid(); Name = 'Guest'; State = 'Off'; AutomaticStartAction = 'Nothing'
        DynamicMemoryEnabled = $false; MemoryStartup = 2GB; MemoryAssigned = 0; ProcessorCount = 2
    }
    $summary = Get-LinuxVmSummary $fakeVm $testRoot $testRoot
    $json = $summary | ConvertTo-Json -Compress
    Assert-True (!$summary.Managed -and $json -match '"Target":null[,}]') 'Unmanaged VM has a nullable target in desktop inventory'
    $dvd = 'other.iso'
    Assert-Fails { Complete-LinuxInstall $fakeVm } '*pending*'
    Save-PendingInstall $fakeVm 2 'system.vhdx' $media
    Assert-Fails { Complete-LinuxInstall $fakeVm } '*changed*'
    $dvd = $media
    Complete-LinuxInstall $fakeVm
    Assert-True (!$dvd -and $boot -eq 'system.vhdx' -and $fakeVm.State -eq 'Running') 'Disk boot'
    Assert-Fails { Complete-LinuxInstall $fakeVm } '*Shut down*'
    Assert-True ((Confirm-DiskBoot $fakeVm) -eq 2) 'Read target from the pending installation'
    $dvd = $media
    Assert-Fails { Confirm-DiskBoot $fakeVm } '*installer media*'

    function Get-VM { param($Id) }
    function New-VM { param($Name,$Generation,$Path,$MemoryStartupBytes,$SwitchName) $script:fakeVm }
    function Get-VMSwitch { param($Name) }
    function Set-VM {}
    function New-VHD {}
    function Add-VMHardDiskDrive {}
    function Set-VMMemory { param($MaximumBytes) $script:ceiling = $MaximumBytes }
    function Set-VMProcessor {}
    function Add-VMDvdDrive { param($VM,$Path) [pscustomobject]@{ Path = $Path } }
    function Test-VmDestination { param($Folder,$RequiredBytes) $Folder }
    $fakeVm.State = 'Off'
    $entry = @{ Bytes = (Get-Item $media).Length; Sha256 = (Get-FileHash $media).Hash }
    $created = New-LinuxVm 'fixture' $testRoot $media $entry 'switch' 6 2 3 24
    Assert-True ($created.State -eq 'Running' -and $ceiling -eq 6GB -and $boot -eq $media) 'Installer boot'
    Assert-True ((Get-PendingInstall $created).TargetGiB -eq 3) 'Changed target'

    $summary = Get-LinuxVmSummary $created $testRoot $testRoot
    Assert-True (!$summary.Managed -and $summary.Target -eq 3) 'Pending VM shows its selected target'

    function Get-VMNetworkAdapter { [pscustomobject]@{ IPAddresses = @([ipaddress]::Loopback.ToString()) } }
    Confirm-GuestAddress $created ([ipaddress]::Loopback)
    Assert-Fails { Confirm-GuestAddress $created ([ipaddress]::Any) } '*does not match*'

    $verified = Join-Path $testRoot ([guid]::NewGuid().ToString())
    $stage = "$verified.pending"
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    # Reproduce ssh-keygen's protected ACLs without creating real key material.
    foreach ($leaf in 'operator','operator.pub') {
        $file = Join-Path $stage $leaf
        Set-Content -LiteralPath $file -Encoding ASCII -Value 'fixture'
        $acl = Get-Acl -LiteralPath $file
        $acl.SetAccessRuleProtection($true, $true)
        Set-Acl -LiteralPath $file -AclObject $acl
    }
    Initialize-OperatorKey $stage
    foreach ($leaf in 'operator','operator.pub') {
        $file = Join-Path $stage $leaf
        Assert-True (!(Get-Acl -LiteralPath $file).AreAccessRulesProtected) 'Pairing must inherit service access'
        Assert-True ((Get-Content -LiteralPath $file) -eq 'fixture') 'Retry must preserve the key'
    }
    function Read-VerifiedGuest { throw 'Rejected' }
    Assert-Fails { Complete-Pairing $stage $verified } 'Rejected'
    Assert-True ((Test-Path -LiteralPath $stage) -and !(Test-Path -LiteralPath $verified)) 'Failed enrollment stayed pending'
    function Read-VerifiedGuest { [pscustomobject]@{ TotalMiB = 2048; AvailableMiB = 1024 } }
    Complete-Pairing $stage $verified
    Assert-True ((Test-Path -LiteralPath $verified) -and !(Test-Path -LiteralPath $stage)) 'Verified after retry'
    Assert-Fails { Complete-Pairing $stage $verified } '*already managed*'
    Assert-True ((Get-Content $marker) -eq 'preserve') 'Neighboring file changed'
    'VM setup tests passed.'
} finally {
    foreach ($variable in 'stage','verified') {
        $path = Get-Variable -Name $variable -Scope Script -ValueOnly -ErrorAction SilentlyContinue
        if ($path -and (Test-Path -LiteralPath $path) -and (Split-Path -Parent $path) -eq $testRoot) {
            foreach ($leaf in 'operator','operator.pub') {
                $keyPath = Join-Path $path $leaf
                if (Test-Path -LiteralPath $keyPath) { Remove-Item -LiteralPath $keyPath }
            }
            [IO.Directory]::Delete($path)
        }
    }
    $child = Join-Path $testRoot 'HWM-fixture'
    if (Test-Path -LiteralPath $child) { [IO.Directory]::Delete($child) }
    foreach ($file in $marker, $media) { if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file } }
    if (Test-Path variable:fakeVm) {
        $record = Join-Path $testRoot "$($fakeVm.Id).json"
        if (Test-Path -LiteralPath $record) { Remove-Item -LiteralPath $record }
    }
    [IO.Directory]::Delete($testRoot)
}
