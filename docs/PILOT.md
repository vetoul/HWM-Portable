# Second-PC pilot

Use a spare Windows x64 PC and disposable test guests. Build with the [README](../README.md) instructions, compare the ZIP digest after transfer and extract to a new folder. Keep the test log local. Share only the source revision, public media versions, test outcomes and a short explanation of any gaps. Never attach raw logs, screenshots of setup, SSH material or exported VM files.

## Evidence so far

The candidate built from revision `f8b1cf4` passed 15 .NET tests, two Windows PowerShell suites and eight Python policy tests. The build came from a clean source archive. The second PC ran the self-contained package without a development kit and passed both PowerShell suites. All nine extracted files matched their build hashes. A separate read-only check matched all 41 Hyper-V calls to parameter sets in the Windows PowerShell module.

The guest and lighting checks below used the same executable and helper files as this candidate. Only the import script changed in the package since `a1526a4`.

Hyper-V was unavailable on the second PC. To exercise Linux integration independently, we ran disposable Ubuntu 24.04, Debian 13 and Fedora 45 cloud images under software emulation with isolated networking. We tested the Windows pairing functions and installed service directly. These checks bypassed the Hyper-V wizard, installer media and virtual switch.

| Check | Result | Evidence or remaining work |
| --- | --- | --- |
| Host discovery | Passed | Compared memory, networks and fixed drive space with Windows. A failed folder check recovered and a neighboring file stayed intact. Missing Hyper-V was reported. |
| Windows service | Passed | Checked automatic startup configuration, LocalService identity, signed-in state and event reporting. Earlier builds also passed repeat install and removal. |
| Installation media | Passed | Checked SHA-256 and size on the second PC for Ubuntu Server 24.04.5 LTS, Debian 13.8 netinst and Fedora Server 45 netinst (1.4). Each image passed custom ISO selection. |
| Guest enrollment | Partial | HWM rejected an incorrect fingerprint for each guest, then accepted the Ed25519 fingerprint from its console. We checked restricted access, live limits, memory readings and duplicate rejection. |
| Guest restart | Passed in emulation | The Windows service detected a changed boot ID and recovered after each guest reboot. The Linux timer came back enabled and active. The candidate service also reconnected to an existing Debian pairing after an upgrade. |
| Resource policy | Partial | Each guest retained the signed-in limits across a systemd reload and restored its original limits on request. Debian reapplied the signed-in budget 108 seconds after its last Server Mode request. |
| Workload continuity | Partial | All 12 probes succeeded as Ubuntu changed budgets in both directions with the same boot ID. We requested those changes directly. A real Windows session change, Hyper-V memory reclaim and the combined performance test remain open. |
| Existing VM and copy | Partial | Simulated interruptions before and after registration. Retries preserved partial files, the export and its neighbors. HWM rejected an external disk, an external parent and a circular chain. Live Hyper-V attachment and import remain unverified. |
| Lighting | Partial | The packaged scan detected Aura lights. The provider accepted an identification request and returned control. Physical results and sign-out behavior need visual confirmation. |
| Combined rehearsal | Unverified | Hyper-V is still required for the live scenarios below. |

## Run the remaining checks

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

### 3. Test existing VMs and interruption

Attach an unpaired registered guest. Confirm that its ID stays unchanged. Separately, export a powered-off test guest to a clean folder. Hash the source files and the destination marker. Interrupt a copy into the populated destination and retry with the same paths. Check that the copied ID differs, the original export still passes Hyper-V compatibility checks, both hash sets match, and only the copy uses its new disk directory. Repeat the failed and successful pairing test on that copy. Verify one entry per guest.

### 4. Check lights and unattended startup

Identify the lights one selection at a time, name a group and mark one responding light **Always off**. Choose a visible color. Repeat the sign-out test under load. Check that all lights are dark while signed out, the chosen color returns on sign-in and the excluded light stays dark. Missing hardware means the relevant test remains unverified.

Finally, save work and restart Windows with the test VM configured for automatic startup. From another machine verify SSH and the guest's normal persistent service before Windows sign-in. The transient workload is intentionally gone after a reboot. Sign in and check guest verification, limits and lighting together. Record failures separately from steps that could not be run.
