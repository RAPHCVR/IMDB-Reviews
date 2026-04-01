from __future__ import annotations

import tempfile
import unittest
from argparse import Namespace
from pathlib import Path
from unittest.mock import patch

from test_support import SRC_ROOT

if str(SRC_ROOT) not in __import__("sys").path:
    __import__("sys").path.insert(0, str(SRC_ROOT))

from imdb_worker.commands.lists import run_sync_list
from imdb_worker.commands.reviews import run_sync_reviews
from imdb_worker.models import WorkerContext


class _FakeWriter:
    def __init__(self) -> None:
        self.events: list[tuple[str, str, dict | None, str | None]] = []

    def started(self, message: str, data: dict | None = None) -> None:
        self.events.append(("started", message, data, None))

    def progress(self, message: str, data: dict | None = None) -> None:
        self.events.append(("progress", message, data, None))

    def warning(self, message: str, data: dict | None = None, code: str | None = None) -> None:
        self.events.append(("warning", message, data, code))

    def completed(self, message: str, data: dict | None = None) -> None:
        self.events.append(("completed", message, data, None))


class _FakeListDatabase:
    def __init__(self) -> None:
        self.metadata: dict | None = None
        self.titles: list[dict] = []

    def replace_list(self, metadata: dict, titles: list[dict]) -> None:
        self.metadata = metadata
        self.titles = list(titles)


class _FakeReviewDatabase:
    def __init__(
        self,
        state: dict[str, str] | None = None,
        existing_reviews: list[dict] | None = None,
    ) -> None:
        self.state = dict(state or {})
        self.deleted_keys: list[str] = []
        self.set_keys: list[tuple[str, str]] = []
        self.replaced_reviews: list[dict] | None = None
        self.upserted_reviews: list[dict] | None = None
        self.title_review_count_updates: list[tuple[str, int | None]] = []
        self.title_importable_review_count_updates: list[tuple[str, int | None, int | None]] = []
        self.review_store = {
            review["id"]: dict(review)
            for review in (existing_reviews or [])
        }

    def get_sync_state(self, key: str) -> str | None:
        return self.state.get(key)

    def set_sync_state(self, key: str, value: str) -> None:
        self.state[key] = value
        self.set_keys.append((key, value))

    def delete_sync_state(self, key: str) -> None:
        self.state.pop(key, None)
        self.deleted_keys.append(key)

    def replace_reviews(
        self,
        title_id: str,
        reviews: list[dict],
        imdb_review_count: int | None = None,
    ) -> int:
        self.replaced_reviews = [dict(review) for review in reviews]
        self.review_store = {
            review["id"]: dict(review)
            for review in reviews
        }
        return len(self.review_store)

    def upsert_reviews(
        self,
        title_id: str,
        reviews: list[dict],
        imdb_review_count: int | None = None,
    ) -> int:
        self.upserted_reviews = [dict(review) for review in reviews]
        for review in reviews:
            self.review_store[review["id"]] = dict(review)
        return len(self.review_store)

    def set_title_imdb_review_count(self, title_id: str, imdb_review_count: int | None) -> None:
        self.title_review_count_updates.append((title_id, imdb_review_count))

    def set_title_importable_review_count(
        self,
        title_id: str,
        importable_review_count: int | None,
        source_total: int | None,
    ) -> None:
        self.title_importable_review_count_updates.append((title_id, importable_review_count, source_total))


class _FakeReviewClient:
    def __init__(self, responses: list[dict]) -> None:
        self.responses = list(responses)
        self.calls: list[dict] = []

    def graphql_post(self, **kwargs):
        self.calls.append(kwargs)
        return self.responses.pop(0)


