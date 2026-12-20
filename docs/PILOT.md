# Hardware validation

For installation, follow the [illustrated guide](SETUP.md). To reproduce these checks, use a spare Windows x64 PC and disposable guests. [Build the package](DEVELOPMENT.md), compare its digest after transfer and extract to a new folder. Keep raw test output, credentials and exported VMs private.

## Beta 1 package

The clean build passed 26 .NET tests, both Windows PowerShell suites and eight Python policy tests. The dependency audit reported no known vulnerable packages. The three catalog download endpoints returned the expected byte lengths.

The same ZIP passed host checks on two Windows PCs. On a machine without the Aura SDK or configured OpenRGB, both lighting probes returned unavailable and the next host check still reported ready. On the other PC, the app opened all five Linux setup pages against the live inventory and found 25 logical Aura lights and two OpenRGB peripherals. Switching providers preserved the saved exclusion.

The full installation, guest recovery and physical sign-out checks below used earlier builds. The final package checks did not repeat a Windows restart, reinstall a guest or exercise additional motherboard families. The lighting tests cover an OpenRGB-only provider choice in software. Physical coverage of that configuration remains open.

## Pilot results

Revision `e056990` passed 24 .NET tests, both Windows PowerShell suites and eight Python policy tests from a clean source archive. The second PC ran the self-contained package after a ZIP digest check. Earlier builds also passed the PowerShell suites on that PC.

The install and sign-out tests used builds through `7acc6c0`. Build `fe6405a` included the Aura worker and upgrade fixes. We used a physical Windows PC with Hyper-V, Generation 2 guests, Secure Boot and the Default Switch. We called the same setup actions and functions as the app. Test-only installer answers supplied a Linux administrator and SSH key. The package does not include those answers. Entering every installer setting by hand remains untested.

| Check | Result | Observations |
| --- | --- | --- |
| Host discovery | Passed | Compared memory, networks and fixed drive space with Windows. HWM reported missing Hyper-V, then detected it after activation. A failed folder check recovered and a neighboring file stayed intact. |
| Linux setup | Passed | Opened all five pages in the package with managed and unmanaged VMs present. Verified guest counts against Hyper-V. The regression test covers missing memory targets in Windows PowerShell. |
| Windows service | Passed | Verified LocalService, automatic startup, event reporting, removal and upgrade with an existing pairing. |
| Ubuntu Server 24.04.5 LTS | Passed | Changed both suggested memory settings. Installed, detached the ISO, started from disk and verified the guest. A new DHCP lease after reboot exposed a reconnect issue. The updated service found the enrolled guest and verified its boot and policy. |
| Fedora Server 45 netinst (1.4) | Passed | Installed and booted from disk. After a guest reboot, pinned SSH, the policy timer and signed-in limits recovered. |
| Debian 13.8 netinst | Passed | Booted without the ISO. The service recovered after the guest restarted on a different DHCP lease. We confirmed the new boot ID, pinned SSH, live limits and active timer. |
| Custom ISO | Passed with Fedora media | All three images passed media selection. HWM rejected an incorrect digest before creating a VM or folder. A separate Fedora Server 45 netinst (1.4) installation passed disk boot, pairing and guest reboot checks. |
| Enrollment | Passed on all three distributions | A mismatched fingerprint failed before registration. The console fingerprint worked, and a second attachment was refused. |
| Existing VM and copy | Passed | Interrupted setup after recording the destination, before import. A retry imported the powered-off export with a new ID and separate disks. A second retry returned the same copy. Source and marker hashes matched. Attaching the registered copy kept its ID. |
| Windows priority | Passed under light load | Signing out restored the original CPU and memory limits. After sign-in the service restored the two-core quota and 2 GiB pressure threshold. Earlier emulation checks covered systemd reloads and missed renewals. |
| Lighting | Passed on tested hardware | The operator confirmed the case stayed dark. Both peripherals went dark at sign-out and only the enabled device returned to its saved color. **Identify next** skipped the excluded device and restored the profile. Individual case LED positions remain unmapped. |
| Unattended startup | Hosting passed, Aura needed recovery | Ubuntu started and served requests over SSH before the first Windows sign-in. The operator confirmed all lights were dark, then only the enabled peripheral lit up. The ASUS service had failed, so the dark case alone did not prove software control. |

