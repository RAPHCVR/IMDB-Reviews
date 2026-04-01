from __future__ import annotations

import argparse
from pathlib import Path

from imdb_worker.commands import (
    run_advanced_search,
    run_discover,
    run_sync_chart,
    run_sync_list,
    run_sync_reviews,
    run_sync_title,
)
from imdb_worker.database import WorkerDatabase
from imdb_worker.events import EventWriter
from imdb_worker.http import ImdbClient
from imdb_worker.models import WorkerContext


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description="IMDb worker for ImdbAiDesktop")
    parser.add_argument("--json", action="store_true", help="Emit structured NDJSON events")
    parser.add_argument("--db", required=True, help="SQLite database path")
    parser.add_argument("--locale", default="en-US")
    parser.add_argument("--country", default="US")
    parser.add_argument("--timeout", type=int, default=30)
    parser.add_argument("--delay-ms", type=int, default=200)
    parser.add_argument("--max-concurrent", type=int, default=1)

    subparsers = parser.add_subparsers(dest="command", required=True)

    sync_chart = subparsers.add_parser("sync-chart", help="Sync a chart into the local library")
    sync_chart.add_argument("--chart", choices=["top", "toptv", "bottom", "moviemeter", "tvmeter"], default="top")
    sync_chart.add_argument("--limit", type=int, default=25)

    sync_list = subparsers.add_parser("sync-list", help="Sync an IMDb list into the local library")
    sync_list.add_argument("--list-id", required=True)
    sync_list.add_argument("--limit", type=int)

    discover = subparsers.add_parser("discover", help="Search IMDb suggestions")
    discover.add_argument("--query", required=True)
    discover.add_argument("--limit", type=int, default=10)

    advanced = subparsers.add_parser("advanced-search", help="Run advanced title search")
    advanced.add_argument("--query")
    advanced.add_argument("--genre")
    advanced.add_argument("--min-year", type=int)
    advanced.add_argument("--max-year", type=int)
    advanced.add_argument("--min-rating", type=float)
    advanced.add_argument("--max-rating", type=float)
    advanced.add_argument("--chart", choices=["top", "toptv", "bottom", "moviemeter", "tvmeter"])
    advanced.add_argument("--title-type")
    advanced.add_argument("--limit", type=int, default=25)

    sync_title = subparsers.add_parser("sync-title", help="Sync a single title")
    sync_title.add_argument("--title-id", required=True)

    sync_reviews = subparsers.add_parser("sync-reviews", help="Sync reviews for a title")
    sync_reviews.add_argument("--title-id", required=True)
    sync_reviews.add_argument("--max-pages", type=int, default=2)
    sync_reviews.add_argument("--sort-by", default="HELPFULNESS_SCORE")
    sync_reviews.add_argument("--sort-order", default="DESC", choices=["ASC", "DESC"])
    sync_reviews.add_argument("--resume", action="store_true")
    sync_reviews.add_argument("--merge", action="store_true")

    subparsers.add_parser("db-doctor", help="Validate database schema and counts")
    return parser


def main() -> int:
    parser = build_parser()
    args = parser.parse_args()
    writer = EventWriter(json_output=args.json)
    context = WorkerContext(
        db_path=Path(args.db),
        json_output=args.json,
        locale=args.locale,
        country=args.country,
        timeout=args.timeout,
        delay_ms=args.delay_ms,
        max_concurrent=args.max_concurrent,
    )

    database = WorkerDatabase(context.db_path)
    database.ensure_schema()
    client = ImdbClient(context)

    try:
        if args.command == "sync-chart":
            run_sync_chart(args, database, client, writer)
        elif args.command == "sync-list":
            run_sync_list(args, database, client, writer)
        elif args.command == "discover":
            run_discover(args, database, client, writer)
        elif args.command == "advanced-search":
            run_advanced_search(args, database, client, writer)
        elif args.command == "sync-title":
            run_sync_title(args, database, client, writer)
        elif args.command == "sync-reviews":
            run_sync_reviews(args, database, client, writer)
        elif args.command == "db-doctor":
            payload = {"db_path": str(context.db_path), **database.counts()}
            writer.completed("Database schema verified", payload)
        else:
            parser.error(f"Unsupported command: {args.command}")
    except Exception as exc:  # noqa: BLE001
        detail = str(exc) or "Worker command failed"
        writer.failed(detail, {"error": detail}, code=type(exc).__name__)
        return 1
    finally:
        database.close()

    return 0
