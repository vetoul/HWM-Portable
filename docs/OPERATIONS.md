# Operating HWM Portable

[Setup](SETUP.md) · [Lighting](LIGHTING.md) · [Troubleshooting](#troubleshooting) · [Service removal](#upgrade-or-remove-hwm)

## Windows priority and Server Mode

The Windows service checks for a standard desktop every three seconds. Any signed-in desktop, including a locked session, keeps Windows priority. Closing the HWM window has no effect on hosting. **Save your work and sign out** to enter Server Mode. Leave Windows awake with power and networking available.

| Setting | Meaning |
| --- | --- |
| VM maximum | The Hyper-V memory ceiling remains in effect in both modes. Dynamic Memory can assign less. |
| Assigned memory | The current VM allocation. Linux can show a smaller usable amount. |
| Signed-in target | The guest uses `memory.high` to apply memory pressure to `system.slice`. Reclaim is best effort. A busy guest can exceed the target. |
| CPU quota | Standard services together get half the VM’s virtual CPU capacity while signed in. Four virtual CPUs give a 200% quota. |

The budget applies to each enrolled guest separately. Standard system services installed later share it. Interactive sessions, user services and workloads in other slices may fall outside it. Leave enough room for Windows when sizing multiple VMs.

After 15 seconds without a desktop, the controller asks Linux to restore the original service limits. It renews the request every 30 seconds. If communication stops, the Linux timer restores Windows priority within about two minutes. HWM stops writing on a conflicting external change.

The guest helper manages `/run/systemd/system/system.slice.d/90-hwm-portable.conf`. It reloads systemd after changing the file and verifies the live controls. Normal renewals skip that reload. Server Mode removes the temporary file.

## Boot and shutdown

**Start this VM when Windows boots after verification** opts into Hyper-V automatic startup. Review or change this later in **Hyper-V Manager → VM Settings → Automatic Start Action**. Choose **Nothing** for a test VM that should stay off. Shut it down normally from Linux to free its memory. A stopped VM can produce an expected guest warning in HWM.

Restarting Linux normally preserves the running VM. HWM checks the new boot and policy when SSH returns. Powering off the guest leaves it off until you start it or a configured Hyper-V startup action runs.

For an unattended boot test, sign out first, restart from the Windows sign-in screen and wait there. [Windows automatic restart sign-on](https://learn.microsoft.com/en-us/windows-server/identity/ad-ds/manage/component-updates/winlogon-automatic-restart-sign-on--arso-) can otherwise restore a locked desktop. HWM leaves that Windows setting alone.

## Manage the Windows service

Run service commands from the **extracted package** in elevated Windows PowerShell. When no execution policy is configured, the GUI uses RemoteSigned only for its setup process. For manual scripts on an unconfigured Windows client, use `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Service.ps1 Install` after [verifying the package](SETUP.md#download-and-verify). Respect any configured [PowerShell policies](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/about/about_execution_policies?view=powershell-5.1).

```powershell
.\Service.ps1 Install
Get-Service HwmPortable
```

The service copies the executable to Program Files, starts automatically as LocalService and checks host readiness once a minute. The UI and installer scripts stay in the extracted folder. Store them somewhere only trusted users can modify.

## Troubleshooting

Check **Event Viewer → Windows Logs → Application** and filter by **HwmPortable**. Events describe changes, so the newest event may predate your check.

| Event | What to check |
| --- | --- |
| 100 | Hyper-V readiness. Check the hypervisor, VM management service and PowerShell tools. |
| 101 | The controller requested a mode change. Check for another signed-in user if Server Mode never appears. |
| 102 | Guest checks failed or recovered. Check the VM state, network, SSH host key and policy timer. |
| 103 | HWM verified a guest boot and the workload policy. |
| 104 | [Lighting status and recovery](LIGHTING.md#if-the-case-stays-lit). |

**Setup cannot open.** Check the whole ZIP was unblocked before extraction and all files are present. Confirm the PowerShell policy allows trusted local scripts. Do not change a managed policy to run this package.

**Download or ISO verification fails.** A mirror may have replaced a release. Use a matching catalog ISO, wait for an updated catalog or use Custom ISO after verifying its digest with the publisher. If creation was interrupted, check Hyper-V Manager and the destination before retrying. HWM refuses a duplicate VM name or existing destination directory.

**SSH verification fails.** Compare the fingerprint in the VM console. Check the adapter, guest firewall, SSH port, sudo account and SFTP. Prefer a stable address or reservation. HWM can follow a changed lease when pairing recorded the sole adapter’s address against a matching Windows neighbor entry. That lookup still requires the original host key. Remote subnets and pairings without this information need a stable address.

**Guest limits look wrong.** Run the following in the guest. Check the active timer and compare the two controls before and after a full sign-out. Resolve competing limits before retrying.

```sh
systemctl is-active hwm-portable.timer
cat /sys/fs/cgroup/system.slice/cpu.max
cat /sys/fs/cgroup/system.slice/memory.high
```

## Upgrade or remove HWM

1. Keep the extracted package. If retiring lighting control, clear the profiles using **Use vendor control** and **Stop managing** while the service is still running.
2. From elevated Windows PowerShell in the package folder, run `.\Service.ps1 Remove`. If Windows still holds the executable open, wait for the worker to exit and retry. This disables the optional peripheral task. It preserves VMs, disks, pairings and saved profiles.
3. **For an upgrade**, extract the verified new ZIP into a new folder. Run `.\Service.ps1 Install` there. Re-enable [OpenRGB](LIGHTING.md#set-up-openrgb) if needed. Check **Managed guests** and the Application log. To roll back, remove the new service and reinstall your previous trusted build.
4. **For removal**, follow the Linux steps below for each guest. Restore your preferred Hyper-V startup action separately. Removing the Windows service alone leaves the guest timer active.

### Remove guest integration

A failed attachment can leave the helper installed. To undo it or remove a pairing inherited by a clone, copy `install.sh` from the verified package to a private folder in the intended guest, then run this inside that folder.

```sh
sudo bash install.sh remove
```

This restores the previous service limits and removes the HWM timer, helper, restricted account and sudo rule. For a clone, do this inside the isolated copy only. Leave the original guest and its Windows pairing intact.

There is no one-click detach in this version. For permanent removal, stop the controller before retiring the matching Windows pairing. Match the exact VM ID in Hyper-V with its folder under **Program Files → HWM Portable Guests**. That folder contains private credentials. Keep any retained copy in protected storage outside the pairing directory. Never share it or copy it into a new VM.
