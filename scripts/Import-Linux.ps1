#requires -Version 5.1

function Test-WithinFolder([string]$Path, [string]$Root) {
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\') + '\'
    $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)
}

function Get-ExportFiles([string]$Folder) {
    foreach ($item in (Get-ChildItem -LiteralPath $Folder -Force)) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Export contains a link or mount point.' }
        if ($item.PSIsContainer) { Get-ExportFiles $item.FullName }
        else { $item }
    }
}

function Confirm-CopyDisks($Vm, [string]$Folder) {
    $drives = @(Get-VMHardDiskDrive -VM $Vm)
    if (!$drives.Count) { throw 'No virtual disks are attached to the copy.' }
    foreach ($drive in $drives) {
        $path = $drive.Path
        $seen = @{}
        # A checkpoint may be local even when its parent still belongs to the export.
        do {
            if (!$path -or !(Test-WithinFolder $path $Folder)) {
                throw 'The copy references a disk outside its folder. Check the attachment in Hyper-V Manager.'
            }
            $file = Get-Item -LiteralPath $path -Force -ErrorAction Stop
            if ($file.PSIsContainer -or $seen.ContainsKey($file.FullName)) { throw 'Invalid virtual disk chain.' }
            $seen[$file.FullName] = $true
            if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'The copied disk is a link.' }
            $null = Test-VmDestination $file.DirectoryName 0
            $path = (Get-VHD -Path $file.FullName -ErrorAction Stop).ParentPath
        } while ($path)
    }
}

function Save-ImportRecord([string]$Path, $Record) {
    # The previous record is how a retry finds a VM registered by an interrupted import.
    $temp = $Path + '.tmp'
    $Record | ConvertTo-Json | Set-Content -LiteralPath $temp -Encoding UTF8 -ErrorAction Stop
    if (Test-Path -LiteralPath $Path) {
        [IO.File]::Replace($temp, $Path, [NullString]::Value)
    } else {
        [IO.File]::Move($temp, $Path)
    }
}

function Copy-LinuxExport([string]$Source, [string]$Destination, [guid]$ExpectedId = [guid]::Empty) {
    $sourceRoot = Get-Item -LiteralPath $Source
    if (!$sourceRoot.PSIsContainer -or $sourceRoot.PSProvider.Name -ne 'FileSystem') {
        throw 'Choose the full export folder, not a standalone disk.'
    }
    for ($item = $sourceRoot; $null -ne $item; $item = $item.Parent) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Use a source without links.' }
    }
    $root = Test-VmDestination $Destination 0
    if ($root -eq $sourceRoot.FullName -or (Test-WithinFolder $root $sourceRoot.FullName)) {
        throw 'Choose a destination outside the original export.'
    }
    $configFolder = Join-Path $sourceRoot.FullName 'Virtual Machines'
    $diskFolder = Join-Path $sourceRoot.FullName 'Virtual Hard Disks'
    $files = @(Get-ExportFiles $sourceRoot.FullName)
    $configs = @($files | Where-Object { $_.DirectoryName -eq $configFolder -and $_.Extension -eq '.vmcx' })
    if ($configs.Count -ne 1 -or !($configs[0].BaseName -as [guid]) -or
        !($files | Where-Object { $_.DirectoryName -eq $diskFolder -and $_.Extension -in '.vhd','.vhdx' })) {
        throw 'Select one complete Hyper-V export with its configuration and virtual disks.'
    }

    $sourceId = [guid]$configs[0].BaseName
    $record = Join-Path (Get-SetupFolder) "import-$sourceId.json"
    $existing = @()
    $lock = [IO.File]::Open("$record.lock", 'OpenOrCreate', 'ReadWrite', 'None')
    try {
        if ($ExpectedId -ne [guid]::Empty) {
            if (!(Test-Path -LiteralPath $record) -or
                (Get-Content -LiteralPath $record -Raw | ConvertFrom-Json).Id -ne $ExpectedId.ToString()) {
                throw 'The previous copy is no longer available. Review it in Hyper-V Manager.'
            }
        }
        if (Test-Path -LiteralPath $record) {
            $prior = Get-Content -LiteralPath $record -Raw | ConvertFrom-Json
            if ($prior.Source -ne $sourceRoot.FullName -or $prior.Root -ne $root) {
                throw 'A copy of this VM was started elsewhere. Check the previous destination.'
            }
            $existing = @(Get-VM | Where-Object { Test-WithinFolder $_.Path $prior.Folder })
            if ($existing.Count -gt 1) { throw 'Multiple VMs found in the copy. Inspect Hyper-V Manager.' }
            if ($prior.Id) {
                if ($existing.Count -ne 1 -or $existing[0].Id -ne $prior.Id) { throw 'The imported VM moved or changed.' }
                Confirm-CopyDisks $existing[0] $prior.Folder
                return $existing[0]
            }
            if ($existing.Count -eq 1) { $copy = $existing[0] }
            else { Write-Warning 'Leaving the interrupted folder untouched. Retrying in a new folder.' }
        }
        if (!$existing -or !$existing.Count) {
            $bytes = ($files | Measure-Object -Property Length -Sum).Sum
            $null = Test-VmDestination $root ([long]$bytes + 2GB)
            $folder = Join-Path $root ('HWM-copy-' + [guid]::NewGuid().ToString('N'))
            $prior = @{ Source = $sourceRoot.FullName; Root = $root; Folder = $folder; Id = $null }
            Save-ImportRecord $record $prior
            New-Item -ItemType Directory -Path $folder | Out-Null
            $plan = Compare-VM -Path $configs[0].FullName -Copy -GenerateNewId -VirtualMachinePath $folder `
                -SmartPagingFilePath $folder -SnapshotFilePath $folder -VhdSourcePath $diskFolder -VhdDestinationPath $folder
            foreach ($problem in $plan.Incompatibilities) {
                if ($problem.MessageId -ne 33012) { throw 'Export incompatible with this host. Review Compare-VM.' }
                Disconnect-VMNetworkAdapter -VMNetworkAdapter $problem.Source
            }
            $copy = Import-VM -CompatibilityReport $plan
        }

        if ($copy.Id -eq $sourceId -or !(Test-WithinFolder $copy.Path $prior.Folder) -or $copy.State -ne 'Off') {
            throw 'Expected a new, powered-off copy in the selected location. Inspect Hyper-V Manager.'
        }
        Confirm-CopyDisks $copy $prior.Folder
        Set-VM -VM $copy -AutomaticStartAction Nothing
        foreach ($adapter in (Get-VMNetworkAdapter -VM $copy)) {
            Disconnect-VMNetworkAdapter -VMNetworkAdapter $adapter
            Set-VMNetworkAdapter -VMNetworkAdapter $adapter -DynamicMacAddress
        }
        $prior.Id = $copy.Id.ToString()
        Save-ImportRecord $record $prior
        $copy
    } finally { $lock.Dispose() }
}
