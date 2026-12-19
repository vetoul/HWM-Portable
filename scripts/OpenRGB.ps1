#requires -Version 5.1
#requires -RunAsAdministrator
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Enable', 'Disable')][string]$Action,
    [string]$Archive,
    [string]$Settings
)

$ErrorActionPreference = 'Stop'
$base = [Environment]::GetFolderPath('ProgramFiles')
$folder = Join-Path $base 'HWM Portable OpenRGB'
$config = Join-Path $folder 'detectors.json'
if (Test-Path -LiteralPath $folder) {
    if ((Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'OpenRGB installation directory must not be a link.'
    }
}
$taskName = 'HWM Portable Peripherals'
$worker = Join-Path $base 'HWM Portable\Hwm.exe'
$task = Get-ScheduledTask -TaskName $taskName -TaskPath '\' -ErrorAction SilentlyContinue
if ($Action -eq 'Disable') {
    if ($task) {
        if (@($task.Actions).Count -ne 1 -or $task.Actions[0].Execute -ne $worker -or
            $task.Actions[0].Arguments -ne '--peripheral-worker') { throw 'Unexpected lighting task. Review Task Scheduler.' }
        Stop-ScheduledTask -InputObject $task | Out-Null
        Unregister-ScheduledTask -InputObject $task -Confirm:$false
    }
    if (Test-Path -LiteralPath $config) { Remove-Item -LiteralPath $config }
    return
}
if ($task) { throw 'A peripheral task already exists. Disable the old selection before enabling another.' }
if (!(Test-Path -LiteralPath $worker) -or (Get-Service HwmPortable).Status -ne 'Running') {
    throw 'Install and start the HWM Portable service from this release first.'
}
if (!$Settings) { throw 'Supply a dedicated OpenRGB.json with only the keyboard and mouse detectors enabled.' }

# OpenRGB defaults unknown detectors to enabled. Pin the complete list of detector
# names for this release, independent of the selection. Preserve case-only differences.
Add-Type -AssemblyName System.Web.Extensions
$parser = [Web.Script.Serialization.JavaScriptSerializer]::new()
try {
    $options = $parser.DeserializeObject([IO.File]::ReadAllText((Get-Item -LiteralPath $Settings).FullName))['Detectors']
    $detectors = $options['detectors']
    [string[]]$names = @($detectors.Keys)
    [Array]::Sort($names, [StringComparer]::Ordinal)
    $hash = [Security.Cryptography.SHA256]::Create()
    try { $digest = $hash.ComputeHash([Text.Encoding]::UTF8.GetBytes(($names -join [char]10))) }
    finally { $hash.Dispose() }
} catch { throw 'Cannot read the OpenRGB detector list.' }
if ([BitConverter]::ToString($digest).Replace('-','') -ne '9833E1179A4F781F2175802CCCE3EAEE664BA162937391DE516065D4CB1373BD' -or
    $options['hid_safe_mode'] -isnot [bool] -or !$options['hid_safe_mode'] -or
    @($detectors.Values | Where-Object { $_ -isnot [bool] }).Count) {
    throw 'Use a complete OpenRGB 1.1 Windows x64 detector list with HID safe mode enabled.'
}
$count = @($detectors.Values | Where-Object { $_ }).Count
if ($count -lt 1 -or $count -gt 8) { throw 'Enable only the specific keyboard and mouse detectors you need (one to eight).' }

# Install from the official portable archive once. Never run the service against
# an executable, extensions or configuration in the operator's profile.
$expected = '63291726C6FC84EB479EF2EE752E97E1187F6CE9C49FD27EEE40DED588A8172A'
$local = Join-Path $folder 'release.zip'
if (!(Test-Path -LiteralPath $folder)) {
    if (!$Archive) { throw 'Supply the official OpenRGB 1.1 Windows x64 ZIP.' }
    if ((Get-FileHash -LiteralPath $Archive).Hash -ne $expected) { throw 'Unexpected OpenRGB archive.' }
    New-Item -ItemType Directory -Path $folder | Out-Null
    Copy-Item -LiteralPath $Archive -Destination $local
    if ((Get-FileHash -LiteralPath $local).Hash -ne $expected) { throw 'Copied archive failed verification.' }
    Expand-Archive -LiteralPath $local -DestinationPath $folder
}
if (!(Test-Path -LiteralPath "$folder\OpenRGB Windows 64-bit\OpenRGB.exe") -or
    (Get-FileHash -LiteralPath $local).Hash -ne $expected) {
    throw 'Check the existing OpenRGB installation before retrying.'
}
if (Test-Path -LiteralPath $config) { throw 'Disable the previous detector selection before enabling a new one.' }
$selection = @{ Detectors = @{ detectors = $detectors; hid_safe_mode = $true } }
[IO.File]::WriteAllText($config, $parser.Serialize($selection), [Text.UTF8Encoding]::new($false))

# A limited S4U task can access the local USB interfaces even with no interactive
# session. It uses the installed HWM executable and stores no user credentials.
try {
    $principal = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType S4U -RunLevel Limited
    $actionInfo = New-ScheduledTaskAction -Execute $worker -Argument '--peripheral-worker'
    $settingsInfo = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
    $installed = Register-ScheduledTask -TaskName $taskName -Action $actionInfo -Principal $principal -Trigger (New-ScheduledTaskTrigger -AtStartup) -Settings $settingsInfo
    Start-ScheduledTask -InputObject $installed
} catch {
    if ($installed) { Unregister-ScheduledTask -InputObject $installed -Confirm:$false }
    Remove-Item -LiteralPath $config
    throw
}
"Enabled $count detectors. Reopen Lighting to scan peripherals."
