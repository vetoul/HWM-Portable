#!/usr/bin/python3 -I
"""Apply the workstation budget to system services without restarting them."""

import json
from pathlib import Path
import sys
import time

SLICE = Path("/sys/fs/cgroup/system.slice")
RUN = Path("/run/hwm-portable")
CONFIG = Path("/etc/hwm-portable/limits.json")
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


def apply(folder, state_file, action, config, now):
    current = read_limits(folder)
    state = json.loads(state_file.read_text()) if state_file.exists() else {
        "original": current, "last": current, "lease": 0
    }
    if tuple(state["last"]) != current:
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

    if current != desired:
        try:
            for name, value in zip(("cpu.max", "memory.high"), desired):
                (folder / name).write_text(value)
            if read_limits(folder) != desired:
                raise RuntimeError("Policy readback failed")
        except Exception:
            for name, value in zip(("cpu.max", "memory.high"), current):
                (folder / name).write_text(value)
            raise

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
        cpu, high = apply(SLICE, RUN / "state.json", action, config, time.monotonic())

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
