"""Local-only s&box launcher and PostgreSQL queue consumer."""
import json
import os
from pathlib import Path
import secrets
import subprocess as sp
import sys
import time
import uuid

import psycopg
from psycopg.types.json import Jsonb

HOME = Path(os.environ["LOCALAPPDATA"]) / "RoleplayLocal"
PG = Path(os.getenv("RP_PG_BIN", r"C:\Program Files\PostgreSQL\16\bin"))
ENGINE = Path(os.environ["FACEPUNCH_ENGINE"])
PROJECT = Path(__file__).resolve().parents[2] / "roleplay_server.sbproj"
DATA = ENGINE / "data/local/roleplay_server"
QUEUE = DATA / "pgqueue"
PORT = 55432


def pg(program, *args, **kw):
    return sp.run([PG / (program + ".exe"), *args], check=True, **kw)


def cluster():
    db = HOME / "cluster"
    key = HOME / "password"
    if not (db / "PG_VERSION").exists():
        if db.exists() or key.exists():
            raise RuntimeError("Incomplete cluster. Check RoleplayLocal before continuing.")
        key.write_text(secrets.token_hex(32), encoding="ascii")
        pg("initdb", "-D", db, "-U", "rp_local", "--pwfile", key,
           "--auth=scram-sha-256", "--encoding=UTF8", "--locale=C")
        with (db / "postgresql.conf").open("a") as f:
            f.write(f"\nlisten_addresses = '127.0.0.1'\nport = {PORT}\n")
    if sp.run([PG / "pg_ctl.exe", "status", "-D", db], stdout=sp.DEVNULL).returncode:
        pg("pg_ctl", "start", "-w", "-D", db, "-l", HOME / "postgres.log")
    return dict(host="127.0.0.1", port=PORT, user="rp_local", password=key.read_text().strip(),
                dbname="postgres", connect_timeout=3)


def setup(c):
    if not c.execute("SELECT pg_try_advisory_lock(1428653)").fetchone()[0]:
        raise RuntimeError("Local RP server already running")
    c.execute("""
        CREATE TABLE IF NOT EXISTS rp_state (
            name text PRIMARY KEY, version bigint NOT NULL, payload jsonb NOT NULL);
        CREATE TABLE IF NOT EXISTS rp_inventory (
            kind text, id text, payload jsonb NOT NULL, PRIMARY KEY(kind,id));
        CREATE TABLE IF NOT EXISTS rp_audit (
            request uuid PRIMARY KEY, name text NOT NULL, version bigint NOT NULL,
            saved_at timestamptz NOT NULL DEFAULT now(), detail jsonb,
            UNIQUE(name,version));
    """)


