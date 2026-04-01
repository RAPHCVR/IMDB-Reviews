from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
from typing import Any


JsonDict = dict[str, Any]


@dataclass(slots=True)
class WorkerContext:
    db_path: Path
    json_output: bool
    locale: str
    country: str
    timeout: int
    delay_ms: int
    max_concurrent: int


@dataclass(slots=True)
class CommandResult:
    message: str
    data: JsonDict
