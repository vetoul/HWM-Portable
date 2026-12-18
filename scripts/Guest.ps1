#requires -Version 5.1
function Get-GuestFolder {
    $root = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'HWM Portable Guests'
    if (!(Test-Path -LiteralPath $root)) { New-Item -ItemType Directory -Path $root | Out-Null }
    if ((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Invalid pairing folder.' }
    $acl = [Security.AccessControl.DirectorySecurity]::new()
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($sid in 'S-1-5-32-544','S-1-5-18') {
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
            [Security.Principal.SecurityIdentifier]::new($sid), 'FullControl', 'ContainerInherit,ObjectInherit', 'None','Allow'))
    }
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
        [Security.Principal.NTAccount]::new('NT SERVICE\HwmPortable'), 'ReadAndExecute', 'ContainerInherit,ObjectInherit', 'None','Allow'))
    Set-Acl -LiteralPath $root -AclObject $acl
    $root
}

function Confirm-DiskBoot($Vm) {
    if ($Vm.State -ne 'Running') { throw 'Start the installed guest and wait for SSH.' }
    $disks = @(Get-VMHardDiskDrive -VM $Vm)
    if (!$disks.Count -or (Get-VMDvdDrive -VM $Vm | Where-Object Path)) {
        throw 'Boot from the installed disk with installer media removed.'
    }
    if (Test-Path -LiteralPath (Join-Path (Get-SetupFolder) "$($Vm.Id).json")) {
        $pending = Get-PendingInstall $Vm
        if ($disks.Count -ne 1 -or $disks[0].Path -ne $pending.Disk) { throw 'The original disk has changed.' }
        return $pending.TargetGiB
    }
}

function Initialize-OperatorKey([string]$Stage) {
    if (!(Test-Path -LiteralPath (Join-Path $Stage 'operator'))) {
        $generator = "$env:SystemRoot\System32\OpenSSH\ssh-keygen.exe"
        $job = Start-Process -FilePath $generator -WorkingDirectory $Stage -WindowStyle Hidden -PassThru -Wait -ArgumentList '-q -t ed25519 -N "" -C hwm -f operator'
        if ($job.ExitCode) { throw 'Key generation failed. Check the Windows OpenSSH client.' }
    }
    # Windows OpenSSH sets its own ACLs. Inherit the protected pairing directory
    # instead, so the service SID can read the key after the administrator signs out.
    foreach ($name in 'operator','operator.pub') {
        $path = Join-Path $Stage $name
        if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected key link.' }
        & "$env:SystemRoot\System32\icacls.exe" $path /reset /q | Out-Null
        if ($LASTEXITCODE) { throw 'Cannot grant the service access to the pairing key.' }
    }
    $public = Join-Path $Stage 'operator.pub'
    [IO.File]::WriteAllText($public, [IO.File]::ReadAllText($public).Trim() + [char]10, [Text.Encoding]::ASCII)
}

function Confirm-HostKey([string]$Address, [string]$Fingerprint) {
    $scanner = "$env:SystemRoot\System32\OpenSSH\ssh-keyscan.exe"
    $job = Start-Process -FilePath $scanner -WindowStyle Hidden -PassThru -Wait -ArgumentList "-T 8 -t ed25519 $Address" -RedirectStandardOutput 'scan' -RedirectStandardError 'scan.err'
    $lines = @(Get-Content -LiteralPath 'scan' | Where-Object { $_ -match '^\S+ ssh-ed25519 [A-Za-z0-9+/=]+$' })
    if ($job.ExitCode -or $lines.Count -ne 1) { throw 'Cannot read the guest SSH key. Check the address and OpenSSH server.' }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $digest = $sha.ComputeHash([Convert]::FromBase64String($lines[0].Split(' ')[2]))
        if ($Fingerprint -cne ('SHA256:' + [Convert]::ToBase64String($digest).TrimEnd('='))) {
            throw 'SSH key mismatch. Check the fingerprint in the VM console.'
        }
    } finally { $sha.Dispose() }
    Set-Content -LiteralPath 'known_hosts' -Encoding ASCII -Value $lines[0]
}

