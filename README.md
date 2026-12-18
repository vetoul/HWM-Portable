# HWM Portable

> **Development build.** The setup paths below are available for testing. Full installations and reboot recovery still need validation on Hyper-V.

## Try the host check

Extract a locally built Windows x64 package and open **Hwm.exe**. The package includes the runtime. You can also run `dotnet run --project src/Hwm` from a checkout with the .NET 10 SDK.

Review Hyper-V readiness, memory, adapters and fixed drives. Choose a populated folder and use **Check again** to refresh the readings. The check creates no files in that folder and changes no Windows features.

From the extracted folder, run `.\Hwm.exe --check | ConvertFrom-Json` for a local summary. To check a folder, pass its absolute path after `--check`. The summary omits machine names, adapter names and paths. An unmet prerequisite appears in `Status`. An invalid folder returns exit code 1.

### Optional Windows service

The host check works on its own. To observe readiness before sign-in, run `.\Service.ps1 Install` from the extracted package in an elevated Windows PowerShell window. This copies the executable to Program Files and starts **HwmPortable** as LocalService with automatic startup. It checks Hyper-V once a minute and records the initial status and changes in the Windows Application event log under **HwmPortable**, event 100.

Run `.\Service.ps1 Remove` from the same package to remove the Windows service. Remove an older build before installing a new one. Pairings survive this step for upgrades.

## Linux installation pilot

Choose an existing storage folder, then select **Set up Linux**. This opens an elevated Windows PowerShell wizard. Choose Ubuntu Server LTS, Debian stable or Fedora Server. Review the proposed memory limits, disk size and existing virtual switch. Supply the matching ISO or let setup download it. Both paths check the exact size and SHA-256 digest in `scripts/Installers.json`. If a mirror changes releases, the check fails until the catalog is updated. Network installers also need Internet access inside the VM.

For **Custom ISO**, choose an x64 installer compatible with Generation 2 and Microsoft UEFI CA Secure Boot. Verify the displayed digest independently before typing **TRUST**. This path uses the same disk, memory and enrollment checks.

Only type **CREATE** when you are ready to create a new Generation 2 VM. Use the virtual disk in the installer. Enable OpenSSH, create an administrator with sudo access, and shut down the guest at the end of installation. Type **BOOT** to detach the ISO and start from disk. If you closed the wizard, choose **Finish an installation**. This step only accepts pending installations whose disk and media still match.

If creation stops partway through, check Hyper-V Manager and the destination folder before retrying. Setup refuses to reuse an existing VM name or overwrite a populated VM directory.

### Use an existing VM

For a registered Linux VM, start it from its installed disk, detach any ISO and select **Verify or attach a registered VM**. Match the ID shown in Hyper-V. This preserves the VM and its disks in place. Pairing installs the guest helper and changes the budget for standard services. Keep your current boot settings by pressing Enter at the optional startup prompt.

For a trusted, powered-off full export, select **Copy a full Hyper-V export** and choose the folder containing both Virtual Machines and Virtual Hard Disks. Select a destination outside the export. **COPY** asks Hyper-V for a new ID and separate configuration and disks. The copy starts with networking disconnected. Before connecting, use an isolated switch or resolve duplicate network addresses, machine identity and SSH keys in the clone. Remove an inherited HWM pairing inside the clone before pairing it independently.

Retry the same source and destination after interruption. HWM reuses the registered copy or leaves incomplete files untouched and starts a new folder. Check Hyper-V Manager before removing abandoned folders yourself. If pairing fails, retry the registered VM directly. Standalone virtual disks are outside this pilot.

### Verify Linux integration

Install the Windows service from the extracted package first. Once Linux is running from disk, open **Set up Linux** again and choose **Verify or attach a registered VM**. You need Windows OpenSSH and a systemd guest with cgroup v2, Python 3, sudo and an OpenSSH server with SFTP. Use the VM console to read the guest address and Ed25519 host key fingerprint. Use a stable address or DHCP reservation.

Review the service budget before typing **PAIR**. The installer pins the SSH host key before asking you to authenticate. It uses your administrator login only during setup. A separate, restricted SSH key lets the Windows service request either budget. The key and pairing details stay in a protected directory under Program Files.

HWM verifies the enrollment, guest boot ID, live memory, CPU quota and memory pressure threshold before listing the VM as managed. If verification fails, fix the reported issue and retry on the same guest. A failed check can leave the Linux helper installed. To undo installation, copy the packaged install.sh to Linux and run `sudo bash install.sh remove`. This restores the previous limits and removes the helper, account, sudo rule and timer.

