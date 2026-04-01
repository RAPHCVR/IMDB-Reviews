from __future__ import annotations

from argparse import Namespace

from imdb_worker.events import EventWriter
from imdb_worker.http import ImdbClient
from imdb_worker.models import CommandResult

TITLE_QUERY = """
query GetTitle($id: ID!) {
  title(id: $id) {
    id
    titleText { text }
    originalTitleText { text }
    titleType { text id }
    releaseYear { year endYear }
    releaseDate { day month year }
    runtime { seconds }
    ratingsSummary { aggregateRating voteCount }
    reviews(first: 1) { total }
    genres { genres { text id } }
    plot { plotText { plainText } }
    primaryImage { url width height caption { plainText } }
    certificate { rating }
    spokenLanguages { spokenLanguages { text id } }
    countriesOfOrigin { countries { text id } }
    productionStatus { currentProductionStage { text id } }
    latestTrailer { id }
  }
}
"""


def run_sync_title(args: Namespace, database, client: ImdbClient, writer: EventWriter) -> CommandResult:
    writer.started("Syncing IMDb title details", {"title_id": args.title_id})
    data = client.graphql_post(
        operation_name="GetTitle",
        query=TITLE_QUERY,
        variables={"id": args.title_id},
        fixture_key=f"sync_title__{args.title_id}",
    )
    title_data = data.get("data", {}).get("title")
    if not title_data:
        raise RuntimeError(f"Title {args.title_id} was not found in IMDb response")

    normalized = _normalize_title(title_data)
    normalized["details_last_synced_at"] = _now()
    database.upsert_title(normalized)
    payload = {"title_id": normalized["id"], "title": normalized["title"], "count": 1}
    writer.completed("IMDb title synced", payload)
    return CommandResult("IMDb title synced", payload)


def _normalize_title(title_data: dict) -> dict:
    runtime_seconds = (title_data.get("runtime") or {}).get("seconds")
    return {
        "id": title_data.get("id"),
        "title": ((title_data.get("titleText") or {}).get("text")),
        "original_title": ((title_data.get("originalTitleText") or {}).get("text")),
        "title_type": ((title_data.get("titleType") or {}).get("text")),
        "year": ((title_data.get("releaseYear") or {}).get("year")),
        "end_year": ((title_data.get("releaseYear") or {}).get("endYear")),
        "release_date": _format_release_date(title_data.get("releaseDate")),
        "runtime_minutes": runtime_seconds // 60 if runtime_seconds else None,
        "rating": ((title_data.get("ratingsSummary") or {}).get("aggregateRating")),
        "vote_count": ((title_data.get("ratingsSummary") or {}).get("voteCount")),
        "imdb_review_count": ((title_data.get("reviews") or {}).get("total")),
        "certificate": ((title_data.get("certificate") or {}).get("rating")),
        "genres": [genre.get("text") for genre in ((title_data.get("genres") or {}).get("genres") or []) if genre.get("text")],
        "plot": (((title_data.get("plot") or {}).get("plotText") or {}).get("plainText")),
        "image_url": ((title_data.get("primaryImage") or {}).get("url")),
        "image_width": ((title_data.get("primaryImage") or {}).get("width")),
        "image_height": ((title_data.get("primaryImage") or {}).get("height")),
        "image_caption": (((title_data.get("primaryImage") or {}).get("caption") or {}).get("plainText")),
        "latest_trailer_id": ((title_data.get("latestTrailer") or {}).get("id")),
        "production_stage": (((title_data.get("productionStatus") or {}).get("currentProductionStage") or {}).get("text")),
        "production_stage_id": (((title_data.get("productionStatus") or {}).get("currentProductionStage") or {}).get("id")),
        "languages": [language.get("text") for language in ((title_data.get("spokenLanguages") or {}).get("spokenLanguages") or []) if language.get("text")],
        "countries": [country.get("text") for country in ((title_data.get("countriesOfOrigin") or {}).get("countries") or []) if country.get("text")],
    }


def _format_release_date(value: dict | None) -> str | None:
    if not value:
        return None
    year = value.get("year")
    month = value.get("month") or 1
    day = value.get("day") or 1
    if not year:
        return None
    return f"{year:04d}-{month:02d}-{day:02d}"


def _now() -> str:
    from datetime import datetime, timezone

    return datetime.now(timezone.utc).isoformat()