### Startup and recovery

The first restart restored a locked Windows desktop. We could not count it as an unattended boot. Ubuntu booted and answered the workload check, but a native failure while applying Aura settings terminated the Windows service. We moved Aura into a separate process and deferred hardware access during startup. In a follow-up test, stopping only the Aura worker left the guest controller running with the same process ID. The replacement worker reapplied the saved lighting within 31 seconds.

For the second restart we signed out first. With build `be0675f` the controller verified Ubuntu about 35 seconds after Windows booted, 89 seconds before the first desktop login. A separate SSH session verified the guest's new boot ID, active timer and original service limits. A temporary boot service running the test workload answered `ready` before and after login. Windows priority returned with the two-core quota and 2 GiB pressure threshold. We removed the temporary boot service after verification.

OpenRGB applied blackout and restored the desktop color. The ASUS lighting service crashed before HWM first called Aura. Subsequent calls crashed only the isolated worker. Hosting continued while we started the vendor service manually and HWM reapplied the case profile.

We tested the lighting changes separately while signed in. On the first retry, Windows reported the vendor service running before it could accept SDK calls. A later trial stalled until we restarted HWM. The updated worker checks the vendor process age and exits if the SDK blocks the control loop. In an isolated test with a simulated blocking call, the worker exited after 120 seconds.

With `e056990` we started HWM while the vendor service was stopped. The scanner returned an error, HWM logged the outage and Ubuntu stayed online. After we started the vendor service, the same worker applied the saved case profile in about 107 seconds. Both profile files retained their original hashes. We found no new application faults. This was a live service recovery test. The full Windows restart above used the earlier build.

### What the workload test measured

The Ubuntu copy ran a small service in `system.slice` during a real Windows sign-out and sign-in. All 130 checks over 13 minutes succeeded, including 14 in Server Mode. The guest boot ID stayed constant. Assigned memory stayed at the 2 GiB minimum before sign-out and through the first two minutes back on the desktop. The test verified both policy changes. It did not demonstrate how quickly Hyper-V reclaims memory from a busy guest.

In a separate test with Windows priority active throughout, a temporary service allocated memory in 16 MiB steps for about 70 seconds, then freed it. We set the test to pause allocations below 472 MiB of available guest memory and stop below 416 MiB. The largest allocation was 1,040 MiB. We checked the small service independently about every five seconds. All 34 probes passed with the same guest boot ID and no out-of-memory events in `system.slice`.

| Sample | Linux service memory | Hyper-V assigned RAM |
| --- | ---: | ---: |
| Start | 384 MiB | 2,048 MiB |
| Last sample under load | 1,299 MiB | 2,164 MiB |
| First sample after release | 331 MiB | 2,270 MiB |
| 96 seconds later | 331 MiB | 2,270 MiB |

We continued sampling the host every five seconds. About 4 minutes 15 seconds after we observed the release, Hyper-V reported 2,048 MiB again. The 2 GiB service threshold stayed in place during the workload. This run measured voluntary release while signed in. A busy VM can take longer to return RAM after sign-in.

A warm Windows file hash took a median of 302.1 ms before the workload and 304.6 ms during it, across seven runs per condition. Another guest was installing during this exercise. Treat these as a responsiveness check on one machine. Game performance and high Windows memory pressure remain unmeasured.

## Repeat the checks

### 1. Install one guest at a time

1. Enable Hyper-V and its management tools on the test machine. After Windows restarts, open HWM and choose **Check again**. Install the packaged service.
2. Choose a populated folder with a known marker file. Change the proposed target and maximum, create an Ubuntu VM, complete installation and boot with the ISO detached. Compare **Managed guests** with Hyper-V Manager.
3. In the VM console, read the address and SSH fingerprint. First try an incorrect fingerprint. Confirm that no pairing appears. Retry with the correct fingerprint and check that the VM appears once. Opt into automatic startup for the boot rehearsal.
4. Record the boot ID locally with `cat /proc/sys/kernel/random/boot_id`. Reboot only the guest. Check for a changed boot ID, a successful SSH login and a new Application event 103. Do this before installing server applications.
5. Repeat with Debian, Fedora and a compatible installer selected through **Custom ISO**. Record the exact versions tested. Leave unrelated VMs alone.

