#requires -Version 5.1
#requires -RunAsAdministrator
# The desktop supplies data only. SSH and sudo read credentials from their own console.
param([switch]$Pair)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Set-StrictMode -Version Latest
. "$PSScriptRoot\VirtualMachine.ps1"
. "$PSScriptRoot\Guest.ps1"
. "$PSScriptRoot\Import-Linux.ps1"

function Get-HostPlan {
    $installed = (Get-CimInstance Win32_PhysicalMemory | Measure-Object Capacity -Sum).Sum
    $available = (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory * 1KB
    Get-MemoryPlan $installed $available
}

function Get-SetupInventory {
    $base = [Environment]::GetFolderPath('ProgramFiles')
    $guests = Join-Path $base 'HWM Portable Guests'
    $setup = Join-Path $base 'HWM Portable Setup'
    $service = Get-Service HwmPortable -ErrorAction SilentlyContinue
    $plan = try { Get-HostPlan } catch { $null }
    $vms = foreach ($vm in Get-VM | Sort-Object Name) {
        $maximum = if ($vm.DynamicMemoryEnabled) { $vm.MemoryMaximum } else { $vm.MemoryStartup }
        $record = Join-Path $guests "$($vm.Id)\guest.json"
        $pending = Join-Path $setup "$($vm.Id).json"
        $managed = Test-Path -LiteralPath $record
        $target = if ($managed) { (Get-Content -LiteralPath $record -Raw | ConvertFrom-Json).TargetMiB / 1024 }
                  elseif (Test-Path -LiteralPath $pending) { (Get-PendingInstall $vm).TargetGiB }
        @{
            Name = $vm.Name; Id = $vm.Id.ToString(); State = $vm.State.ToString()
            Managed = $managed; Target = $target; Maximum = [int]($maximum / 1MB)
            Assigned = [int]($vm.MemoryAssigned / 1MB); Startup = $vm.AutomaticStartAction.ToString()
            Cpu = [Math]::Max(50, [int]$vm.ProcessorCount * 50)
        }
    }
    @{
        Plan = $plan; Guests = @($vms); Service = ($service -and $service.Status -eq 'Running')
        Switches = @(Get-VMSwitch | Sort-Object Name | ForEach-Object { $_.Name })
    }
}

function New-SelectedVm($Request) {
    $plan = Get-HostPlan
    $max = [int]$Request.Maximum
    $target = [int]$Request.Target
    $disk = [int]$Request.Disk
    if ($max -lt 4 -or $max -gt $plan.LargestGiB -or $target -lt 1 -or $target -ge $max -or
        $disk -lt 24 -or $disk -gt 2048) { throw 'Check the disk, memory maximum and service target.' }
    $iso = $Request.Iso
    $entry = $null
    if ($Request.Image -eq 'custom') {
        $iso = Confirm-Installer $iso $null
        if ((Get-FileHash -LiteralPath $iso).Hash -ne $Request.Digest) { throw 'Image changed. Verify the ISO again.' }
    } else {
        $catalog = Get-Content "$PSScriptRoot\Installers.json" -Raw | ConvertFrom-Json
        $entry = $catalog | Where-Object Id -eq $Request.Image
        if (!$entry) { throw 'Choose a catalog image.' }
    }
    $required = ($disk + $max + 2) * 1GB
    if (!$iso) { $required += $entry.Bytes }
    $folder = Test-VmDestination $Request.Folder $required
    if (!$iso) { $iso = Get-Installer $folder $entry }
    $params = @{
        Name = $Request.Name; Folder = $folder; Iso = $iso; Entry = $entry; Switch = $Request.Switch
        MaximumGiB = $max; StartupGiB = $plan.StartupGiB; TargetGiB = $target; DiskGiB = $disk
    }
    New-LinuxVm @params
}

function Invoke-SetupAction($Request) {
    switch ($Request.Action) {
        'Inventory' { return Get-SetupInventory }
        'InstallService' {
            & "$PSScriptRoot\Service.ps1" Install | Out-Null
            return @{}
        }
        'Create' { $vm = New-SelectedVm $Request }
        'Boot' {
            $vm = Get-VM -Id ([guid]$Request.Id)
            Complete-LinuxInstall $vm
        }
        'Copy' { $vm = Copy-LinuxExport $Request.Source $Request.Folder }
        'ConnectCopy' {
            $vm = Copy-LinuxExport $Request.Source $Request.Folder -ExpectedId ([guid]$Request.Id)
            $adapters = @(Get-VMNetworkAdapter -VM $vm)
            if ($vm.Id -ne [guid]$Request.Id -or $vm.State -ne 'Off' -or $adapters.Count -ne 1 -or $adapters[0].SwitchName) {
                throw 'Expected the same powered-off copy with one disconnected adapter. Review it in Hyper-V Manager.'
            }
            Connect-VMNetworkAdapter -VMNetworkAdapter $adapters[0] -SwitchName $Request.Switch
            Start-VM -VM $vm
        }
        default { throw 'Unknown setup operation.' }
    }
    @{ Id = $vm.Id.ToString(); Name = $vm.Name }
}

try {
    Import-Module Hyper-V
    if ($Pair) {
        $request = $env:HWM_PAIR_REQUEST | ConvertFrom-Json
        Remove-Item Env:HWM_PAIR_REQUEST
        Connect-LinuxVm (Get-VM -Id ([guid]$request.Id)) $request
        exit 0
    }
    [Console]::InputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $request = [Console]::In.ReadToEnd() | ConvertFrom-Json
    $reply = Invoke-SetupAction $request 3>$null
    [Console]::Write(($reply | ConvertTo-Json -Depth 6 -Compress))
} catch {
    if ($Pair) {
        Write-Warning $_.Exception.Message
        $null = Read-Host 'Press Enter to return to setup'
    } else {
        [Console]::Write((@{ Error = $_.Exception.Message } | ConvertTo-Json -Compress))
    }
    exit 1
}
