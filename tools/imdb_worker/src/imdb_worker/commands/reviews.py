from __future__ import annotations

from argparse import Namespace

from imdb_worker.events import EventWriter
from imdb_worker.http import ImdbClient
from imdb_worker.models import CommandResult

REVIEWS_QUERY = """
query TitleReviewsRefine($const: ID!, $filter: ReviewsFilter, $first: Int!, $sort: ReviewsSort, $after: ID) {
  title(id: $const) {
    reviews(filter: $filter, first: $first, sort: $sort, after: $after) {
      total
      edges {
        node {
          id
          author { nickName }
          authorRating
          helpfulness { upVotes downVotes }
          submissionDate
          text { originalText { plainText } }
          summary { originalText }
        }
      }
      pageInfo { hasNextPage endCursor }
    }
  }
}
"""

REVIEWS_PAGE_SIZE = 50


def run_sync_reviews(args: Namespace, database, client: ImdbClient, writer: EventWriter) -> CommandResult:
    writer.started(
        "Syncing IMDb reviews",
        {
            "title_id": args.title_id,
            "max_pages": args.max_pages,
            "sort_by": args.sort_by,
            "sort_order": args.sort_order,
            "resume": bool(args.resume),
            "merge": bool(args.merge),
        },
    )
    all_reviews = []
    cursor_key = _cursor_key(args.title_id, args.sort_by, args.sort_order)
    stored_cursor = database.get_sync_state(cursor_key) if args.resume else None
    after_cursor = stored_cursor
    resumed_from_cursor = bool(stored_cursor)
    pages = 0
    imdb_review_count = None
    next_cursor = None
    has_more = False

    while True:
        pages += 1
        data = client.graphql_post(
            operation_name="TitleReviewsRefine",
            query=REVIEWS_QUERY,
            variables={
                "const": args.title_id,
                "filter": {},
                "first": REVIEWS_PAGE_SIZE,
                "sort": {"by": args.sort_by, "order": args.sort_order},
                **({"after": after_cursor} if after_cursor else {}),
            },
            fixture_key=f"sync_reviews__{args.title_id}",
        )
        reviews_data = (((data.get("data") or {}).get("title") or {}).get("reviews") or {})
        imdb_review_count = reviews_data.get("total") if reviews_data.get("total") is not None else imdb_review_count
        edges = reviews_data.get("edges", [])
        if resumed_from_cursor and pages == 1 and not edges:
            writer.warning(
                "Stored review cursor returned no results; restarting from the beginning",
                {"title_id": args.title_id, "sort_by": args.sort_by, "sort_order": args.sort_order},
                code="stale_cursor",
            )
            database.delete_sync_state(cursor_key)
            after_cursor = None
            resumed_from_cursor = False
            pages = 0
            all_reviews = []
            continue

        for edge in edges:
            node = edge.get("node") or {}
            all_reviews.append(
                {
                    "id": node.get("id"),
                    "author_nickname": ((node.get("author") or {}).get("nickName")),
                    "author_rating": node.get("authorRating"),
                    "helpful_up_votes": ((node.get("helpfulness") or {}).get("upVotes")),
                    "helpful_down_votes": ((node.get("helpfulness") or {}).get("downVotes")),
                    "submission_date": node.get("submissionDate"),
                    "summary": ((node.get("summary") or {}).get("originalText")),
                    "review_text": (((node.get("text") or {}).get("originalText") or {}).get("plainText")),
                }
            )

        page_info = reviews_data.get("pageInfo", {})
        next_cursor = page_info.get("endCursor")
        has_next_page = bool(page_info.get("hasNextPage"))
        has_more = bool(has_next_page and next_cursor)
        writer.progress(
            "Fetched review page",
            {
                "batch_review_count": len(all_reviews),
                "page": pages,
                "imdb_review_count": imdb_review_count,
                "has_more": has_more,
                "sort_by": args.sort_by,
                "sort_order": args.sort_order,
            },
        )

        if has_next_page and next_cursor and pages < args.max_pages:
            after_cursor = next_cursor
            if args.resume:
                database.set_sync_state(cursor_key, next_cursor)
            continue

        if has_next_page and next_cursor and pages >= args.max_pages:
            if args.resume:
                database.set_sync_state(cursor_key, next_cursor)
        else:
            database.delete_sync_state(cursor_key)

        if not has_next_page or pages >= args.max_pages or not next_cursor:
            break

    if imdb_review_count is not None:
        database.set_title_imdb_review_count(args.title_id, imdb_review_count)

    if args.resume or args.merge:
        imported_review_count = database.upsert_reviews(args.title_id, all_reviews, imdb_review_count)
    else:
        imported_review_count = database.replace_reviews(args.title_id, all_reviews, imdb_review_count)

    if not has_more:
        database.set_title_importable_review_count(args.title_id, imported_review_count, imdb_review_count)

    payload = {
        "title_id": args.title_id,
        "batch_review_count": len(all_reviews),
        "imported_review_count": imported_review_count,
        "imdb_review_count": imdb_review_count,
        "importable_review_count": imported_review_count if not has_more else None,
        "review_feed_exhausted": not has_more,
        "has_more": has_more,
        "next_cursor": next_cursor if has_more else None,
        "sort_by": args.sort_by,
        "sort_order": args.sort_order,
        "review_count": imported_review_count,
        "count": imported_review_count,
    }
    writer.completed("IMDb reviews synced", payload)
    return CommandResult("IMDb reviews synced", payload)


def _cursor_key(title_id: str, sort_by: str, sort_order: str) -> str:
    return f"reviews:{title_id}:{sort_by}:{sort_order}:cursor"
