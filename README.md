# HWM Portable

> **Development build.** The [second-PC pilot](docs/PILOT.md) covers Linux installation, unattended startup, guest recovery and lighting on Hyper-V. Review the tested hardware and limitations before trying this on a machine you rely on.

HWM Portable is the public edition of Hybrid Workstation Manager, based on the personal project **WindowsServerMode**. It helps you run a Linux server on a Windows PC that you also use for work or games. Standard Linux services share a smaller budget while you’re signed in. Signing out gives them more headroom without a guest restart.

Setup discovers the current PC. You choose an existing folder, adjust the suggested memory settings and select a virtual switch. HWM never partitions or formats a physical drive. Once the guest passes verification, you choose which server software to install.

## Try the host check

[Build the Windows x64 package](#development-approach), extract the whole ZIP and open **Hwm.exe**. Keep the scripts next to the executable. The test PC needs no .NET SDK. For development, you can also run `dotnet run --project src/Hwm` from a checkout with the .NET 10 SDK.

Review Hyper-V readiness, memory, adapters and fixed drives. Choose a populated folder and use **Check again** to refresh the readings. The check creates no files in that folder and changes no Windows features.

From the extracted folder, run `.\Hwm.exe --check | ConvertFrom-Json` for a local summary. To check a folder, pass its absolute path after `--check`. The summary omits machine names, adapter names and paths. An unmet prerequisite appears in `Status`. An invalid folder returns exit code 1.

### Windows service for guest and lighting control

The host check works on its own. To observe readiness before sign-in, choose **Install service** in Linux setup or run `.\Service.ps1 Install` from the extracted package in an elevated Windows PowerShell window. This copies the executable to Program Files and starts **HwmPortable** as LocalService with automatic startup. It checks Hyper-V once a minute and records the initial status and changes in the Windows Application event log under **HwmPortable**, event 100.

Run `.\Service.ps1 Remove` from the same package to remove the Windows service. For an upgrade, run the new package’s removal script before installing the new service. Pairings and lighting profiles survive removal. If a worker still has the executable open, wait for it to exit and retry removal.

## Linux installation pilot

Select **Set up Linux** and approve the Windows administrator prompt. Choose where to start in the sidebar.

| What you have | Where to start |
| --- | --- |
| A new installation | **Create a VM** → **Finish installation** → **Attach a VM** |
| Linux already running in Hyper-V | [**Attach a VM**](#use-an-existing-vm) |
| A full Hyper-V export | [**Copy an export**](#use-an-existing-vm) → **Connect & start** → **Attach a VM** |
| A verified guest | **Managed guests** to compare assigned RAM with its target and maximum |

### Create a VM

Choose an existing storage folder, name your guest and select Ubuntu Server LTS, Debian stable or Fedora Server. Review the proposed memory limits, disk size and existing virtual switch. Supply the matching ISO or let setup download it. Both paths check the exact size and SHA-256 digest in `scripts/Installers.json`. If a mirror changes releases, the check fails until the catalog is updated. Network installers also need Internet access inside the VM.

For **Custom ISO**, choose an x64 installer compatible with Generation 2 and Microsoft UEFI CA Secure Boot. Verify the displayed digest independently with the publisher before confirming creation. This path uses the same disk, memory and enrollment checks.

Use an existing folder on a fixed NTFS or ReFS drive. Choose a direct path without a junction or mount point. Setup checks for enough space to hold the configured disk, VM memory, installation media if downloaded, and a small reserve.

Select **Create VM** and review the destination before confirming. The new Generation 2 VM opens in Virtual Machine Connection. Use the virtual disk in the installer. Enable OpenSSH, create an administrator with sudo access, and shut down the guest at the end of installation. In **Finish installation**, select **Refresh** after shutdown, then **Boot from disk** to detach the ISO. You can return to this step after closing setup. This step only accepts pending installations whose disk and media still match.

The terminal wizard remains available through `.\Setup-Linux.ps1` in an elevated Windows PowerShell window. Both interfaces use the same Hyper-V and verification functions.

If creation stops partway through, check Hyper-V Manager and the destination folder before retrying. Setup refuses to reuse an existing VM name or overwrite a populated VM directory.

### Use an existing VM

For a registered Linux VM, start it from its installed disk, detach any ISO and select **Attach a VM**. Match the ID shown in Hyper-V. This preserves the VM and its disks in place. Pairing installs the guest helper and changes the budget for standard services. Leave the startup checkbox unchecked to keep your current boot settings.

For a trusted, powered-off full export, select **Copy an export** and choose the folder containing both Virtual Machines and Virtual Hard Disks. Select a destination outside the export. **Copy export** asks Hyper-V for a new ID and separate configuration and disks. The copy stays off with networking disconnected until you select a switch and choose **Connect & start**. Before connecting, use an isolated switch or resolve duplicate network addresses, machine identity and SSH keys in the clone. Remove an inherited HWM pairing inside the clone before pairing it independently.

Retry the same source and destination after interruption. HWM reuses the registered copy or leaves incomplete files untouched and starts a new folder. On each retry it checks that all attached disks and their parents are inside the copy. If a disk points back to the original export, keep the copy powered off and review its disk chain in Hyper-V Manager.

Check Hyper-V Manager before removing abandoned folders yourself. If pairing fails, retry the registered VM directly. Standalone virtual disks are outside this pilot.

### Verify Linux integration

Once Linux is running from disk, choose **Attach a VM**. Select **Install service** if HWM is not running yet. You need Windows OpenSSH and a systemd guest with cgroup v2, Python 3, sudo and an OpenSSH server with SFTP. Use the VM console to read the guest address and Ed25519 host key fingerprint. Prefer a stable address or DHCP reservation. When a VM has one adapter and the guest address matches its local Windows neighbor entry, HWM records the adapter address at pairing. After a lease change the service can try a small number of addresses for that adapter. It still requires the original SSH host key. Remote subnets and older pairings without this information need a stable address.

In the guest console, run these commands. Use the address of the adapter on the switch you chose and copy the `SHA256` fingerprint for **Ed25519**. The console may also list other SSH key types.

```sh
ip -4 address
ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
```

Enter the guest SSH port (default 22) and the fingerprint from the VM console. If your administrator key is outside the default OpenSSH location, select its local file. HWM passes this path directly to OpenSSH during setup and leaves it out of the saved pairing. Leave the key field blank to use the default OpenSSH login.

Review the service budget and select **Verify & attach**. A terminal opens for the SSH session. The installer pins the SSH host key before asking you to authenticate. Use that terminal for SSH and sudo credentials. OpenSSH may ask you to authenticate more than once because setup uses several connections. HWM uses your administrator login only during setup. A separate, restricted SSH key lets the Windows service request either budget. The key and pairing details stay in a protected directory under Program Files.

HWM verifies the enrollment, guest boot ID, live memory, CPU quota and memory pressure threshold before listing the VM as managed. If verification fails, fix the reported issue and retry on the same guest. A failed check can leave the Linux helper installed. To undo installation, copy the packaged install.sh to Linux and run `sudo bash install.sh remove`. This restores the previous limits and removes the helper, account, sudo rule and timer.

### Windows priority

Select the startup checkbox during attachment to opt into Hyper-V startup before sign-in. HWM changes this setting only after verification. **Managed guests** shows the service target, VM maximum and RAM currently assigned. The maximum stays in effect in both modes. The signed-in target uses Linux `memory.high` to encourage reclaim. Busy guests may remain above the target. Each guest applies one CPU quota equal to half its virtual CPUs and one memory threshold across all of `system.slice`. Standard services installed later share these limits. Separate slices and interactive sessions can fall outside them.

HWM checks for a standard Windows desktop every three seconds. Locking the desktop keeps Windows priority. After 15 seconds without a desktop it requests Server Mode, restoring the original limits. It renews this request every 30 seconds. If contact stops, the guest timer restores Windows priority within about two minutes. An external limit change stops automatic writes until you resolve the conflict. The Windows Application log records mode changes (101), guest failures and recovery (102) and verified boots (103).

For an unattended restart, sign out first and use **Power → Restart** on the Windows sign-in screen. [Windows automatic restart sign-on](https://learn.microsoft.com/en-us/windows-server/identity/ad-ds/manage/component-updates/winlogon-automatic-restart-sign-on--arso-) can restore a locked session when you restart from a signed-in desktop. HWM keeps Windows priority in that session. It does not change your Windows sign-in settings.

HWM stores the signed-in limits in a temporary systemd configuration at `/run/systemd/system/system.slice.d/90-hwm-portable.conf`. It reloads systemd when that file changes, then checks the live CPU and memory controls. Normal renewals skip the reload. Server Mode removes the temporary file. The guest timer rechecks the budget after boot.

## Lighting

The first lighting provider uses the installed ASUS Aura SDK. HWM does not install drivers. After a Windows boot, HWM waits until the system has been up for one minute before applying Aura settings. Case lights can show their firmware defaults during that interval. The service runs Aura in a separate process and retries after 30 seconds if that process exits unexpectedly. Guest checks continue independently. Use `.\Hwm.exe --check-lights | ConvertFrom-Json` for a read-only count. A reported LED can represent several physical lights or an unused output.

If **ASUS AURA SYNC lighting service** stops, HWM cannot guarantee the case color or blackout. Check Application event 104 and start `LightingService` in Windows Services. HWM gives the vendor service 30 seconds to initialize before connecting and retries a pending profile every five seconds. If the SDK blocks the lighting loop for two minutes, only the Aura worker exits for a fresh start. HWM leaves the vendor service's startup and recovery settings alone.

1. Install the Windows service. Choose **Lighting** in the app and allow elevation to manage the machine-wide profile.
2. Each controller has a set of lights. **Select all on device** selects the whole set. To find individual LEDs, choose **Identify next**. It skips lights marked **Always off**. Hover over a light for its original hardware label.
3. Hold Ctrl or Shift to select multiple lights and choose **Identify**. Selected lights turn white for four seconds. The rest go dark, then the previous profile or vendor control resumes.
4. Select lights that respond together, enter a name and choose **Set group**. Use **Select group** to select those lights again.
5. Use **Toggle always off** on selected lights to exclude them from desktop color and identification. Enter a color such as `#FFCCAF`, then choose **Apply & save**. Changes apply to every listed controller. All zones go dark after sign-out and the service restores the saved color on sign-in, except for **Always off** zones.

If the device list changes, scan again and review the mapping. The service reports requests and controller failures in Application event 104. Choose **Use vendor control** to clear the profile and hand control back to Aura. HWM cannot enforce exceptions while its service is stopped or another app controls the lights.

### Optional keyboard and mouse controls

If you already use [OpenRGB 1.1 for Windows x64](https://openrgb.org/releases.html), prepare a dedicated OpenRGB configuration with HID safe mode on. Disable all detectors except the specific USB keyboard and mouse models you want HWM to scan. Close OpenRGB before continuing. This provider requires distinct device names with **Static** and **Off** modes.

In an elevated Windows PowerShell window in the extracted package, supply the official portable ZIP and that configuration file.

```powershell
.\OpenRGB.ps1 Enable -Archive $archivePath -Settings $settingsPath
.\Hwm.exe --check-lights openrgb | ConvertFrom-Json
```

Install the service from the same package first. Setup checks the release archive and the list of available detectors. It installs a separate copy under Program Files and imports only the detector selection. HWM uses the CLI without starting an SDK server. It does not install a hardware driver. A separate scheduled task runs at startup with limited rights under the installing account, using Windows S4U. This keeps USB control available after sign-out without storing the account credentials.

Reopen **Lighting** and choose **Peripherals**. Each supported device gets one tile. Save a color before identifying a device so HWM can restore that color after the preview. The peripheral profile uses 50% brightness and has its own **Always off** exceptions. A missing peripheral does not block case lighting or guest checks.

Choose **Stop managing** to clear the peripheral profile. The devices retain the last setting until you change it in another app. Run `.\OpenRGB.ps1 Disable` to remove the task and detector selection. Removing the Windows service also disables this integration. Enable it again after a service upgrade. The portable files remain in Program Files for reuse.

## Roadmap

See the [pilot checklist and results](docs/PILOT.md) for test procedures, results and limitations. The table describes the acceptance criteria.

| Milestone | What the second PC must demonstrate |
| --- | --- |
| 1. Windows setup | Launch without developer tools or copied settings. Check RAM, networks, and free space against Windows. Retry after fixing a missing prerequisite. |
| 2. Ubuntu Server LTS | Change a suggested memory setting, install Ubuntu, detach the installer, pass the readiness checks, and reconnect after a guest reboot. |
| 3. Windows priority | Keep a service reachable under load through sign-out and sign-in. Verify limits change both ways without a guest reboot. Measure Windows responsiveness and memory reclaim. |
| 4. More installers | Repeat the checks for Debian stable, Fedora Server, and a compatible custom ISO. Record the exact media tested. |
| 5. Existing VMs | Check both VM IDs. Interrupt a copy, fail an integration check, and retry. Verify one entry per VM, an intact export, and unchanged neighboring files. |
| 6. Lighting | Physically verify zone identification, blackout, color restoration, and **Always off** exceptions. Mark unsupported test cases as unverified. |
| 7. Release rehearsal | Install from the public instructions and test hosting and lighting together. Reboot Windows and confirm the VM starts and its service is reachable before anyone signs in. |

## Development approach

On Windows x64 with the .NET 10 SDK, run the following from the repository root.

```powershell
dotnet test Hwm.slnx -c Release
.\tests\VirtualMachine.Tests.ps1
.\tests\Import.Tests.ps1
python -B tests/test_policy.py
.\scripts\Package.ps1
```

The package script writes `artifacts/Hwm-Portable-win-x64.zip` and prints its SHA-256 digest. Transfer the ZIP to the test PC and compare it with the result of `Get-FileHash` before extracting.

Keep each change reviewable. Explain why it matters and how you tested it. Use synthetic data in tests. Keep credentials, network addresses, machine names, local paths, and raw diagnostic output out of commits and public reports.
