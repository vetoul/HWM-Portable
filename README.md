# HWM Portable

Run a Linux server on the Windows PC you already use for work or gaming. Hybrid Workstation Manager gives Windows priority while you’re signed in. Sign out and your Linux services get more CPU and memory headroom without restarting the VM.

**[Download for Windows x64](https://github.com/vetoul/HWM-Portable/releases/download/v0.1.0-beta.1/HWM-Portable-0.1.0-beta.1-win-x64.zip)** · [Release notes and checksum](https://github.com/vetoul/HWM-Portable/releases/tag/v0.1.0-beta.1) · [Illustrated setup](docs/SETUP.md) · [Watch the 72-second walkthrough](https://github.com/vetoul/HWM-Portable/releases/download/v0.1.0-beta.1/HWM-Portable-Setup.mp4)

[![Watch the setup guide. HWM Portable shows Hyper-V readiness, memory, network and storage on an example PC.](docs/images/overview.jpg)](https://github.com/vetoul/HWM-Portable/releases/download/v0.1.0-beta.1/HWM-Portable-Setup.mp4)

## Start here

The **0.1.0 Beta 1** ZIP includes the Windows app, .NET runtime, setup scripts and Linux helper. No development tools are needed. The workstation check is read-only. Linux setup and lighting management require administrator access.

1. [Verify the ZIP](docs/SETUP.md#download-and-verify), unblock it in Properties and extract **all** files to a new folder. Open **Hwm.exe**.
2. Check Hyper-V, choose where to store the VM and open **Set up Linux**.
3. Follow the path that fits. HWM adds the guest only after it verifies the SSH identity and live resource limits.

| You have | Start with |
| --- | --- |
| An empty folder on a fixed drive | [Install Ubuntu Server LTS, Debian stable, Fedora Server or a compatible ISO](docs/SETUP.md#create-a-vm) |
| A Linux VM already registered in Hyper-V | [Attach it in place](docs/SETUP.md#attach-a-running-vm) |
| A full Hyper-V export | [Make a copy with a new VM ID and separate disks](docs/SETUP.md#copy-an-export) |
| A verified guest | [Check its budget and choose when it starts](docs/SETUP.md#confirm-the-result) |

## How it works

| Windows session | What happens to Linux services |
| --- | --- |
| Signed in, including a locked screen | Standard system services share a CPU quota and a soft memory target. A busy VM may keep more RAM until it can release it. |
| Signed out for 15 seconds | HWM requests Server Mode. Services regain their previous limits within the VM’s existing CPU and memory allocation. |
| Host controller unreachable | The guest timer restores Windows priority after about two minutes. |

Leave the PC **awake** to keep serving. Setup can start a VM before Windows sign-in if you opt in. HWM leaves your Windows sleep settings alone. You choose and install your own server software.

## Compatibility

- **Windows** · x64 with Hyper-V, its PowerShell module, Virtual Machine Connection and OpenSSH Client. New VMs require at least 8 GiB of installed RAM, a virtual switch and available space on a fixed NTFS or ReFS drive.
- **Linux** · A running systemd guest with cgroup v2, Python 3, SSH/SFTP and a sudo account. See the [tested installations and hardware](docs/PILOT.md).
- **Optional lighting** · [Identify supported lights, set a color and keep exceptions dark](docs/LIGHTING.md). Case control uses the ASUS Aura SDK. Selected USB keyboards and mice can use OpenRGB independently. Hosting works without either provider.

## Support and development

[Operating guide and recovery](docs/OPERATIONS.md) · [Build and test](docs/DEVELOPMENT.md) · [Report a problem](https://github.com/vetoul/HWM-Portable/issues)

Include the app version, steps to reproduce and expected behavior. Keep credentials, addresses, device names, local paths, raw logs and unredacted screenshots out of public reports.

HWM Portable is the public edition of the personal WindowsServerMode project. It discovers your workstation and uses the settings you choose during setup.