function Install-GuestPolicy($Config, [string]$User) {
    $client = "$env:SystemRoot\System32\OpenSSH"
    $options = @('-F','NUL','-o','StrictHostKeyChecking=yes','-o','UserKnownHostsFile=known_hosts',
        '-o','GlobalKnownHostsFile=none','-o','HostKeyAlgorithms=ssh-ed25519','-o','ConnectTimeout=10')
    $login = "$User@$($Config.Address)"
    $tmp = & "$client\ssh.exe" @options $login 'mktemp -d /tmp/hwm.XXXXXXXXXX'
    if ($LASTEXITCODE -or $tmp -isnot [string] -or $tmp -cnotmatch '^/tmp/hwm\.[A-Za-z0-9]{10}$') {
        throw 'SSH sign-in or creation of the guest staging folder failed.'
    }
    try {
        & "$client\scp.exe" @options "$PSScriptRoot\policy.py" "$PSScriptRoot\install.sh" 'operator.pub' ($login + ':' + $tmp + '/')
        if ($LASTEXITCODE) { throw 'Could not transfer the Linux helper over SFTP.' }
        $argsText = "$($Config.TargetMiB) $($Config.CpuPercent) $($Config.Enrollment)"
        & "$client\ssh.exe" @options -t $login "sudo bash $tmp/install.sh install $argsText"
        if ($LASTEXITCODE) { throw 'Linux integration failed. Review the guest output and retry.' }
    } finally {
        & "$client\ssh.exe" @options $login "rm -f -- $tmp/operator.pub $tmp/policy.py $tmp/install.sh && rmdir -- $tmp"
    }
}

function Read-VerifiedGuest([string]$Stage) {
    $reading = & "$PSScriptRoot\Hwm.exe" --verify-guest $Stage | Out-String
    if ($LASTEXITCODE -or !$reading.Trim()) { throw 'Restricted SSH, identity or budget verification failed. Retry integration.' }
    $reading | ConvertFrom-Json
}

function Complete-Pairing([string]$Stage, [string]$Destination) {
    if (Test-Path -LiteralPath $Destination) { throw 'This VM is already managed.' }
    $sample = Read-VerifiedGuest $Stage
    if (!$sample -or $sample.TotalMiB -le 0) { throw 'No live guest memory reading.' }
    [IO.Directory]::Move($Stage, $Destination)
    Write-Host "Verified. Linux reports $($sample.AvailableMiB) MiB available of $($sample.TotalMiB) MiB."
}

function Confirm-GuestAddress($Vm, [ipaddress]$Address) {
    $reported = @(Get-VMNetworkAdapter -VM $Vm | ForEach-Object { $_.IPAddresses } |
        Where-Object { $_ -and ([ipaddress]$_).AddressFamily -eq 'InterNetwork' })
    if ($reported.Count -and $reported -notcontains $Address.ToString()) {
        throw 'This address does not match the selected VM. Check the VM console and retry.'
    }
    if (!$reported.Count) { Write-Warning 'Hyper-V has no address for this VM. Verify both address and key in its console.' }
}

