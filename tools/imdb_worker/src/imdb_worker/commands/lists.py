from __future__ import annotations

import json
from argparse import Namespace
from concurrent.futures import ThreadPoolExecutor
from typing import Any

from imdb_worker.events import EventWriter
from imdb_worker.http import ImdbClient
from imdb_worker.models import CommandResult, WorkerContext

PERSISTED_QUERY_SHA256 = "40709e97940b0e987bf53a1be0d700d9e8486576e219aa5fff35c434e91db8c5"
PAGE_SIZE = 250


def run_sync_list(args: Namespace, database, client: ImdbClient, writer: EventWriter) -> CommandResult:
    writer.started("Syncing IMDb list", {"list_id": args.list_id, "limit": args.limit})

    first_page_size = min(args.limit or PAGE_SIZE, PAGE_SIZE)
    first_page = _fetch_list_page(client, args.list_id, first_page_size, 1)
    metadata = _extract_metadata(first_page, args.list_id)
    titles = _extract_titles(first_page)
    writer.progress("Fetched list page", {"count": len(titles), "page": 1})

    page_info = _extract_page_info(first_page)
    item_total = metadata.get("item_total")
    target_limit = args.limit or (item_total if isinstance(item_total, int) and item_total > 0 else len(titles))
    remaining_positions = _build_remaining_positions(
        already_loaded=len(titles),
        target_limit=target_limit,
        has_next_page=bool(page_info.get("hasNextPage")),
    )

    if remaining_positions:
        additional_pages = _fetch_remaining_pages(
            context=client.context,
            list_id=args.list_id,
            target_limit=target_limit,
            remaining_positions=remaining_positions,
        )
        for page_number, page_titles in additional_pages:
            titles.extend(page_titles)
            writer.progress("Fetched list page", {"count": len(titles), "page": page_number})

    normalized_titles = sorted(
        [title for title in titles if title.get("id")],
        key=lambda title: (title.get("absolute_position") or 10**9, title["id"]),
    )[:target_limit]
    database.replace_list(metadata, normalized_titles)
    payload = {"list_id": metadata["id"], "title_count": len(normalized_titles), "count": len(normalized_titles)}
    writer.completed("IMDb list synced", payload)
    return CommandResult("IMDb list synced", payload)


def _fetch_remaining_pages(
    context: WorkerContext,
    list_id: str,
    target_limit: int,
    remaining_positions: list[int],
) -> list[tuple[int, list[dict[str, Any]]]]:
    def fetch(position: int) -> tuple[int, list[dict[str, Any]]]:
        page_client = ImdbClient(context)
        page_size = min(PAGE_SIZE, target_limit - position + 1)
        data = _fetch_list_page(page_client, list_id, page_size, position)
        page_number = ((position - 1) // PAGE_SIZE) + 1
        return page_number, _extract_titles(data)

    max_workers = max(1, min(context.max_concurrent, len(remaining_positions)))
    if max_workers == 1 or len(remaining_positions) == 1:
        return [fetch(position) for position in remaining_positions]

    with ThreadPoolExecutor(max_workers=max_workers) as executor:
        results = list(executor.map(fetch, remaining_positions))
    return sorted(results, key=lambda item: item[0])


def _build_remaining_positions(already_loaded: int, target_limit: int, has_next_page: bool) -> list[int]:
    if not has_next_page or already_loaded >= target_limit:
        return []

    return list(range(already_loaded + 1, target_limit + 1, PAGE_SIZE))


def _fetch_list_page(client: ImdbClient, list_id: str, first: int, jump_to_position: int) -> dict[str, Any]:
    return client.graphql_get(
        params={
            "operationName": "TitleListMainPage",
            "variables": json.dumps(
                {
                    "first": first,
                    "jumpToPosition": jump_to_position,
                    "locale": "en-US",
                    "lsConst": list_id,
                    "sort": {"by": "LIST_ORDER", "order": "ASC"},
                },
                separators=(",", ":"),
            ),
            "extensions": json.dumps(
                {"persistedQuery": {"sha256Hash": PERSISTED_QUERY_SHA256, "version": 1}},
                separators=(",", ":"),
            ),
        },
        fixture_key=f"sync_list__{list_id}" if jump_to_position == 1 else None,
    )


def _extract_metadata(data: dict[str, Any], list_id: str) -> dict[str, Any]:
    list_data = data.get("data", {}).get("list") or {}
    return {
        "id": list_data.get("id") or list_id,
        "name": ((list_data.get("name") or {}).get("originalText")),
        "description": (((list_data.get("description") or {}).get("originalText") or {}).get("plainText")),
        "author_username": (((list_data.get("author") or {}).get("username") or {}).get("text")),
        "item_total": ((list_data.get("items") or {}).get("total")),
    }


def _extract_page_info(data: dict[str, Any]) -> dict[str, Any]:
    return (((data.get("data") or {}).get("list") or {}).get("titleListItemSearch") or {}).get("pageInfo", {})


def _extract_titles(data: dict[str, Any]) -> list[dict[str, Any]]:
    list_data = data.get("data", {}).get("list") or {}
    titles = []
    for edge in ((list_data.get("titleListItemSearch") or {}).get("edges") or []):
        item = edge.get("listItem") or {}
        titles.append(
            {
                "id": item.get("id"),
                "item_id": (edge.get("node") or {}).get("itemId"),
                "absolute_position": (edge.get("node") or {}).get("absolutePosition"),
                "added_at": (edge.get("node") or {}).get("createdDate"),
                "item_description": (((edge.get("node") or {}).get("description") or {}).get("originalText") or {}).get("plainText"),
                "title": ((item.get("titleText") or {}).get("text")),
                "original_title": ((item.get("originalTitleText") or {}).get("text")),
                "title_type": ((item.get("titleType") or {}).get("text")),
                "year": ((item.get("releaseYear") or {}).get("year")),
                "end_year": ((item.get("releaseYear") or {}).get("endYear")),
                "release_date": None,
                "runtime_minutes": (((item.get("runtime") or {}).get("seconds")) or 0) // 60 if (item.get("runtime") or {}).get("seconds") else None,
                "rating": ((item.get("ratingsSummary") or {}).get("aggregateRating")),
                "vote_count": ((item.get("ratingsSummary") or {}).get("voteCount")),
                "certificate": ((item.get("certificate") or {}).get("rating")),
                "genres": [genre.get("genre", {}).get("text") for genre in ((item.get("titleGenres") or {}).get("genres") or []) if genre.get("genre", {}).get("text")],
                "plot": (((item.get("plot") or {}).get("plotText") or {}).get("plainText")),
                "image_url": ((item.get("primaryImage") or {}).get("url")),
                "image_width": ((item.get("primaryImage") or {}).get("width")),
                "image_height": ((item.get("primaryImage") or {}).get("height")),
                "image_caption": (((item.get("primaryImage") or {}).get("caption") or {}).get("plainText")),
                "latest_trailer_id": ((item.get("latestTrailer") or {}).get("id")),
                "production_stage": (((item.get("productionStatus") or {}).get("currentProductionStage") or {}).get("text")),
                "production_stage_id": (((item.get("productionStatus") or {}).get("currentProductionStage") or {}).get("id")),
                "languages": [],
                "countries": [],
            }
        )
    return titles