class WorkerCommandTests(unittest.TestCase):
    def test_run_sync_list_fetches_additional_pages_until_item_total(self) -> None:
        writer = _FakeWriter()
        database = _FakeListDatabase()
        args = Namespace(list_id="ls123456789", limit=None)
        context = WorkerContext(
            db_path=Path("worker.db"),
            json_output=True,
            locale="en-US",
            country="US",
            timeout=30,
            delay_ms=0,
            max_concurrent=1,
        )

        first_page_titles = [
            _build_list_edge(index, f"tt{index:07d}", f"Title {index}")
            for index in range(1, 251)
        ]
        second_page_titles = [
            _build_list_edge(251, "tt0000251", "Title 251"),
            _build_list_edge(252, "tt0000252", "Title 252"),
        ]

        responses = {
            1: {
                "data": {
                    "list": {
                        "id": "ls123456789",
                        "name": {"originalText": "Large list"},
                        "description": {"originalText": {"plainText": "Large test list"}},
                        "author": {"username": {"text": "tester"}},
                        "items": {"total": 252},
                        "titleListItemSearch": {
                            "edges": first_page_titles,
                            "pageInfo": {"hasNextPage": True, "endCursor": "cursor-250"},
                        },
                    }
                }
            },
            251: {
                "data": {
                    "list": {
                        "id": "ls123456789",
                        "items": {"total": 252},
                        "titleListItemSearch": {
                            "edges": second_page_titles,
                            "pageInfo": {"hasNextPage": False, "endCursor": None},
                        },
                    }
                }
            },
        }

        def fake_fetch(client, list_id: str, first: int, jump_to_position: int):
            self.assertEqual("ls123456789", list_id)
            self.assertIn(jump_to_position, responses)
            return responses[jump_to_position]

        with patch("imdb_worker.commands.lists._fetch_list_page", side_effect=fake_fetch):
            result = run_sync_list(args, database, type("Client", (), {"context": context})(), writer)

        self.assertEqual("IMDb list synced", result.message)
        self.assertIsNotNone(database.metadata)
        self.assertEqual("ls123456789", database.metadata["id"])
        self.assertEqual(252, len(database.titles))
        self.assertEqual(1, database.titles[0]["absolute_position"])
        self.assertEqual(252, database.titles[-1]["absolute_position"])
        self.assertEqual("completed", writer.events[-1][0])
        self.assertEqual(252, writer.events[-1][2]["title_count"])

    def test_run_sync_reviews_with_stale_cursor_restarts_from_beginning(self) -> None:
        writer = _FakeWriter()
        cursor_key = "reviews:tt0133093:HELPFULNESS_SCORE:DESC:cursor"
        database = _FakeReviewDatabase(state={cursor_key: "stale-cursor"})
        client = _FakeReviewClient(
            [
                {
                    "data": {
                        "title": {
                            "reviews": {
                                "total": 128,
                                "edges": [],
                                "pageInfo": {"hasNextPage": False, "endCursor": None},
                            }
                        }
                    }
                },
                {
                    "data": {
                        "title": {
                            "reviews": {
                                "edges": [
                                    _build_review_edge(
                                        "rv0001",
                                        "neo",
                                        10,
                                        42,
                                        0,
                                        "2024-01-01",
                                        "Wake up",
                                        "Follow the white rabbit.",
                                    ),
                                    _build_review_edge(
                                        "rv0002",
                                        "trinity",
                                        9,
                                        12,
                                        1,
                                        "2024-02-02",
                                        "Classic",
                                        "Reality still hits hard.",
                                    ),
                                ],
                                "total": 128,
                                "pageInfo": {"hasNextPage": False, "endCursor": None},
                            }
                        }
                    }
                },
            ]
        )

        args = Namespace(
            title_id="tt0133093",
            max_pages=2,
            resume=True,
            merge=False,
            sort_by="HELPFULNESS_SCORE",
            sort_order="DESC",
        )

        result = run_sync_reviews(args, database, client, writer)
        progress_payload = next(event[2] for event in writer.events if event[0] == "progress")
        completed_payload = next(event[2] for event in writer.events if event[0] == "completed")

        self.assertEqual("IMDb reviews synced", result.message)
        self.assertEqual(
            {
                "title_id": "tt0133093",
                "max_pages": 2,
                "sort_by": "HELPFULNESS_SCORE",
                "sort_order": "DESC",
                "resume": True,
                "merge": False,
            },
            writer.events[0][2],
        )
        self.assertIsNone(database.replaced_reviews)
        self.assertIsNotNone(database.upserted_reviews)
        self.assertEqual(2, len(database.upserted_reviews))
        self.assertIn(cursor_key, database.deleted_keys)
        self.assertEqual([("tt0133093", 128)], database.title_review_count_updates)
        self.assertEqual([("tt0133093", 2, 128)], database.title_importable_review_count_updates)
        self.assertTrue(any(event[0] == "warning" and event[3] == "stale_cursor" for event in writer.events))
        self.assertEqual(
            {
                "batch_review_count": 2,
                "page": 1,
                "imdb_review_count": 128,
                "has_more": False,
                "sort_by": "HELPFULNESS_SCORE",
                "sort_order": "DESC",
            },
            progress_payload,
        )
        self.assertEqual(
            {
                "title_id": "tt0133093",
                "batch_review_count": 2,
                "imported_review_count": 2,
                "imdb_review_count": 128,
                "importable_review_count": 2,
                "review_feed_exhausted": True,
                "has_more": False,
                "next_cursor": None,
                "sort_by": "HELPFULNESS_SCORE",
                "sort_order": "DESC",
                "review_count": 2,
                "count": 2,
            },
            result.data,
        )
        self.assertEqual(result.data, completed_payload)
        self.assertEqual(2, len(client.calls))
        self.assertEqual(50, client.calls[0]["variables"]["first"])
        self.assertEqual(50, client.calls[1]["variables"]["first"])
        self.assertEqual("stale-cursor", client.calls[0]["variables"]["after"])
        self.assertNotIn("after", client.calls[1]["variables"])

    def test_run_sync_reviews_merge_uses_upsert_and_cursor_state_is_scoped_by_sort(self) -> None:
        writer = _FakeWriter()
        current_cursor_key = "reviews:tt0133093:HELPFULNESS_SCORE:DESC:cursor"
        other_cursor_key = "reviews:tt0133093:DATE:ASC:cursor"
        database = _FakeReviewDatabase(
            state={other_cursor_key: "other-sort-cursor"},
            existing_reviews=[
                {
                    "id": "rv0999",
                    "summary": "Legacy import",
                    "review_text": "Older imported review should stay in place.",
                    "helpful_up_votes": 3,
                }
            ],
        )
        client = _FakeReviewClient(
            [
                {
                    "data": {
                        "title": {
                            "reviews": {
                                "edges": [
                                    _build_review_edge(
                                        "rv0001",
                                        "neo",
                                        10,
                                        42,
                                        0,
                                        "2024-01-01",
                                        "Wake up",
                                        "Follow the white rabbit.",
                                    ),
                                    _build_review_edge(
                                        "rv0002",
                                        "trinity",
                                        9,
                                        12,
                                        1,
                                        "2024-02-02",
                                        "Classic",
                                        "Reality still hits hard.",
                                    ),
                                ],
                                "total": 128,
                                "pageInfo": {"hasNextPage": False, "endCursor": None},
                            }
                        }
                    }
                }
            ]
        )

        args = Namespace(
            title_id="tt0133093",
            max_pages=1,
            resume=True,
            merge=True,
            sort_by="HELPFULNESS_SCORE",
            sort_order="DESC",
        )

        result = run_sync_reviews(args, database, client, writer)

        self.assertEqual(
            {
                "title_id": "tt0133093",
                "max_pages": 1,
                "sort_by": "HELPFULNESS_SCORE",
                "sort_order": "DESC",
                "resume": True,
                "merge": True,
            },
            writer.events[0][2],
        )
        self.assertIsNone(database.replaced_reviews)
        self.assertIsNotNone(database.upserted_reviews)
        self.assertEqual(2, len(database.upserted_reviews))
        self.assertEqual("other-sort-cursor", database.state[other_cursor_key])
        self.assertIn(current_cursor_key, database.deleted_keys)
        self.assertNotIn(other_cursor_key, database.deleted_keys)
        self.assertEqual(50, client.calls[0]["variables"]["first"])
        self.assertNotIn("after", client.calls[0]["variables"])
        self.assertEqual(
            {"by": "HELPFULNESS_SCORE", "order": "DESC"},
            client.calls[0]["variables"]["sort"],
        )
        self.assertEqual(3, result.data["imported_review_count"])
        self.assertEqual(3, result.data["review_count"])
        self.assertEqual(2, result.data["batch_review_count"])
        self.assertEqual(128, result.data["imdb_review_count"])
        self.assertEqual(3, result.data["importable_review_count"])
        self.assertTrue(result.data["review_feed_exhausted"])
        self.assertFalse(result.data["has_more"])
        self.assertEqual([("tt0133093", 3, 128)], database.title_importable_review_count_updates)

    def test_run_sync_reviews_marks_accessible_corpus_when_feed_ends_below_reported_total(self) -> None:
        writer = _FakeWriter()
        database = _FakeReviewDatabase()
        client = _FakeReviewClient(
            [
                {
                    "data": {
                        "title": {
                            "reviews": {
                                "edges": [
                                    _build_review_edge(
                                        "rv0001",
                                        "reader1",
                                        9,
                                        24,
                                        0,
                                        "2024-01-01",
                                        "First",
                                        "First imported review.",
                                    ),
                                    _build_review_edge(
                                        "rv0002",
                                        "reader2",
                                        8,
                                        16,
                                        0,
                                        "2024-01-02",
                                        "Second",
                                        "Second imported review.",
                                    ),
                                ],
                                "total": 3,
                                "pageInfo": {"hasNextPage": True, "endCursor": "cursor-2"},
                            }
                        }
                    }
                },
                {
                    "data": {
                        "title": {
                            "reviews": {
                                "edges": [
                                    _build_review_edge(
                                        "rv0003",
                                        "reader3",
                                        7,
                                        10,
                                        0,
                                        "2024-01-03",
                                        "Third",
                                        "Third imported review.",
                                    ),
                                ],
                                "total": 4,
                                "pageInfo": {"hasNextPage": False, "endCursor": None},
                            }
                        }
                    }
                },
            ]
        )

        args = Namespace(
            title_id="tt38268282",
            max_pages=4,
            resume=True,
            merge=True,
            sort_by="HELPFULNESS_SCORE",
            sort_order="DESC",
        )

        result = run_sync_reviews(args, database, client, writer)

        self.assertEqual(3, result.data["imported_review_count"])
        self.assertEqual(4, result.data["imdb_review_count"])
        self.assertEqual(3, result.data["importable_review_count"])
        self.assertTrue(result.data["review_feed_exhausted"])
        self.assertFalse(result.data["has_more"])
        self.assertEqual([("tt38268282", 3, 4)], database.title_importable_review_count_updates)


