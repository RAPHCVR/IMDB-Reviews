from __future__ import annotations

import json
import os
import subprocess
import sys
from pathlib import Path


TEST_ROOT = Path(__file__).resolve().parent
PROJECT_ROOT = TEST_ROOT.parent
SRC_ROOT = PROJECT_ROOT / "src"
FIXTURE_ROOT = TEST_ROOT / "fixtures"

if str(SRC_ROOT) not in sys.path:
    sys.path.insert(0, str(SRC_ROOT))


def run_cli(*args: str, db_path: Path) -> list[dict]:
    env = os.environ.copy()
    env["PYTHONPATH"] = str(SRC_ROOT) + os.pathsep + env.get("PYTHONPATH", "")
    env["IMDB_WORKER_FIXTURE_DIR"] = str(FIXTURE_ROOT)

    completed = subprocess.run(
        [sys.executable, "-m", "imdb_worker", "--json", "--db", str(db_path), *args],
        cwd=PROJECT_ROOT,
        env=env,
        capture_output=True,
        text=True,
        check=True,
    )

    return [json.loads(line) for line in completed.stdout.splitlines() if line.strip()]
