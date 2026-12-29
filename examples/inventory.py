"""Read a local AmberToolbox snapshot. Requires only Python's standard library."""
import json
from pathlib import Path
import subprocess
import sys

tool = Path(__file__).resolve().parents[1] / "dist" / "amber.exe"
proc = subprocess.run(
    [str(tool), "scan", "--section", "cpu,memory,gpu,devices", "--json"],
    capture_output=True, timeout=30, check=False
)
if not proc.stdout:
    raise SystemExit(f"AmberToolbox unavailable ({proc.returncode})")
result = json.loads(proc.stdout)
if result.get("schemaVersion") != "1":
    raise SystemExit("Unsupported schema")
if "error" in result:
    raise SystemExit(result["error"]["message"])
if proc.returncode not in (0, 1, 3):
    raise SystemExit(f"Unexpected exit code {proc.returncode}")
for key, section in result["sections"].items():
    if section["status"] != "ok":
        print(key, section["message"], file=sys.stderr)
    for device in section["items"]:
        print(key, device["name"], device["values"])
sys.exit(proc.returncode)
