"""Check the extracted game without opening a camera or using the system Python path."""

import argparse
import hashlib
import json
import os
import socket
import subprocess
from pathlib import Path

CHECK_MODEL = """
import sys
from pathlib import Path
base=Path(sys.executable).parents[1]
for item in sys.path:
    if not Path(item).resolve().is_relative_to(base): raise RuntimeError(item)
import run, cv2, numpy, mediapipe, pygrabber, export_depth
from body_orientation import BodyOrientationTracker
from tracker import HandTracker
if run.DEFAULT_BRIDGE != base / 'Astra/AstraUnityBridge.exe':
    raise RuntimeError('Bridge resolution failed')
tracker=HandTracker()
tracker.close()
with BodyOrientationTracker() as pose:
    if not pose.available:
        raise RuntimeError("Packaged pose model could not be opened")
print("Both packaged tracking models opened successfully.")
"""


def verify(root):
    for line in (root / "SHA256SUMS").read_text(encoding="utf-8").splitlines():
        digest, rel = line.split("  ", 1)
        file = (root / rel).resolve()
        if not file.is_relative_to(root) or hashlib.sha256(file.read_bytes()).hexdigest() != digest:
            raise ValueError("Failed integrity check: " + rel)
    print("Manifest OK", flush=True)
    env = {
        k: v
        for k, v in os.environ.items()
        if not k.upper().startswith(("DOLLFIGHT", "ASTRA", "PYTHON", "VIRTUAL_ENV", "UV_"))
    }
    env["PATH"] = os.environ["SystemRoot"] + ";" + os.environ["SystemRoot"] + "/System32"
    env["PYTHONHOME"] = "Z:/nonexistent"
    runtime = root / "Runtime"
    py = runtime / "Python/python.exe"
    subprocess.run([py, "-B", "-c", CHECK_MODEL], cwd=root, env=env, check=True, timeout=60)
    subprocess.run(
        [py, "-B", runtime / "Tracking/run.py", "--help"],
        cwd=root,
        env=env,
        stdout=subprocess.DEVNULL,
        check=True,
        timeout=60,
    )
    # An ephemeral loopback socket prevents traffic from reaching an active game.
    bridge = runtime / "Astra/AstraUnityBridge.exe"
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as listener:
        listener.bind(("127.0.0.1", 0))
        listener.settimeout(5)
        cmd = [
            bridge,
            "--simulate",
            "--host",
            "127.0.0.1",
            "--port",
            str(listener.getsockname()[1]),
            "--frames",
            "6",
            "--warmup",
            "0",
        ]
        with subprocess.Popen(
            cmd,
            cwd=bridge.parent,
            env=env,
            stdin=subprocess.PIPE,
            creationflags=subprocess.CREATE_NO_WINDOW,
        ) as process:
            try:
                frames = [json.loads(listener.recv(65535)) for _ in range(6)]
                if not all(f["simulated"] for f in frames) or process.wait(8) != 0:
                    raise RuntimeError("Unexpected native bridge output")
            finally:
                if process.poll() is None:
                    process.kill()
    print("Native bridge OK, six simulated frames received.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    verify(parser.parse_args().root.resolve())