def _build_list_edge(position: int, title_id: str, title: str) -> dict:
    return {
        "node": {
            "itemId": f"item-{position}",
            "absolutePosition": position,
            "createdDate": "2025-01-01",
            "description": {"originalText": {"plainText": f"Description {position}"}},
        },
        "listItem": {
            "id": title_id,
            "titleText": {"text": title},
            "originalTitleText": {"text": title},
            "titleType": {"text": "Movie"},
            "releaseYear": {"year": 2000 + (position % 20)},
            "ratingsSummary": {"aggregateRating": 7.0, "voteCount": 1000 + position},
            "runtime": {"seconds": 7200},
            "titleGenres": {"genres": [{"genre": {"text": "Drama"}}]},
            "plot": {"plotText": {"plainText": f"Plot {position}"}},
            "primaryImage": {"url": f"https://example.test/{title_id}.jpg", "width": 100, "height": 150},
        },
    }


def _build_review_edge(
    review_id: str,
    nickname: str,
    author_rating: int,
    helpful_up_votes: int,
    helpful_down_votes: int,
    submission_date: str,
    summary: str,
    review_text: str,
) -> dict:
    return {
        "node": {
            "id": review_id,
            "author": {"nickName": nickname},
            "authorRating": author_rating,
            "helpfulness": {"upVotes": helpful_up_votes, "downVotes": helpful_down_votes},
            "submissionDate": submission_date,
            "summary": {"originalText": summary},
            "text": {"originalText": {"plainText": review_text}},
        }
    }


if __name__ == "__main__":
    unittest.main()
