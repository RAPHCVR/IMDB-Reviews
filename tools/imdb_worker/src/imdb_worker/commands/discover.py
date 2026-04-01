from __future__ import annotations

import urllib.parse
from argparse import Namespace

from imdb_worker.events import EventWriter
from imdb_worker.http import ImdbClient
from imdb_worker.models import CommandResult


def run_discover(args: Namespace, _database, client: ImdbClient, writer: EventWriter) -> CommandResult:
    writer.started("Searching IMDb suggestions", {"query": args.query, "limit": args.limit})
    first_letter = args.query[0].lower() if args.query else "a"
    safe_query = urllib.parse.quote(args.query)
    data = client.get_json(
        f"https://v3.sg.media-imdb.com/suggestion/{first_letter}/{safe_query}.json",
        params={"includeVideos": "1"},
        fixture_key=f"discover__{_sanitize_key(args.query)}",
    )
    results = []
    for item in data.get("d", [])[: args.limit]:
        item_id = item.get("id", "")
        if not item_id.startswith(("tt", "nm")):
            continue

        results.append(
            {
                "id": item_id,
                "name": item.get("l", "Unknown"),
                "type": "Person" if item_id.startswith("nm") else "Title",
                "year": item.get("y"),
                "description": item.get("s"),
                "rank": item.get("rank", 0),
                "image_url": (item.get("i") or {}).get("imageUrl"),
            }
        )

    writer.completed("IMDb suggestions retrieved", {"result_count": len(results), "results": results})
    return CommandResult("IMDb suggestions retrieved", {"result_count": len(results), "results": results})


def _sanitize_key(value: str) -> str:
    return "".join(char.lower() if char.isalnum() else "_" for char in value).strip("_") or "query"