### Windows priority

After verification, type **AUTO** to opt into Hyper-V startup before sign-in. **Managed guests** shows the service target, VM maximum and RAM currently assigned. The maximum stays in effect in both modes. The signed-in target uses Linux `memory.high` to encourage reclaim. Busy guests may remain above the target. Each guest applies one CPU quota equal to half its virtual CPUs and one memory threshold across all of `system.slice`. Standard services installed later share these limits. Separate slices and interactive sessions can fall outside them.

HWM checks for a standard Windows desktop every three seconds. Locking the desktop keeps Windows priority. After 15 seconds without a desktop it requests Server Mode, restoring the original limits. It renews this request every 30 seconds. If contact stops, the guest timer restores Windows priority within about two minutes. An external limit change stops automatic writes until you resolve the conflict. The Windows Application log records mode changes (101), guest failures and recovery (102) and verified boots (103).

## Lighting

The first lighting provider uses the installed ASUS Aura SDK. HWM does not install drivers. Use `.\Hwm.exe --check-lights | ConvertFrom-Json` for a read-only count. A reported LED can represent several physical lights or an unused output.

1. Install the Windows service. Choose **Lighting** in the app and allow elevation to manage the machine-wide profile.
2. Select one or more rows and choose **Identify**. Selected lights turn white for four seconds. The rest go dark, then the previous profile or vendor control resumes.
3. Select lights that respond together, enter a name and choose **Set group**. Use **Select group** to select those lights again.
4. Use **Toggle always off** on selected rows to exclude them from desktop color and identification. Enter a color such as `#FFCCAF`, then choose **Apply & save**. Changes apply to every listed controller. All zones go dark after sign-out and the service restores the saved color on sign-in, except for **Always off** zones.

If the device list changes, scan again and review the mapping. The service reports requests and controller failures in Application event 104. Choose **Use vendor control** to clear the profile and hand control back to Aura. HWM cannot enforce exceptions while its service is stopped or another app controls the lights.

## Project goals

The goal of **HWM Portable** is to keep a Linux server running on the Windows PC you use for work or gaming. Windows would get priority while you’re signed in. When you sign out, Linux could use more of the machine without restarting or interrupting your services.

This will be the public, portable edition of **Hybrid Workstation Manager**, based on the personal project **WindowsServerMode**. A setup wizard will discover your hardware and guide you through configuring your own Linux virtual machine (VM), resource limits, and lighting.

## Planned setup

The first release will target Windows PCs with Hyper-V. A packaged app and Windows service will check Hyper-V readiness, show available RAM, networks, and storage, and explain what to fix before you continue.

| Starting point | Planned setup path |
| --- | --- |
| Fresh Linux install | Choose Ubuntu Server LTS, Debian stable, or Fedora Server. HWM will verify the official installation media. |
| Your own installer | Boot a compatible Linux ISO, complete the installation, then follow the integration wizard. |
| Registered Hyper-V VM | Attach the VM in place and keep its existing ID. |
| Full Hyper-V export | Copy the configuration and disks into a new VM with a new ID, preserving the original export. |

For fresh installs and imported copies, you’ll choose a folder on an existing drive. Setup will check free space and create a separate subfolder for each VM. It won’t partition or format physical disks. Standalone VHDX files are outside the first pilot.

**When is a VM ready?** Each path will include guided Linux integration. The guest must boot from its installed disk and accept an SSH login. HWM will add it to the managed list only after verifying its identity, reading live memory usage, and applying and checking resource limits. You’ll choose and install your own server applications afterward.

## Planned daily use

**Windows priority.** While you’re signed in, standard Linux services will share a single CPU and memory budget. This includes services you install later. Services in custom resource groups may fall outside that budget.

**Server Mode.** Signing out will give Linux more headroom. Setup will suggest a signed-in workload target and a Server Mode VM maximum based on your PC’s RAM. You’ll be able to adjust both and compare them with the memory Hyper-V has actually assigned. A busy VM may take time to return memory after sign-in.

**Lighting.** HWM will scan for supported controllers. You’ll be able to briefly illuminate each zone to identify it, name groups of lights that respond together, and choose a desktop color. Selected lights will go dark at sign-out and return to that color at sign-in. Zones or groups marked **Always off** will stay dark throughout.

## Roadmap

Each milestone has an acceptance test on a second PC. The table describes the target behavior.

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
