#requires -Version 5.1
#requires -RunAsAdministrator
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Install', 'Remove')][string]$Action)

$ErrorActionPreference = 'Stop'
$name = 'HwmPortable'
$folder = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'HWM Portable'
$exe = Join-Path $folder 'Hwm.exe'
$command = '"' + $exe + '" --service'
$service = Get-CimInstance -ClassName Win32_Service -Filter "Name='$name'"

if ($service -and ($service.PathName -cne $command -or $service.StartName -ine 'NT AUTHORITY\LocalService')) {
    throw 'A different service already has this name.'
}
if ((Test-Path -LiteralPath $folder) -and ((Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'The service directory must not be a link.'
}

function Remove-HwmService {
    $registered = Get-Service -Name $name -ErrorAction SilentlyContinue
    if ($registered) {
        # SCM reports Stopped before the service process releases its executable.
        # Keep the registration intact if the process is still shutting down.
        $instance = Get-CimInstance Win32_Service -Filter "Name='$name'"
        $process = if ($instance.ProcessId) { Get-Process -Id $instance.ProcessId -ErrorAction SilentlyContinue }
        try {
            if ($process) { $null = $process.Handle }
            Stop-Service -Name $name
            if ($process -and !$process.WaitForExit(20000)) {
                throw 'HWM is still exiting. Retry removal once the process has stopped.'
            }
        } finally {
            if ($process) { $process.Dispose() }
            $registered.Dispose()
        }
    }

    # The scheduled lighting task shares the executable and stops asynchronously.
    # Keep the stopped service registered if the image stays locked, so Remove can retry.
    if (Test-Path -LiteralPath $exe) {
        $wait = [Diagnostics.Stopwatch]::StartNew()
        while ($true) {
            try {
                [IO.File]::Delete($exe)
                break
            } catch [IO.IOException], [UnauthorizedAccessException] {
                if ($wait.Elapsed.TotalSeconds -ge 10) {
                    throw 'Windows could not release the HWM executable. Check for running workers and retry removal.'
                }
                Start-Sleep -Milliseconds 250
            }
        }
    }
    if ($registered) {
        & "$env:SystemRoot\System32\sc.exe" delete $name
        if ($LASTEXITCODE) { throw 'Service removal failed.' }
    }
    if ([Diagnostics.EventLog]::LogNameFromSourceName($name, '.') -eq 'Application') {
        [Diagnostics.EventLog]::DeleteEventSource($name)
    }
    if ((Test-Path -LiteralPath $folder) -and !(Get-ChildItem -LiteralPath $folder -Force)) {
        [IO.Directory]::Delete($folder)
    }
}

if ($Action -eq 'Remove') {
    if ($service) {
        $detectors = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'HWM Portable OpenRGB\detectors.json'
        if (Test-Path -LiteralPath $detectors) { & "$PSScriptRoot\OpenRGB.ps1" Disable }
        Remove-HwmService
    }
    return
}

$source = Join-Path $PSScriptRoot 'Hwm.exe'
if (!(Test-Path -LiteralPath $source -PathType Leaf)) { throw 'Run this script from the extracted package.' }
if ($service) {
    if ((Get-FileHash $source).Hash -ne (Get-FileHash $exe).Hash) {
        throw 'Remove the previous service before installing another version.'
    }
    Start-Service -Name $name
    return
}
if ((Test-Path -LiteralPath $folder) -or [Diagnostics.EventLog]::SourceExists($name)) {
    throw 'The install folder or event source already exists. Check its ownership before retrying.'
}

New-Item -ItemType Directory -Path $folder | Out-Null
try {
    Copy-Item -LiteralPath $source -Destination $exe
    [Diagnostics.EventLog]::CreateEventSource($name, 'Application')
    $account = [pscredential]::new('NT AUTHORITY\LocalService', [Security.SecureString]::new())
    New-Service -Name $name -DisplayName 'HWM Portable' -BinaryPathName $command -Credential $account -StartupType Automatic | Out-Null
    & "$env:SystemRoot\System32\sc.exe" sidtype $name unrestricted
    if ($LASTEXITCODE) { throw 'Could not enable the service identity.' }
    Start-Service -Name $name
} catch {
    Remove-HwmService
    throw
}