function Connect-LinuxVm($Vm) {
    $target = Confirm-DiskBoot $Vm
    $service = Get-Service HwmPortable -ErrorAction SilentlyContinue
    if (!$service -or $service.Status -ne 'Running') {
        throw 'Install and start the Windows service first using Service.ps1 Install.'
    }
    $root = Get-GuestFolder
    $destination = Join-Path $root $Vm.Id
    $stage = "$destination.pending"
    if (Test-Path -LiteralPath $destination) { throw 'This VM is already managed.' }
    if (!$target) {
        $maximum = if ($Vm.DynamicMemoryEnabled) { $Vm.MemoryMaximum } else { $Vm.MemoryStartup }
        $maxTarget = [int][Math]::Floor($maximum / 1GB)
        if ($maxTarget -lt 1) { throw 'This guest needs at least 1 GiB of RAM.' }
        $target = Read-Number 'Signed-in service target in GiB' ([Math]::Min(2,$maxTarget)) 1 $maxTarget
    }
    $cpu = [Math]::Max(50, [int]$Vm.ProcessorCount * 50)
    Write-Host "Selected $($Vm.Name). Standard system services will share $target GiB and $cpu% CPU while signed in."
    Write-Host 'Use the Hyper-V console to run ip -4 address and ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub'
    $address = [ipaddress]::Parse((Read-Host 'Guest IPv4 address'))
    if ($address.AddressFamily -ne 'InterNetwork' -or [ipaddress]::IsLoopback($address)) { throw 'Use a reachable guest IPv4 address.' }
    Confirm-GuestAddress $Vm $address
    $fingerprint = (Read-Host 'Paste the SHA256 fingerprint from the VM console').Trim()
    if ($fingerprint -cnotmatch '^SHA256:[A-Za-z0-9+/]{43}$') { throw 'Expected a SHA256 fingerprint.' }
    $user = Read-Host 'Linux administrator account for installation only'
    if ($user -cnotmatch '^[a-z_][a-z0-9_-]{0,31}$') { throw 'Use a simple Linux account name.' }
    Write-Host 'PAIR adds a restricted account, sudo rule, helper and timer. Enter SSH and sudo credentials at their prompts.'
    if ((Read-Host 'Type PAIR to install or retry') -cne 'PAIR') { return }

    if (!(Test-Path -LiteralPath $stage)) { New-Item -ItemType Directory -Path $stage | Out-Null }
    if ((Get-Item -LiteralPath $stage).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Invalid staging folder.' }
    Push-Location -LiteralPath $stage
    try {
        Confirm-HostKey $address $fingerprint
        $enrollment = [guid]::NewGuid().ToString('N')
        if (Test-Path -LiteralPath 'guest.json') {
            $prior = Get-Content -LiteralPath 'guest.json' -Raw | ConvertFrom-Json
            if ($prior.Fingerprint -cne $fingerprint) { throw 'Pending VM identity changed. Check the VM before continuing.' }
            $enrollment = ([guid]$prior.Enrollment).ToString('N')
        }
        Initialize-OperatorKey $stage
        $config = @{ Address = $address.ToString(); Fingerprint = $fingerprint; Enrollment = $enrollment
                     TargetMiB = [int]$target * 1024; CpuPercent = $cpu }
        $config | ConvertTo-Json | Set-Content -LiteralPath 'guest.json' -Encoding ASCII
        Install-GuestPolicy $config $user
    } finally { Pop-Location }
    $running = Get-VM -Id $Vm.Id
    $null = Confirm-DiskBoot $running
    Confirm-GuestAddress $running $address
    Complete-Pairing $stage $destination
    if ($Vm.AutomaticStartAction -ne 'Start' -and
        (Read-Host 'Type AUTO to start this VM at Windows boot, or Enter to keep current startup') -ceq 'AUTO') {
        Set-VM -VM $Vm -AutomaticStartAction Start
    }
}

function Show-ManagedGuests {
    $root = Get-GuestFolder
    $records = @(Get-ChildItem -LiteralPath $root -Directory | Where-Object { $_.Name -as [guid] })
    if (!$records.Count) { Write-Host 'No verified guests yet.'; return }
    foreach ($record in $records) {
        $vm = Get-VM -Id ([guid]$record.Name) -ErrorAction SilentlyContinue
        if (!$vm) { Write-Warning 'A managed VM is no longer registered.'; continue }
        $config = Get-Content -LiteralPath (Join-Path $record.FullName 'guest.json') -Raw | ConvertFrom-Json
        $maximum = if ($vm.DynamicMemoryEnabled) { $vm.MemoryMaximum } else { $vm.MemoryStartup }
        [pscustomobject]@{
            VM = $vm.Name
            State = $vm.State
            'Signed-in services (MiB)' = $config.TargetMiB
            'Signed-in CPU (%)' = $config.CpuPercent
            'Server maximum (MiB)' = $maximum / 1MB
            'Assigned now (MiB)' = $vm.MemoryAssigned / 1MB
            Startup = $vm.AutomaticStartAction
        } | Format-List | Out-Host
    }
    Write-Host 'The service target is a pressure threshold. Hyper-V can reclaim assigned RAM gradually.'
}
