#requires -Version 5.1
# Hyper-V cmdlets are only invoked by the operations that need them.

function Get-SetupFolder {
    # The VM directory may be shared. Never use it as a source of privileged setup instructions.
    $path = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'HWM Portable Setup'
    if (!(Test-Path -LiteralPath $path)) { New-Item -ItemType Directory -Path $path | Out-Null }
    if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Invalid setup folder.' }
    $path
}

function Save-PendingInstall($Vm, [int]$TargetGiB, [string]$Disk, [string]$Installer) {
    $path = Join-Path (Get-SetupFolder) "$($Vm.Id).json"
    @{ TargetGiB = $TargetGiB; Disk = $Disk; Installer = $Installer } |
        ConvertTo-Json | Set-Content -LiteralPath $path -Encoding UTF8
}

function Get-PendingInstall($Vm) {
    $path = Join-Path (Get-SetupFolder) "$($Vm.Id).json"
    if (!(Test-Path -LiteralPath $path)) { throw 'Select a pending HWM installation.' }
    Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
}

function Get-LinuxVmSummary($Vm, [string]$Guests, [string]$Setup) {
    $maximum = if ($Vm.DynamicMemoryEnabled) { $Vm.MemoryMaximum } else { $Vm.MemoryStartup }
    $record = Join-Path $Guests "$($Vm.Id)\guest.json"
    $pending = Join-Path $Setup "$($Vm.Id).json"
    $managed = Test-Path -LiteralPath $record
    # Windows PowerShell serializes an empty pipeline as {}. Unmanaged VMs
    # need a JSON null so the desktop can distinguish them from pending installs.
    $target = $null
    if ($managed) {
        $target = (Get-Content -LiteralPath $record -Raw | ConvertFrom-Json).TargetMiB / 1024
    } elseif (Test-Path -LiteralPath $pending) {
        $target = (Get-PendingInstall $Vm).TargetGiB
    }
    @{
        Name = $Vm.Name; Id = $Vm.Id.ToString(); State = $Vm.State.ToString()
        Managed = $managed; Target = $target; Maximum = [int]($maximum / 1MB)
        Assigned = [int]($Vm.MemoryAssigned / 1MB); Startup = $Vm.AutomaticStartAction.ToString()
        Cpu = [Math]::Max(50, [int]$Vm.ProcessorCount * 50)
    }
}

function Get-MemoryPlan {
    param([long]$InstalledBytes, [long]$AvailableBytes)

    $total = [int][Math]::Floor($InstalledBytes / 1GB)
    if ($total -lt 8) { throw 'The pilot needs at least 8 GiB of installed RAM for a new VM.' }
    $reserve = [Math]::Max(4, [int][Math]::Ceiling($total / 3))
    $ceiling = [Math]::Min(32, [int][Math]::Floor($total / 2))
    $target = [Math]::Max(1, [Math]::Min(6, [int][Math]::Floor($total / 6)))
    [pscustomobject]@{
        TargetGiB = $target
        MaximumGiB = $ceiling
        LargestGiB = $total - $reserve
        StartupGiB = if ($AvailableBytes -ge 6GB) { 4 } else { 2 }
    }
}

function Confirm-Installer {
    param([string]$Path, $Entry)

    $file = Get-Item -LiteralPath $Path -ErrorAction Stop
    if ($file.PSIsContainer -or $file.Extension -ne '.iso') { throw 'Choose an installer ISO.' }
    if ($Entry) {
        if ($file.Length -ne $Entry.Bytes -or (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne $Entry.Sha256) {
            throw 'The ISO does not match the selected catalog release. Check the version and download source.'
        }
    }
    $file.FullName
}

function Get-Installer {
    param([string]$Folder, $Entry)

    $url = [uri]$Entry.Url
    if ($url.Scheme -ne 'https' -or $Entry.Sha256 -notmatch '^[a-f0-9]{64}$') { throw 'Invalid catalog entry.' }
    $name = [IO.Path]::GetFileName($url.LocalPath)
    if ($name -notmatch '^[a-z0-9_.-]+\.iso$') { throw 'Invalid installer name.' }
    $dest = Join-Path $Folder $name
    if (!(Test-Path -LiteralPath $dest)) {
        $part = Join-Path $Folder ([guid]::NewGuid().ToString('N') + '.iso')
        try {
            & "$env:SystemRoot\System32\curl.exe" --proto '=https' --fail --location --progress-bar --output $part $Entry.Url
            if ($LASTEXITCODE) { throw 'Installer download failed. Check your connection or select a local ISO.' }
            $null = Confirm-Installer $part $Entry
            [IO.File]::Move($part, $dest)
        } finally {
            if (Test-Path -LiteralPath $part) { Remove-Item -LiteralPath $part }
        }
    }
    Confirm-Installer $dest $Entry
}

function Test-VmDestination {
    param([string]$Folder, [long]$RequiredBytes)

    $root = Get-Item -LiteralPath $Folder -ErrorAction Stop
    if (!$root.PSIsContainer -or $root.PSProvider.Name -ne 'FileSystem') { throw 'Select an existing local folder.' }
    for ($item = $root; $null -ne $item; $item = $item.Parent) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Choose a folder without links or mount points.' }
    }
    $drive = [IO.DriveInfo]::new($root.Root.FullName)
    if ($drive.DriveType -ne 'Fixed' -or $drive.DriveFormat -notin 'NTFS','ReFS') { throw 'Choose a fixed NTFS or ReFS drive.' }
    if ($drive.AvailableFreeSpace -lt $RequiredBytes) { throw 'Insufficient space on the selected drive.' }
    $root.FullName
}

