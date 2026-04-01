from __future__ import annotations

from argparse import Namespace

from imdb_worker.events import EventWriter
from imdb_worker.http import ImdbClient
from imdb_worker.models import CommandResult

CHART_TYPES = {
    "top": "TOP_RATED_MOVIES",
    "toptv": "TOP_RATED_TV_SHOWS",
    "bottom": "LOWEST_RATED_MOVIES",
    "moviemeter": "MOST_POPULAR_MOVIES",
    "tvmeter": "MOST_POPULAR_TV_SHOWS",
}

CHART_QUERY = """
query ChartTitles($first: Int!, $after: String) {
  chartTitles(first: $first, after: $after, chart: { chartType: CHART_TYPE_LITERAL }) {
    edges {
      currentRank
      node {
        id
        titleText { text }
        originalTitleText { text }
        titleType { id text canHaveEpisodes }
        primaryImage { url width height caption { plainText } }
        releaseYear { year endYear }
        releaseDate { day month year }
        ratingsSummary { aggregateRating voteCount }
        reviews(first: 1) { total }
        runtime { seconds }
        certificate { rating }
        titleGenres { genres { genre { text } } }
        plot { plotText { plainText } }
        latestTrailer { id }
        productionStatus { currentProductionStage { id text } }
      }
    }
    pageInfo { endCursor hasNextPage }
  }
}
"""


def run_sync_chart(args: Namespace, database, client: ImdbClient, writer: EventWriter) -> CommandResult:
    writer.started("Syncing IMDb chart", {"chart": args.chart, "limit": args.limit})
    titles = []
    after_cursor = None
    while len(titles) < args.limit:
        page_size = min(250, args.limit - len(titles))
        data = client.graphql_post(
            operation_name="ChartTitles",
            query=CHART_QUERY.replace("CHART_TYPE_LITERAL", CHART_TYPES[args.chart]),
            variables={"first": page_size, **({"after": after_cursor} if after_cursor else {})},
            fixture_key=f"sync_chart__{args.chart}",
        )
        edges = data.get("data", {}).get("chartTitles", {}).get("edges", [])
        if not edges:
            break

        for edge in edges:
            titles.append(_normalize_chart_title(edge, args.chart))

        writer.progress("Fetched chart page", {"count": len(titles)})
        page_info = data.get("data", {}).get("chartTitles", {}).get("pageInfo", {})
        if not page_info.get("hasNextPage"):
            break
        after_cursor = page_info.get("endCursor")
        if not after_cursor:
            break

    database.replace_chart(args.chart, titles)
    payload = {"chart": args.chart, "title_count": len(titles), "count": len(titles)}
    writer.completed("IMDb chart synced", payload)
    return CommandResult("IMDb chart synced", payload)


def _normalize_chart_title(edge: dict, chart: str) -> dict:
    node = edge.get("node", {})
    runtime_seconds = (node.get("runtime") or {}).get("seconds")
    title_type = node.get("titleType") or {}
    release_year = node.get("releaseYear") or {}
    ratings = node.get("ratingsSummary") or {}
    image = node.get("primaryImage") or {}
    plot = ((node.get("plot") or {}).get("plotText") or {}).get("plainText")
    stage = ((node.get("productionStatus") or {}).get("currentProductionStage") or {})
    return {
        "id": node.get("id"),
        "rank": edge.get("currentRank"),
        "chart": chart,
        "title": (node.get("titleText") or {}).get("text"),
        "original_title": (node.get("originalTitleText") or {}).get("text"),
        "title_type": title_type.get("text"),
        "year": release_year.get("year"),
        "end_year": release_year.get("endYear"),
        "release_date": _format_release_date(node.get("releaseDate")),
        "runtime_minutes": runtime_seconds // 60 if runtime_seconds else None,
        "rating": ratings.get("aggregateRating"),
        "vote_count": ratings.get("voteCount"),
        "imdb_review_count": ((node.get("reviews") or {}).get("total")),
        "certificate": (node.get("certificate") or {}).get("rating"),
        "genres": [
            genre.get("genre", {}).get("text")
            for genre in (node.get("titleGenres") or {}).get("genres", [])
            if genre.get("genre", {}).get("text")
        ],
        "plot": plot,
        "image_url": image.get("url"),
        "image_width": image.get("width"),
        "image_height": image.get("height"),
        "image_caption": (image.get("caption") or {}).get("plainText"),
        "latest_trailer_id": (node.get("latestTrailer") or {}).get("id"),
        "production_stage_id": stage.get("id"),
        "production_stage": stage.get("text"),
        "languages": [],
        "countries": [],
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
