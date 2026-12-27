#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
python3 - "$ROOT" <<'PY'
import json, sys
from pathlib import Path
root = Path(sys.argv[1])
failures = []
files = list((root / "contracts").rglob("*.json"))
for path in files:
    try:
        data = json.loads(path.read_text())
    except Exception as e:
        failures.append(f"{path}: invalid JSON: {e}")
        continue
    if path.parent.name in ("rest", "qmobile") and path.name != "capabilities.json":
        if "provenance" not in data:
            failures.append(f"{path}: missing provenance")
    for dc in data.get("dataClasses", []) if isinstance(data, dict) else []:
        if not dc.get("name"):
            failures.append(f"{path}: data class without a name")
for f in failures:
    print("contract-check:", f)
print(f"contract-check: checked {len(files)} JSON files, {len(failures)} problem(s)")
sys.exit(1 if failures else 0)
PY