function New-LinuxVm {
    param([string]$Name, [string]$Folder, [string]$Iso, $Entry,
          [string]$Switch, [int]$MaximumGiB, [int]$StartupGiB, [int]$TargetGiB, [int]$DiskGiB)

    if ($Name -notmatch '^[a-z0-9][a-z0-9_-]{0,47}$') { throw 'Use a simple VM name with letters, numbers, underscores or dashes.' }
    if ((Get-VM | Where-Object Name -eq $Name)) { throw 'A VM already has that name. Use the resume option or choose a new name.' }
    if ($StartupGiB -lt 2 -or $MaximumGiB -lt $StartupGiB -or $DiskGiB -lt 24 -or
        $TargetGiB -lt 1 -or $TargetGiB -ge $MaximumGiB) { throw 'Invalid VM size.' }

    $null = Get-VMSwitch -Name $Switch -ErrorAction Stop
    $installer = Confirm-Installer $Iso $Entry
    $root = Test-VmDestination $Folder (($DiskGiB + $MaximumGiB + 2) * 1GB)
    $vmFolder = Join-Path $root ('HWM-' + $Name)
    # Reserve a new directory without adopting any pre-existing files.
    New-Item -Path $vmFolder -ItemType Directory -ErrorAction Stop | Out-Null
    $disk = Join-Path $vmFolder 'system.vhdx'
    $vm = New-VM -Name $Name -Generation 2 -Path $vmFolder -MemoryStartupBytes ($StartupGiB * 1GB) -SwitchName $Switch
    Save-PendingInstall $vm $TargetGiB $disk $installer
    Set-VM -VM $vm -AutomaticStartAction Nothing -AutomaticStopAction ShutDown -AutomaticCheckpointsEnabled $false
    New-VHD -Path $disk -Dynamic -SizeBytes ($DiskGiB * 1GB) | Out-Null
    Add-VMHardDiskDrive -VM $vm -Path $disk
    Set-VMMemory -VM $vm -DynamicMemoryEnabled $true -MinimumBytes 2GB -StartupBytes ($StartupGiB * 1GB) -MaximumBytes ($MaximumGiB * 1GB)
    Set-VMProcessor -VM $vm -Count ([Math]::Min(4, [Math]::Max(1, [Environment]::ProcessorCount - 2)))
    $dvd = Add-VMDvdDrive -VM $vm -Path $installer -PassThru
    Set-VMFirmware -VM $vm -EnableSecureBoot On -SecureBootTemplate MicrosoftUEFICertificateAuthority -FirstBootDevice $dvd
    Start-VM -VM $vm
    $vm
}

function Complete-LinuxInstall {
    param($Vm)

    $vm = Get-VM -Id $Vm.Id
    $pending = Get-PendingInstall $vm
    if ($vm.State -ne 'Off') { throw 'Shut down Linux from the installer, then retry this step.' }
    $disks = @(Get-VMHardDiskDrive -VM $vm)
    $dvds = @(Get-VMDvdDrive -VM $vm)
    if ($disks.Count -ne 1 -or $dvds.Count -ne 1) { throw 'Expected one system disk and one installer drive.' }
    if ($disks[0].Path -ne $pending.Disk -or ($dvds[0].Path -and $dvds[0].Path -ne $pending.Installer)) {
        throw 'The disk or installer has changed. Check the VM in Hyper-V Manager.'
    }
    Set-VMDvdDrive -VMDvdDrive $dvds[0] -Path $null
    Set-VMFirmware -VM $vm -FirstBootDevice $disks[0]
    Start-VM -VM $vm
}
