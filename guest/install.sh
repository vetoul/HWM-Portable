#!/bin/bash
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"

account=hwm-guest
home=/home/hwm-guest
config=/etc/hwm-portable
helper=/usr/local/libexec/hwm-policy
rule=/etc/sudoers.d/hwm-portable
timer=hwm-portable.timer

fail() { echo "$1" >&2; exit 1; }
[[ $EUID == 0 ]] || fail 'Run as root.'
for tool in systemctl findmnt visudo ssh-keygen python3; do
    command -v "$tool" >/dev/null || fail "Missing prerequisite: $tool"
done
[[ -d /run/systemd/system && -e /sys/fs/cgroup/cgroup.controllers ]] || fail 'Requires systemd with cgroup v2.'
case "$(findmnt -n -o FSTYPE /)" in
    overlay|squashfs|tmpfs|iso9660) fail 'Boot the installed system first.' ;;
esac

if [[ $1 == remove ]]; then
    [[ -f $config/installed ]] || fail 'No managed installation.'
    systemctl stop "$timer"
    "$helper" restore
    systemctl disable "$timer"
    rm -f -- "$rule" "$home/.ssh/authorized_keys" "$helper" "$config/limits.json" "$config/installed" "$config/rule"
    rm -f -- /etc/systemd/system/hwm-portable.{timer,service} /run/hwm-portable/{lock,state.json}
    systemctl daemon-reload
    userdel "$account"
    rmdir "$home/.ssh" "$home" "$config" 2>/dev/null || true
    exit 0
fi

[[ $1 == install && $2 =~ ^[0-9]{4,7}$ && $3 =~ ^[0-9]{2,5}$ && $4 =~ ^[0-9a-f]{32}$ ]] || fail 'Invalid parameters.'
(( $2 >= 1024 && $3 >= 50 )) || fail 'Invalid resource limits.'
[[ $(wc -l < operator.pub) == 1 ]] && grep -Eq '^ssh-ed25519 [A-Za-z0-9+/=]+( hwm)?$' operator.pub || fail 'Invalid key.'
ssh-keygen -l -f operator.pub >/dev/null

if [[ ! -f $config/installed ]]; then
    ! id "$account" >/dev/null 2>&1 || fail 'Account already in use.'
    for path in "$home" "$config" "$rule" "$helper" /etc/systemd/system/hwm-portable.{service,timer}; do
        [[ ! -e $path && ! -L $path ]] || fail 'An unmanaged installation already exists.'
    done
    install -d -m 0700 "$config"
    useradd -r -M -d "$home" -s /bin/sh -p '*' "$account"
    echo "$4" > "$config/installed"
elif [[ $(cat "$config/installed") != "$4" ]]; then
    fail 'Already paired with another installation. Remove the old pairing from the guest first.'
fi

install -d -m 0755 "$home" "$home/.ssh"
install -D -m 0755 policy.py "$helper"
printf '{"TargetMiB":%d,"CpuPercent":%d,"Enrollment":"%s"}\n' "$2" "$3" "$4" > "$config/limits.json"
printf '%s ALL=(root) NOPASSWD: %s desktop, %s server\n' "$account" "$helper" "$helper" > "$config/rule"
visudo -cf "$config/rule"
install -m 0440 "$config/rule" "$rule"
printf 'restrict,command="sudo -n %s \\"$SSH_ORIGINAL_COMMAND\\"" %s\n' "$helper" "$(cat operator.pub)" > "$home/.ssh/authorized_keys"
chmod 0644 "$home/.ssh/authorized_keys"
if command -v restorecon >/dev/null; then restorecon -R "$home" "$helper" "$rule"; fi

cat > /etc/systemd/system/hwm-portable.service <<'UNIT'
[Unit]
Description=Restore the signed-in service budget when the host stops checking in
[Service]
Type=oneshot
CPUWeight=100
MemoryAccounting=yes
ExecStart=/usr/local/libexec/hwm-policy expire
UNIT
cat > /etc/systemd/system/hwm-portable.timer <<'UNIT'
[Unit]
Description=Check the HWM Server Mode lease
[Timer]
OnBootSec=15s
OnUnitActiveSec=30s
AccuracySec=1s
[Install]
WantedBy=timers.target
UNIT
chmod 0644 /etc/systemd/system/hwm-portable.{timer,service}
systemctl daemon-reload
systemctl enable --now "$timer"
systemctl start hwm-portable.service
"$helper" desktop >/dev/null
echo 'Linux budget applied and read back.'
