#!/usr/bin/python3 -I
"""Apply the workstation budget to system services without restarting them."""

import json
from pathlib import Path
import subprocess
import sys
import time

SLICE = Path("/sys/fs/cgroup/system.slice")
RUN = Path("/run/hwm-portable")
CONFIG = Path("/etc/hwm-portable/limits.json")
DROP_IN = Path("/run/systemd/system/system.slice.d/90-hwm-portable.conf")
LEASE_SECONDS = 90


def limits(cpu, memory, target_mib, percent):
    """Honor tighter limits already set by the administrator."""
    quota, period = cpu.split()
    budget = int(period) * percent // 100
    high = target_mib * 1024 * 1024
    if quota != "max":
        budget = min(budget, int(quota))
    if memory != "max":
        high = min(high, int(memory))
    return f"{budget} {period}", str(high)


def read_limits(folder):
    return tuple((folder / name).read_text().strip() for name in ("cpu.max", "memory.high"))


def render(original, desired, percent):
    lines = ["[Slice]"]
    if original[0] != desired[0]:
        lines.append(f"CPUQuota={percent}%")
    if original[1] != desired[1]:
        lines.append(f"MemoryHigh={desired[1]}")
    return "\n".join(lines) + "\n" if len(lines) > 1 else None


def replace_drop_in(path, content):
    if content is None:
        path.unlink(missing_ok=True)
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(".tmp")
    tmp.write_text(content)
    tmp.chmod(0o644)
    tmp.replace(path)


def reload_units(folder, before, desired):
    subprocess.run(["systemctl", "daemon-reload"], check=True, timeout=25)
    # Some systemd versions load the new unit properties without updating a
    # running slice. Only finish writes whose live values are still ours.
    for name, old, new in zip(("cpu.max", "memory.high"), before, desired):
        path = folder / name
        if old != new and path.read_text().strip() == old:
            path.write_text(new)


def apply(folder, state_file, action, config, now, drop_in, reload):
    current = read_limits(folder)
    state = json.loads(state_file.read_text()) if state_file.exists() else {
        "original": current, "last": current, "lease": 0
    }
    previous = drop_in.read_text() if drop_in.exists() else None
    if previous != state.get("drop_in") or tuple(state["last"]) != current:
        raise RuntimeError("The system slice changed outside HWM")
    original = tuple(state["original"])
    if action == "expire" and now < state["lease"]:
        return current
    if action == "desktop" or action == "expire":
        desired = limits(*original, config["TargetMiB"], config["CpuPercent"])
    elif action in ("server", "restore"):
        desired = original
    else:
        raise ValueError("Unsupported policy")

    # systemd owns system.slice. Direct cgroup writes disappear on unit reload.
    # Keep the budget in one runtime drop-in and leave other properties alone.
    content = render(original, desired, config["CpuPercent"])
    if previous != content:
        replace_drop_in(drop_in, content)
        try:
            reload(folder, current, desired)
            if read_limits(folder) != desired:
                raise RuntimeError("Policy readback failed")
        except Exception:
            replace_drop_in(drop_in, previous)
            reload(folder, desired, current)
            raise

    state["drop_in"] = content
    state["last"] = desired
    state["lease"] = now + LEASE_SECONDS if action == "server" else 0
    tmp = state_file.with_suffix(".tmp")
    tmp.write_text(json.dumps(state))
    tmp.replace(state_file)
    return desired


def main(action):
    import fcntl

    config = json.loads(CONFIG.read_text())
    RUN.mkdir(mode=0o700, exist_ok=True)
    with (RUN / "lock").open("w") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        cpu, high = apply(SLICE, RUN / "state.json", action, config, time.monotonic(), DROP_IN, reload_units)

    if action in ("expire", "restore"):
        return
    memory = {}
    for line in Path("/proc/meminfo").read_text().splitlines():
        name, value = line.split(":", 1)
        if name in ("MemTotal", "MemAvailable"):
            memory[name] = int(value.split()[0]) // 1024
    print(json.dumps({
        "Enrollment": config["Enrollment"],
        "Boot": Path("/proc/sys/kernel/random/boot_id").read_text().strip(),
        "TotalMiB": memory["MemTotal"], "AvailableMiB": memory["MemAvailable"],
        "CpuMax": cpu, "MemoryHigh": high, "Mode": action
    }))


if __name__ == "__main__":
    main(sys.argv[1])
