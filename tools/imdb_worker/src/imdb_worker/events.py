from __future__ import annotations

import json
from dataclasses import dataclass
from datetime import datetime, timezone
from typing import Any

from imdb_worker.models import JsonDict


@dataclass(slots=True)
class EventWriter:
    json_output: bool

    def emit(self, event: str, message: str, data: JsonDict | None = None, code: str | None = None) -> None:
        payload: dict[str, Any] = {
            "event": event,
            "timestamp": datetime.now(timezone.utc).isoformat(),
            "message": message,
        }
        if code:
            payload["code"] = code
        if data is not None:
            payload["data"] = data

        if self.json_output:
            print(json.dumps(payload, ensure_ascii=False))
        else:
            suffix = f" | {json.dumps(data, ensure_ascii=False)}" if data else ""
            print(f"[{event.upper()}] {message}{suffix}")

    def started(self, message: str, data: JsonDict | None = None) -> None:
        self.emit("started", message, data=data)

    def progress(self, message: str, data: JsonDict | None = None) -> None:
        self.emit("progress", message, data=data)

    def warning(self, message: str, data: JsonDict | None = None, code: str | None = None) -> None:
        self.emit("warning", message, data=data, code=code)

    def completed(self, message: str, data: JsonDict | None = None) -> None:
        self.emit("completed", message, data=data)

    def failed(self, message: str, data: JsonDict | None = None, code: str | None = None) -> None:
        self.emit("failed", message, data=data, code=code)
