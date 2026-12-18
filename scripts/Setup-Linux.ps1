#requires -Version 5.1
#requires -RunAsAdministrator
[CmdletBinding()]
param([string]$Folder)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot\VirtualMachine.ps1"
. "$PSScriptRoot\Guest.ps1"
. "$PSScriptRoot\Import-Linux.ps1"

function Read-Number([string]$Label, [int]$Default, [int]$Minimum, [int]$Maximum) {
    do {
        $answer = Read-Host "$Label ($Minimum to $Maximum, Enter for $Default)"
        if (!$answer) { return $Default }
        if ($answer -match '^\d{1,5}$' -and [int]$answer -ge $Minimum -and [int]$answer -le $Maximum) {
            return [int]$answer
        }
    } while ($true)
}

function Select-Option([string]$Label, [array]$Choices) {
    if (!$Choices.Count) { throw "No choices available for $Label." }
    for ($i = 0; $i -lt $Choices.Count; $i++) { Write-Host "  $($i+1). $($Choices[$i])" }
    (Read-Number $Label 1 1 $Choices.Count) - 1
}

function Read-LocalPath([string]$Label) {
    (Read-Host $Label).Trim().Trim('"')
}

function Start-FreshInstall {
    $catalog = Get-Content -LiteralPath "$PSScriptRoot\Installers.json" -Raw | ConvertFrom-Json
    $labels = @($catalog | ForEach-Object { $_.Label }) + 'Custom ISO'
    $index = Select-Option 'Installer' $labels
    $entry = if ($index -lt $catalog.Count) { $catalog[$index] }
    $name = Read-Host 'New VM name'
    $root = $Folder
    if (!$root) { $root = Read-LocalPath 'Existing folder for VM storage' }

    $installed = (Get-CimInstance Win32_PhysicalMemory | Measure-Object Capacity -Sum).Sum
    $available = (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory * 1KB
    $plan = Get-MemoryPlan $installed $available
    Write-Host "Suggested signed-in service target $($plan.TargetGiB) GiB | Server Mode VM maximum $($plan.MaximumGiB) GiB"
    Write-Host 'The target is shared by Linux services. Assigned VM memory can take time to fall after sign-in.'
    $max = Read-Number 'VM maximum in GiB' $plan.MaximumGiB 4 $plan.LargestGiB
    $target = Read-Number 'Signed-in service target in GiB' ([Math]::Min($max-1,$plan.TargetGiB)) 1 ($max-1)
    $disk = Read-Number 'Dynamic virtual disk in GiB' 48 24 2048
    $switches = @(Get-VMSwitch | Sort-Object Name)
    $network = Select-Option 'Existing virtual switch' @($switches | ForEach-Object { "$($_.Name) ($($_.SwitchType))" })
    $switch = $switches[$network].Name

    if ($entry) {
        $iso = Read-LocalPath "Path to $([IO.Path]::GetFileName($entry.Url)) or Enter to download it"
    } else {
        $iso = Confirm-Installer (Read-LocalPath 'Local Linux installer ISO') $null
        Write-Host 'Custom media is outside the verified catalog. Check this SHA256 with the publisher.'
        Write-Host (Get-FileHash -Algorithm SHA256 -LiteralPath $iso).Hash
        if ((Read-Host 'Type TRUST to use this image') -cne 'TRUST') { return }
    }
    $bytes = ($disk + $max + 2) * 1GB
    if (!$iso) { $bytes += $entry.Bytes }
    $root = Test-VmDestination $root $bytes
    Write-Host "Create $name in $root on $switch with a $disk GiB disk, $target GiB target and $max GiB maximum."
    if ((Read-Host 'Type CREATE to proceed') -cne 'CREATE') { return }
    if (!$iso) { $iso = Get-Installer $root $entry }
    $vm = New-LinuxVm -Name $name -Folder $root -Iso $iso -Entry $entry -Switch $switch `
        -MaximumGiB $max -StartupGiB $plan.StartupGiB -TargetGiB $target -DiskGiB $disk
    Write-Host 'Install Linux on the new virtual disk. Enable OpenSSH and create a user with sudo.'
    Write-Host 'Shut the guest down once installation finishes. Return here to boot from disk.'
    Start-Process -FilePath "$env:SystemRoot\System32\vmconnect.exe" -ArgumentList '.', $vm.Name
    if ((Read-Host 'Type BOOT once the guest is off, or press Enter to finish later') -ceq 'BOOT') {
        Complete-LinuxInstall $vm
    }
}

function Start-ExportCopy {
    $source = Read-LocalPath 'Trusted full export folder containing Virtual Machines and Virtual Hard Disks'
    $root = $Folder
    if (!$root) { $root = Read-LocalPath 'Existing destination folder' }
    Write-Host "Copy $source to a new folder in $root. The original export stays intact."
    if ((Read-Host 'Type COPY to import or resume') -cne 'COPY') { return }
    $vm = Copy-LinuxExport $source $root
    Write-Host "Copy $($vm.Name) | ID $($vm.Id) | $($vm.State)"
    if ($vm.State -eq 'Off') {
        Write-Host 'The new copy starts disconnected. Check for duplicate guest addresses and SSH keys before connecting it.'
        $adapters = @(Get-VMNetworkAdapter -VM $vm)
        if ($adapters.Count -ne 1) { Write-Host 'Configure networking in Hyper-V Manager. Then attach the registered VM.'; return }
        if ((Read-Host 'Type CONNECT to choose a virtual switch and start this copy, or Enter to finish later') -cne 'CONNECT') { return }
        $switches = @(Get-VMSwitch | Sort-Object Name)
        $index = Select-Option 'Virtual switch' @($switches | ForEach-Object { "$($_.Name) ($($_.SwitchType))" })
        Connect-VMNetworkAdapter -VMNetworkAdapter $adapters[0] -SwitchName $switches[$index].Name
        Start-VM -VM $vm
        $null = Read-Host 'Press Enter once Linux is ready for SSH'
    }
    Connect-LinuxVm (Get-VM -Id $vm.Id)
}

try {
    Import-Module Hyper-V
    if ((Get-Service vmms).Status -ne 'Running') { throw 'Start Hyper-V Virtual Machine Management and retry.' }
    $mode = Select-Option 'Setup' @('Create a Linux VM', 'Finish an installation', 'Verify or attach a registered VM',
        'Copy a full Hyper-V export', 'Managed guests')
    if ($mode -eq 0) {
        Start-FreshInstall
    } elseif ($mode -eq 1) {
        $name = Read-Host 'Name of the VM created by setup'
        if ($name -notmatch '^[a-z0-9][a-z0-9_-]{0,47}$') { throw 'Enter the exact VM name.' }
        $vm = Get-VM -Name $name
        if ((Read-Host "Type BOOT to eject the installer and start $($vm.Name) from disk") -ceq 'BOOT') {
            Complete-LinuxInstall $vm
        }
    } elseif ($mode -eq 2) {
        $pending = @(Get-VM | Sort-Object Name)
        $index = Select-Option 'Installed guest' @($pending | ForEach-Object { "$($_.Name) ($($_.State)) | $($_.Id)" })
        Connect-LinuxVm $pending[$index]
        $null = Read-Host 'Press Enter to close'
    } elseif ($mode -eq 3) {
        Start-ExportCopy
        $null = Read-Host 'Press Enter to close'
    } else {
        Show-ManagedGuests
        $null = Read-Host 'Press Enter to close'
    }
} catch {
    Write-Warning $_.Exception.Message
    $null = Read-Host 'Press Enter to close'
    exit 1
}
