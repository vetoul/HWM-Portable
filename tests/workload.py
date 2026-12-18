"""Small, bounded test service. Run as a transient systemd unit on a test guest."""

import hashlib
from pathlib import Path
import socket
import sys
import threading
import time


def exercise(page, deadline):
    while time.monotonic() < deadline:
        hashlib.sha256(page).digest()
        time.sleep(0.2)


def serve(listener, path):
    page = bytearray(48 * 1024 * 1024)
    for offset in range(0, len(page), 4096):
        page[offset] = 1
    deadline = time.monotonic() + 900
    # Keep CPU work out of the accept loop even on very slow guests.
    threading.Thread(target=exercise, args=(page, deadline), daemon=True).start()
    listener.bind(str(path))
    path.chmod(0o600)
    listener.listen(2)
    listener.settimeout(0.2)
    while time.monotonic() < deadline:
        try:
            connection, _ = listener.accept()
        except socket.timeout:
            continue
        with connection:
            try:
                connection.sendall(b"ready\n")
            except OSError:
                pass


def check(client, path):
    client.settimeout(3)
    client.connect(str(path))
    if client.makefile("rb").readline(16) != b"ready\n":
        raise SystemExit("Unexpected service response")
    print("ready")


if __name__ == "__main__":
    endpoint = Path("/run/hwm-pilot/status")
    with socket.socket(socket.AF_UNIX) as channel:
        if sys.argv[1:] == ["serve"]:
            serve(channel, endpoint)
        elif sys.argv[1:] == ["check"]:
            check(channel, endpoint)
        else:
            raise SystemExit("Choose serve or check")
