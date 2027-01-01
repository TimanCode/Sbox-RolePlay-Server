"""Mount the unpublished project before connecting. Target only our own client PIDs."""
import json
import os
from pathlib import Path
import subprocess as sp
import time

engine = Path(os.environ["FACEPUNCH_ENGINE"])
project = Path(__file__).resolve().parents[2] / "roleplay_server.sbproj"
cli = engine / "bin/managed/sbox-cli.exe"


def call(client, tool, **params):
    result = sp.run([cli, "--connect", str(client.pid), "--request-timeout", "5",
                     "--call", tool, json.dumps(params)], capture_output=True, timeout=12)
    return result.stdout.decode("utf8", errors="replace")


def wait_load(client, joined=False):
    deadline = time.monotonic() + 120
    while time.monotonic() < deadline and client.poll() is None:
        time.sleep(1)
        try:
            output = call(client, "read_console", filter="game.load", limit=8)
        except sp.TimeoutExpired:
            continue
        if any("game.load success local.roleplay_server" in line and (not joined or "join=" in line)
               for line in output.splitlines()):
            return
        if "game.load fail" in output:
            raise RuntimeError(output)
    raise RuntimeError(f"Client {client.pid} did not finish loading. See sbox.log")


if __name__ == "__main__":
    log = engine / "logs/sbox-server.log"
    for attempt in range(90):
        text = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
        if "RP PostgreSQL ready" in text and "Server started!" in text:
            break
        if "RP storage maintenance" in text:
            raise RuntimeError("Storage unavailable. Check the server console.")
        time.sleep(1)
    else:
        raise RuntimeError("Start StartServer.bat first.")
    for i in range(2):
        client = sp.Popen([engine / "sbox.exe", "-mcp", "-windowed", "-w", "960", "-h", "540",
                           "+game", project], cwd=engine)
        print(f"Loading client {i+1} ({client.pid})...")
        wait_load(client)
        call(client, "instance_console_command", command="connect local")
        wait_load(client, joined=True)
        print(f"Client {i+1} connected.")
