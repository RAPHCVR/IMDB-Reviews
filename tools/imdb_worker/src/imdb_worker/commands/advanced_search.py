from __future__ import annotations

from argparse import Namespace

from imdb_worker.commands.charts import CHART_QUERY, CHART_TYPES, _normalize_chart_title
from imdb_worker.events import EventWriter
from imdb_worker.http import ImdbClient
from imdb_worker.models import CommandResult

ADVANCED_SEARCH_QUERY = """
query AdvancedTitleSearch($first: Int!, $constraints: AdvancedTitleSearchConstraints, $after: String) {
  advancedTitleSearch(first: $first, constraints: $constraints, after: $after) {
    edges {
      node {
          title {
            id
            titleText { text }
            titleType { text }
            releaseYear { year }
            ratingsSummary { aggregateRating voteCount }
            reviews(first: 1) { total }
            genres { genres { text } }
            plot { plotText { plainText } }
            primaryImage { url }
        }
      }
    }
  }
}
"""


def run_advanced_search(args: Namespace, _database, client: ImdbClient, writer: EventWriter) -> CommandResult:
    writer.started(
        "Running advanced IMDb title search",
        {"query": args.query, "genre": args.genre, "title_type": args.title_type, "chart": args.chart, "limit": args.limit},
    )

    if args.chart:
        results = _run_chart_filtered_search(args, client, writer)
    else:
        results = _run_advanced_title_search(args, client)

    writer.completed("Advanced IMDb title search completed", {"result_count": len(results), "results": results})
    return CommandResult("Advanced IMDb title search completed", {"result_count": len(results), "results": results})


def _run_advanced_title_search(args: Namespace, client: ImdbClient) -> list[dict]:
    constraints: dict[str, object] = {}
    if args.genre:
        constraints["genreConstraint"] = {"allGenreIds": [args.genre]}
    if args.title_type:
        constraints["titleTypeConstraint"] = {"anyTitleTypeIds": [args.title_type]}
    if args.min_year or args.max_year:
        constraints["releaseDateConstraint"] = {
            "releaseDateRange": {
                "start": f"{args.min_year or 1900}-01-01",
                "end": f"{args.max_year or 2030}-12-31",
            }
        }
    if args.min_rating or args.max_rating:
        rating_range: dict[str, float] = {}
        if args.min_rating is not None:
            rating_range["min"] = float(args.min_rating)
        if args.max_rating is not None:
            rating_range["max"] = float(args.max_rating)
        constraints["userRatingsConstraint"] = {"aggregateRatingRange": rating_range}

    data = client.graphql_post(
        operation_name="AdvancedTitleSearch",
        query=ADVANCED_SEARCH_QUERY,
        variables={"first": args.limit, "constraints": constraints or None},
        fixture_key="advanced_search__default",
    )

    results = []
    for edge in data.get("data", {}).get("advancedTitleSearch", {}).get("edges", []):
        title = edge.get("node", {}).get("title", {})
        ratings = title.get("ratingsSummary") or {}
        results.append(
            {
                "id": title.get("id"),
                "name": (title.get("titleText") or {}).get("text"),
                "type": (title.get("titleType") or {}).get("text"),
                "year": (title.get("releaseYear") or {}).get("year"),
                "description": ((title.get("plot") or {}).get("plotText") or {}).get("plainText"),
                "rank": 0,
                "image_url": (title.get("primaryImage") or {}).get("url"),
                "rating": ratings.get("aggregateRating"),
                "vote_count": ratings.get("voteCount"),
                "review_count": 0,
                "imdb_review_count": ((title.get("reviews") or {}).get("total")),
                "charts": [],
                "genres": [
                    genre.get("text")
                    for genre in ((title.get("genres") or {}).get("genres") or [])
                    if genre.get("text")
                ],
            }
        )

    return _filter_results(results, args)


def _run_chart_filtered_search(args: Namespace, client: ImdbClient, writer: EventWriter) -> list[dict]:
    results: list[dict] = []
    after_cursor = None
    scanned_count = 0
    max_scan = max(args.limit * 4, 100)

    while len(results) < args.limit and scanned_count < max_scan:
        page_size = min(100, max_scan - scanned_count)
        data = client.graphql_post(
            operation_name="ChartTitles",
            query=CHART_QUERY.replace("CHART_TYPE_LITERAL", CHART_TYPES[args.chart]),
            variables={"first": page_size, **({"after": after_cursor} if after_cursor else {})},
            fixture_key=f"sync_chart__{args.chart}",
        )
        edges = data.get("data", {}).get("chartTitles", {}).get("edges", [])
        if not edges:
            break

        page_results = []
        for edge in edges:
            scanned_count += 1
            normalized = _normalize_chart_title(edge, args.chart)
            page_results.append(
                {
                    "id": normalized.get("id"),
                    "name": normalized.get("title"),
                    "type": normalized.get("title_type"),
                    "year": normalized.get("year"),
                    "description": normalized.get("plot"),
                    "rank": normalized.get("rank") or 0,
                    "image_url": normalized.get("image_url"),
                    "rating": normalized.get("rating"),
                    "vote_count": normalized.get("vote_count"),
                    "review_count": 0,
                    "imdb_review_count": normalized.get("imdb_review_count"),
                    "charts": [args.chart],
                    "genres": normalized.get("genres") or [],
                }
            )

        results.extend(_filter_results(page_results, args))
        writer.progress("Filtered IMDb chart page", {"chart": args.chart, "scanned_count": scanned_count, "result_count": len(results)})

        page_info = data.get("data", {}).get("chartTitles", {}).get("pageInfo", {})
        if not page_info.get("hasNextPage"):
            break
        after_cursor = page_info.get("endCursor")
        if not after_cursor:
            break

    return results[: args.limit]


def _filter_results(results: list[dict], args: Namespace) -> list[dict]:
    query = (args.query or "").casefold().strip()
    genre = (args.genre or "").casefold().strip()
    title_type = (args.title_type or "").casefold().strip()

    filtered = []
    for result in results:
        if query:
            haystacks = [(result.get("name") or "").casefold(), (result.get("description") or "").casefold()]
            if not any(query in haystack for haystack in haystacks):
                continue

        if genre:
            genres = [value.casefold() for value in (result.get("genres") or []) if value]
            if genre not in genres:
                continue

        if title_type and (result.get("type") or "").casefold() != title_type:
            continue

        year = result.get("year")
        if args.min_year is not None and (year is None or year < args.min_year):
            continue
        if args.max_year is not None and (year is None or year > args.max_year):
            continue

        rating = result.get("rating")
        if args.min_rating is not None and (rating is None or rating < args.min_rating):
            continue
        if args.max_rating is not None and (rating is None or rating > args.max_rating):
            continue

        filtered.append(result)

    return filtered[: args.limit]