def process(c, request, name, version, raw):
    if name == "archive":
        batch = json.loads(raw)
        with c.transaction():
            process(c, request, "registry", version, batch["Registry"])
            process(c, uuid.uuid5(request, "units"), "units", batch["UnitsVersion"], batch["Units"])
        return ""
    if name not in ("registry", "units", "admin", "migration/characters") and not name.startswith("character/"):
        raise ValueError("Invalid store")
    with c.transaction():
        if raw is not None:
            prior = c.execute("SELECT name,version FROM rp_audit WHERE request=%s", (request,)).fetchone()
            if prior:
                if prior != (name, version + 1):
                    raise ValueError("Request mismatch")
                return ""
        data = json.loads(raw) if raw is not None else None
        delta = name == "units" and data is not None and "InventoryDelta" in data
        query = ("SELECT version,NULL FROM rp_state WHERE name=%s FOR UPDATE" if delta else
                 "SELECT version,payload FROM rp_state WHERE name=%s FOR UPDATE")
        row = c.execute(query, (name,)).fetchone()
        current, previous = row or (0, None)
        if raw is None:
            head = c.execute("SELECT max(version) FROM rp_audit WHERE name=%s", (name,)).fetchone()[0] or 0
            if head != current:
                raise ValueError(f"Inconsistent PostgreSQL state for {name}. Restore the backup before restarting.")
            if name == "units" and previous:
                inventory = {"Bags": {}, "Ground": {}, "Freight": {}}
                for kind, key, payload in c.execute("SELECT kind,id,payload FROM rp_inventory"):
                    inventory[kind][key] = payload
                if any(unit["Container"] not in inventory["Bags"] for unit in previous["Units"].values()):
                    raise ValueError("Missing warehouse in PostgreSQL")
                previous["Data"]["Inventory"] = json.dumps(inventory, ensure_ascii=False)
            return str(current) + "\n" + (json.dumps(previous, ensure_ascii=False) if previous else "")
        if version != current:
            raise ValueError(f"Stale {name} revision {version}, expected {current}")
        detail = None
        if name == "units":
            changes = data["InventoryDelta"] if delta else data["Data"].pop("Inventory", None)
            if changes is not None:
                for kind, entries in json.loads(changes).items():
                    if kind not in ("Bags", "Freight", "Ground"):
                        raise ValueError("Unknown inventory kind")
                    for key, value in entries.items():
                        if value is None:
                            c.execute("DELETE FROM rp_inventory WHERE kind=%s AND id=%s", (kind, key))
                        else:
                            c.execute("""INSERT INTO rp_inventory VALUES (%s,%s,%s)
                                ON CONFLICT(kind,id) DO UPDATE SET payload=excluded.payload""",
                                      (kind, key, Jsonb(value)))
        if name in ("registry", "admin", "units"):
            field = "Changes" if name == "registry" else "History"
            history = data.get(field, [])
            if isinstance(history, list):
                detail = history[len((previous or {}).get(field, [])):]
        if delta:
            if not row:
                raise ValueError("Missing units state")
            c.execute("UPDATE rp_state SET version=version+1 WHERE name=%s", (name,))
        else:
            c.execute("""INSERT INTO rp_state VALUES (%s,%s,%s)
                ON CONFLICT(name) DO UPDATE SET version=excluded.version,payload=excluded.payload""",
                      (name, current + 1, Jsonb(data)))
        c.execute("INSERT INTO rp_audit(request,name,version,detail) VALUES (%s,%s,%s,%s)",
                  (request, name, current + 1, Jsonb(detail) if detail else None))
    return ""


def drain(c):
    for ready in sorted(QUEUE.glob("*.ready"), key=lambda p: p.stat().st_mtime_ns):
        body = ready.with_suffix(".request")
        if ready.with_suffix(".done").exists():
            ready.unlink()
            body.unlink(missing_ok=True)
            continue
        name, version, raw = body.read_bytes().decode("utf-8-sig").split("\n", 2)
        reply = process(c, uuid.UUID(ready.stem), name, int(version), raw or None)
        temp = ready.with_suffix(".tmp")
        temp.write_bytes(("ok\n" + reply).encode())
        temp.replace(ready.with_suffix(".done"))
        ready.unlink()
        body.unlink(missing_ok=True)


def main():
    QUEUE.mkdir(parents=True, exist_ok=True)
    opts = cluster()
    with psycopg.connect(**opts, autocommit=True) as c:
        setup(c)
        backups = HOME / "backups"
        backups.mkdir(exist_ok=True)
        path = backups / time.strftime("%Y%m%d-%H%M%S.dump")
        pg("pg_dump", "-Fc", "-f", path, "-h", opts["host"], "-p", str(PORT), "-U", opts["user"],
           "postgres", env=dict(os.environ, PGPASSWORD=opts["password"]))
        print("PostgreSQL ready. Backup:", path, flush=True)
        if "--check" in sys.argv:
            return
        drain(c)
        for stale in QUEUE.glob("*.done"):
            stale.unlink()
        server = sp.Popen([ENGINE / "sbox-server.exe", "+game", PROJECT, "+hostname", "RP Local",
                           "+net_allow_local", "1", "+rp_test_guests", "1"], cwd=ENGINE)
        while True:
            try:
                if c.closed:
                    c = psycopg.connect(**opts, autocommit=True)
                    setup(c)
                drain(c)
                if server.poll() is not None:
                    drain(c)
                    return server.returncode
                time.sleep(.003)
            except PermissionError:
                time.sleep(.01)
            except psycopg.OperationalError as error:
                print("PostgreSQL unavailable:", error, flush=True)
                c.close()
                time.sleep(2)


if __name__ == "__main__":
    sys.exit(main())