### 2. Check Windows priority and continuity

Use a standard, non-root SSH account with sudo. Copy [workload.py](../tests/workload.py) into its home directory. Run the following in the guest as that account. This creates a temporary service in the default system slice. It holds 48 MiB of test data, hashes it periodically and replies over a local socket for up to 15 minutes. It opens no network listener.

```sh
sudo systemd-run --unit=hwm-pilot --collect --uid="$(id -u)" --gid="$(id -g)" \
  -p RuntimeDirectory=hwm-pilot -p CPUQuota=25% -p MemoryMax=128M -p RuntimeMaxSec=15min \
  /usr/bin/python3 "$HOME/workload.py" serve
for attempt in $(seq 1 30); do
  test -S /run/hwm-pilot/status && break
  sleep 1
done
systemctl show hwm-pilot -p ControlGroup
python3 "$HOME/workload.py" check
```

From a second machine with an established SSH identity and a trusted host key, set `GUEST` locally to the SSH destination. Start this loop in a POSIX shell. Keep these readings private.

```sh
while true; do
  date -u
  ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=5 "$GUEST" \
    'python3 "$HOME/workload.py" check && cat /sys/fs/cgroup/system.slice/cpu.max /sys/fs/cgroup/system.slice/memory.high' || echo "probe failed"
  sleep 5
done
```

Record a baseline for a repeatable Windows task before starting the workload. For example, time `Measure-Command { Get-FileHash -LiteralPath $image }` three times on the same local ISO with a warm cache. Repeat under load. Record the median in each case. Check the assigned RAM before sign-out and after sign-in at 0, 30 and 120 seconds. A small load may leave the assignment unchanged. Do not infer a hard memory cap from the target.

Save work and sign out. Keep all Windows users signed out for at least a minute. Confirm that the guest stays available and returns to its original limits. Sign in and confirm that CPU and memory controls return, the same boot ID remains and each probe still succeeds. Check the application log for failed requests. Stop the loop with Ctrl+C and end the transient unit with `sudo systemctl stop hwm-pilot` if it is still running.

To check whether RAM actually returns to Windows, compare the guest's `/sys/fs/cgroup/system.slice/memory.current` with the host readings before and after the workload releases memory. These counters report bytes. In Windows PowerShell, set `$vm` to the test VM returned by `Get-VM` and run this for a single reading.

```powershell
Get-VM -Id $vm.Id | Select-Object MemoryMinimum, MemoryAssigned, MemoryDemand, MemoryMaximum
```

Use a workload you can stop independently of the service being probed. Record the first sample back at the minimum or how long you observed the VM above it. If the VM never grew, report that separately.

### 3. Test existing VMs and interruption

Attach an unpaired registered guest. Confirm that its ID stays unchanged. Separately, export a powered-off test guest to a clean folder. Hash the source files and the destination marker. Interrupt a copy into the populated destination and retry with the same paths. Check that the copied ID differs, the original export still passes Hyper-V compatibility checks, both hash sets match, and only the copy uses its new disk directory. Repeat the failed and successful pairing test on that copy. Verify one entry per guest.

### 4. Check lights and unattended startup

Identify the lights one selection at a time, name a group and mark one responding light **Always off**. Choose a visible color. Repeat the sign-out test under load. Check that all lights are dark while signed out, the chosen color returns on sign-in and the excluded light stays dark. Missing hardware means the relevant test remains unverified.

Finally, save work, sign out of Windows and use **Power → Restart** at the sign-in screen with only the intended test VM configured for automatic startup. A restart from the desktop can restore a locked session. Allow at least one minute for the Aura worker to start. From another machine verify SSH and the guest's normal persistent service before Windows sign-in. The transient workload is intentionally gone after a reboot. Sign in and check guest verification, limits and lighting together. Record failures separately from steps that could not be run.
