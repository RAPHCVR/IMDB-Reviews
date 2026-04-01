from __future__ import annotations

import json
import os
import time
from pathlib import Path
from typing import Any

import requests
from requests.adapters import HTTPAdapter

from imdb_worker.models import JsonDict, WorkerContext


class ImdbClient:
    def __init__(self, context: WorkerContext) -> None:
        self.context = context
        self.session = requests.Session()
        pool_size = max(1, context.max_concurrent)
        adapter = HTTPAdapter(pool_connections=pool_size, pool_maxsize=pool_size, max_retries=0)
        self.session.mount("https://", adapter)
        self.session.mount("http://", adapter)

    def graphql_post(
        self,
        operation_name: str,
        query: str,
        variables: JsonDict,
        fixture_key: str | None = None,
        base_url: str = "https://caching.graphql.imdb.com/",
    ) -> JsonDict:
        if fixture_key:
            fixture = self._load_fixture(fixture_key)
            if fixture is not None:
                return fixture

        payload = {
            "operationName": operation_name,
            "query": query,
            "variables": variables,
        }
        return self._request_json(
            "POST",
            base_url,
            headers=self._graphql_headers(),
            json_payload=payload,
        )

    def graphql_get(
        self,
        params: JsonDict,
        fixture_key: str | None = None,
        base_url: str = "https://caching.graphql.imdb.com/",
    ) -> JsonDict:
        if fixture_key:
            fixture = self._load_fixture(fixture_key)
            if fixture is not None:
                return fixture

        return self._request_json(
            "GET",
            base_url,
            headers=self._graphql_headers(),
            params=params,
        )

    def get_json(
        self,
        url: str,
        params: JsonDict | None = None,
        fixture_key: str | None = None,
    ) -> JsonDict:
        if fixture_key:
            fixture = self._load_fixture(fixture_key)
            if fixture is not None:
                return fixture

        return self._request_json(
            "GET",
            url,
            headers=self._suggestion_headers(),
            params=params,
        )

    def sleep_if_needed(self) -> None:
        if self.context.delay_ms > 0:
            time.sleep(self.context.delay_ms / 1000.0)

    def _request_json(
        self,
        method: str,
        url: str,
        headers: dict[str, str],
        params: JsonDict | None = None,
        json_payload: JsonDict | None = None,
    ) -> JsonDict:
        last_error: Exception | None = None
        for attempt in range(3):
            try:
                response = self.session.request(
                    method=method,
                    url=url,
                    headers=headers,
                    params=params,
                    json=json_payload,
                    timeout=self.context.timeout,
                )
                response.raise_for_status()
                data = response.json()
                if isinstance(data, dict) and data.get("errors"):
                    raise RuntimeError(json.dumps(data["errors"], ensure_ascii=False))
                self.sleep_if_needed()
                return data
            except Exception as exc:  # noqa: BLE001
                last_error = exc
                if attempt == 2:
                    break
                time.sleep(0.5 * (attempt + 1))

        raise RuntimeError(f"IMDb request failed: {last_error}") from last_error

    def _load_fixture(self, fixture_key: str) -> JsonDict | None:
        fixture_root = os.environ.get("IMDB_WORKER_FIXTURE_DIR")
        if not fixture_root:
            return None

        path = Path(fixture_root) / f"{fixture_key}.json"
        if not path.exists():
            return None

        return json.loads(path.read_text(encoding="utf-8"))

    def _graphql_headers(self) -> dict[str, str]:
        return {
            "accept": "application/graphql+json, application/json",
            "accept-language": f"{self.context.locale},en;q=0.9",
            "content-type": "application/json",
            "origin": "https://www.imdb.com",
            "referer": "https://www.imdb.com/",
            "user-agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/145.0.0.0 Safari/537.36",
            "x-imdb-client-name": "imdb-web-next-localized",
            "x-imdb-user-country": self.context.country,
            "x-imdb-user-language": self.context.locale,
        }

    def _suggestion_headers(self) -> dict[str, str]:
        return {
            "accept": "application/json, text/plain, */*",
            "accept-language": f"{self.context.locale},en;q=0.9",
            "origin": "https://m.imdb.com",
            "referer": "https://m.imdb.com/",
            "user-agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/145.0.0.0 Safari/537.36",
            "x-imdb-user-country": self.context.country,
            "x-imdb-user-language": self.context.locale,
        }
