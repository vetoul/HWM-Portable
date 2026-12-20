# Set up a Linux server

[Download Beta 1](https://github.com/vetoul/HWM-Portable/releases/tag/v0.1.0-beta.1) · [Watch the walkthrough](https://github.com/vetoul/HWM-Portable/releases/download/v0.1.0-beta.1/HWM-Portable-Setup.mp4) · [Lighting](LIGHTING.md) · [Troubleshooting](OPERATIONS.md#troubleshooting)

Start with a new Linux installation, a running Hyper-V VM or a full export. All three paths end with a verified guest. These images show the app with example values. Your drives, network, memory suggestions and VM IDs will differ.

## Download and verify

1. On the [release page](https://github.com/vetoul/HWM-Portable/releases/tag/v0.1.0-beta.1), download **HWM-Portable-0.1.0-beta.1-win-x64.zip** and its **.sha256** file to the same folder. GitHub’s automatic source archives are for development.
2. Open PowerShell in that folder and run the check below. Stop if the result is anything other than **True**.

```powershell
$zip = 'HWM-Portable-0.1.0-beta.1-win-x64.zip'
$expected = ((Get-Content -LiteralPath "$zip.sha256" -Raw) -split '\s+')[0]
(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -eq $expected
```

3. This build is unsigned. Check the repository and release before trusting the package. The checksum detects a mismatched download. If you trust it, right-click the **ZIP** and choose **Properties → Unblock → Apply** if shown. [Microsoft explains what unblocking changes](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/unblock-file?view=powershell-5.1).
4. Choose **Extract All** into a new local folder. Keep the scripts beside **Hwm.exe**. Open the app from that folder. The first check leaves Windows and your files unchanged.

## Check the workstation

![Workstation setup with callouts for Hyper-V readiness, storage selection and Set up Linux](images/home.png)

1. Wait for **Hyper-V is running**. If another message appears, follow it and choose **Check again**. Use a Windows x64 edition that supports [Hyper-V and its management tools](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/install-hyper-v). Install the [Windows OpenSSH Client](https://learn.microsoft.com/en-us/windows-server/administration/openssh/openssh_install_firstuse) if missing.
2. For a new VM or copy, choose an existing folder on a fixed NTFS or ReFS drive. Use a direct path without junctions or mount points. HWM leaves the physical drive layout alone.
3. Choose **Set up Linux** and approve the administrator prompt. You can also run `.\Setup-Linux.ps1` from an elevated Windows PowerShell window.

| Starting point | Next step |
| --- | --- |
| New Linux installation | [Create a VM](#create-a-vm) |
| Registered Linux VM | [Attach a running VM](#attach-a-running-vm) |
| Full Hyper-V export | [Copy an export](#copy-an-export) |
| Installer already finished | [Boot from disk](#boot-from-disk) |

## Create a VM

![Create a VM with installer, memory and disk, virtual switch and Create VM highlighted](images/create.png)

1. Enter a unique name. Choose **Ubuntu Server LTS**, **Debian stable** or **Fedora Server**. Leave the ISO field empty to download the catalog image or select the matching file. HWM checks the size and SHA-256 against the [installer catalog](../scripts/Installers.json). For **Custom ISO**, supply an x64 installer compatible with Generation 2 UEFI and Microsoft UEFI CA Secure Boot. Compare the displayed digest with the publisher’s checksum yourself before confirming.
2. Review the suggested sizes. A new VM needs at least 8 GiB installed on the PC. **Signed in** is a soft target for Linux system services. **VM maximum** is the guest ceiling in both modes. The disk grows as you use it, but setup checks for enough free space for the full disk, maximum RAM, 2 GiB reserve and any ISO download.
3. Select an existing virtual switch. The Default Switch worked in testing. Network installers need Internet access inside the VM. Confirm that Windows can reach the guest over SSH on the chosen network.
4. Choose **Create VM** and confirm the folder, switch and sizes. Wait for Virtual Machine Connection to open. During Linux installation, select the new virtual disk, create an administrator with sudo access and enable OpenSSH Server. Make sure Python 3 and SFTP are available. At the end, shut down Linux.

### Boot from disk

![Finish installation showing Refresh, an Off VM and Boot from disk](images/finish.png)

1. Open **Finish installation** and choose **Refresh** after shutdown. You can close setup and return to this step.
2. Match the VM and confirm its state is **Off**. Only pending HWM installations with the expected disk and installer can continue.
3. Select **Boot from disk**. HWM detaches the installer and starts the guest. Wait for Linux and SSH, then [attach the VM](#attach-a-running-vm).

## Copy an export

![Copy an export showing the full export folder, a separate storage folder and Copy export](images/copy.png)

1. Choose a trusted export of a powered-off VM. Select the folder containing both **Virtual Machines** and **Virtual Hard Disks**. A loose VHDX is insufficient.
2. Choose a separate destination outside the export and leave the source unchanged.
3. Choose **Copy export**. Hyper-V creates a VM with a new ID and separate disks. It stays off and disconnected. A new Hyper-V ID does not change the Linux identity inside the copy.
4. Use an isolated switch for the first boot if the original could also be online. Resolve duplicate addresses, machine identity, SSH host keys and any [inherited HWM pairing](OPERATIONS.md#remove-guest-integration) before joining a shared network. Select a switch and choose **Connect & start**. Continue with the running copy below.

If interrupted, retry with the same two folders. HWM checks the disk chain before reusing a registered copy. It leaves incomplete folders intact. Review them in Hyper-V Manager before cleaning up. If only verification failed, retry **Attach a VM** on the existing copy.

## Attach a running VM

A registered VM keeps its ID and disks. Back up an existing guest before installing the helper. Boot from the installed disk with all ISOs detached. The guest needs systemd, cgroup v2, Python 3, OpenSSH with SFTP and a working sudo account.

![Attach a VM showing Install service, the two console commands, SSH details and Verify and attach](images/service.png)

1. Open **Attach a VM**, select the correct running VM by ID and choose **Install service** if shown. This starts the automatic Windows service under LocalService. Wait for **HWM service running**.
2. In the **Linux VM console**, run both commands. Use the IPv4 address on the selected virtual switch. Copy the complete `SHA256:` fingerprint for the Ed25519 host key. Keep the contents of your key files out of the form.

```sh
ip -4 address
ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
```

3. Enter the address, SSH port (usually 22), administrator username and fingerprint. Leave the key field empty for default OpenSSH authentication or use **Choose key** to select your local SSH identity for setup. Confirm the signed-in target. Tick **Start this VM when Windows boots after verification** only if you want automatic startup. Leaving it clear preserves the existing Hyper-V setting.
4. Choose **Verify & attach**. Review the Linux changes and complete SSH and sudo prompts in the terminal. Several SSH connections can prompt separately. A fingerprint mismatch stops setup. Check the console again before retrying.

The helper installs a restricted account, sudo rule and systemd timer. The Windows service gets a separate key for policy requests. Your setup identity path stays out of the saved pairing. HWM verifies the guest boot, memory and live service limits before it adds the VM.

## Confirm the result

![Managed guests showing a running example, its service limits and the verified attachment message](images/managed.png)

1. Find the VM in **Managed guests**. Choose **Refresh** for a new reading.
2. Check assigned RAM, VM maximum, signed-in target, CPU quota and startup behavior. In this example, 4 GiB assigned, an 8 GiB maximum and a 2 GiB service target are all consistent. A 200% quota allows two CPU cores’ worth of work.
3. Confirm **verified and attached** after setup. You can now close the app and install your server software in Linux. To test Server Mode, save your work, leave the PC awake and sign out of all Windows desktops. Locking alone keeps Windows priority.

[Understand resource limits](OPERATIONS.md) · [Set up optional lighting](LIGHTING.md) · [Return to the overview](../README.md)
