# HWM Portable

> **Planning only.** Development of the public edition has not started. No source code, installer, or release is available yet.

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

Each milestone includes a planned test on a second PC. None have been run yet.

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

This repository will have its own development history and releases. Contributions should focus on one reviewable change at a time, explain why it matters, and describe how it was tested. Keep credentials, personal identifiers, and machine-specific settings out of commits and public test reports.
