from __future__ import annotations

import sqlite3
import sys
import tempfile
import unittest
from pathlib import Path

from test_support import SRC_ROOT, run_cli

if str(SRC_ROOT) not in sys.path:
    sys.path.insert(0, str(SRC_ROOT))

from imdb_worker.cli import build_parser


class WorkerCliIntegrationTests(unittest.TestCase):
    def test_sync_reviews_parser_accepts_merge_flag(self) -> None:
        args = build_parser().parse_args(
            ["--db", "worker.db", "sync-reviews", "--title-id", "tt0133093", "--merge"]
        )

        self.assertTrue(args.merge)
        self.assertFalse(args.resume)

    def test_discover_and_advanced_search_emit_expected_completed_payloads(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            db_path = Path(temp_dir) / "worker.db"

            discover_events = run_cli("discover", "--query", "matrix", "--limit", "5", db_path=db_path)
            advanced_events = run_cli("advanced-search", "--query", "matrix", "--limit", "10", db_path=db_path)
            chart_advanced_events = run_cli(
                "advanced-search",
                "--chart",
                "top",
                "--query",
                "matrix",
                "--genre",
                "Action",
                "--min-rating",
                "8.0",
                "--limit",
                "10",
                db_path=db_path,
            )

            self.assertEqual("started", discover_events[0]["event"])
            discover_completed = discover_events[-1]
            self.assertEqual("completed", discover_completed["event"])
            self.assertEqual(3, discover_completed["data"]["result_count"])
            self.assertEqual("tt0133093", discover_completed["data"]["results"][0]["id"])

            advanced_completed = advanced_events[-1]
            self.assertEqual("completed", advanced_completed["event"])
            self.assertEqual(1, advanced_completed["data"]["result_count"])
            self.assertEqual("The Matrix", advanced_completed["data"]["results"][0]["name"])
            self.assertEqual(8.7, advanced_completed["data"]["results"][0]["rating"])

            chart_completed = chart_advanced_events[-1]
            self.assertEqual("completed", chart_completed["event"])
            self.assertEqual(1, chart_completed["data"]["result_count"])
            self.assertEqual("tt0133093", chart_completed["data"]["results"][0]["id"])
            self.assertEqual(["top"], chart_completed["data"]["results"][0]["charts"])
            self.assertEqual(["Action", "Sci-Fi"], chart_completed["data"]["results"][0]["genres"])

    def test_sync_title_and_reviews_populate_database_and_db_doctor_reports_counts(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            db_path = Path(temp_dir) / "worker.db"

            title_events = run_cli("sync-title", "--title-id", "tt0133093", db_path=db_path)
            review_events = run_cli("sync-reviews", "--title-id", "tt0133093", "--max-pages", "1", db_path=db_path)
            doctor_events = run_cli("db-doctor", db_path=db_path)
            review_progress = next(event for event in review_events if event["event"] == "progress")
            review_completed = review_events[-1]

            self.assertEqual("completed", title_events[-1]["event"])
            self.assertEqual("completed", review_completed["event"])
            self.assertEqual(1, title_events[-1]["data"]["count"])
            self.assertEqual(2, review_progress["data"]["batch_review_count"])
            self.assertEqual(128, review_progress["data"]["imdb_review_count"])
            self.assertFalse(review_progress["data"]["has_more"])
            self.assertEqual(2, review_completed["data"]["batch_review_count"])
            self.assertEqual(2, review_completed["data"]["imported_review_count"])
            self.assertEqual(128, review_completed["data"]["imdb_review_count"])
            self.assertEqual(2, review_completed["data"]["importable_review_count"])
            self.assertTrue(review_completed["data"]["review_feed_exhausted"])
            self.assertFalse(review_completed["data"]["has_more"])
            self.assertEqual("HELPFULNESS_SCORE", review_completed["data"]["sort_by"])
            self.assertEqual("DESC", review_completed["data"]["sort_order"])
            self.assertEqual(2, review_completed["data"]["review_count"])
            self.assertEqual(2, review_completed["data"]["count"])

            connection = sqlite3.connect(db_path)
            title_count = connection.execute("SELECT COUNT(*) FROM titles").fetchone()[0]
            review_count = connection.execute("SELECT COUNT(*) FROM reviews").fetchone()[0]
            imdb_review_count = connection.execute(
                "SELECT imdb_review_count FROM titles WHERE id = ?",
                ("tt0133093",),
            ).fetchone()[0]
            review_match = connection.execute(
                "SELECT review_id FROM review_search WHERE review_search MATCH 'red*'"
            ).fetchone()[0]
            connection.close()

            self.assertEqual(1, title_count)
            self.assertEqual(2, review_count)
            self.assertEqual(128, imdb_review_count)
            self.assertEqual("rv0001", review_match)
            self.assertEqual("completed", doctor_events[-1]["event"])
            self.assertEqual(1, doctor_events[-1]["data"]["title_count"])
            self.assertEqual(2, doctor_events[-1]["data"]["review_count"])

    def test_sync_reviews_merge_keeps_existing_reviews(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            db_path = Path(temp_dir) / "worker.db"

            run_cli("sync-title", "--title-id", "tt0133093", db_path=db_path)

            connection = sqlite3.connect(db_path)
            connection.execute(
                """
                INSERT INTO reviews (
                    id, title_id, author_nickname, author_rating, helpful_up_votes, helpful_down_votes,
                    submission_date, summary, review_text, raw_json, fetched_at
                )
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                """,
                (
                    "rv0999",
                    "tt0133093",
                    "legacy_user",
                    8,
                    5,
                    0,
                    "2024-05-31",
                    "Legacy import",
                    "Legacy review remains searchable after merge.",
                    "{}",
                    "2026-03-24T00:00:00+00:00",
                ),
            )
            connection.execute(
                "INSERT INTO review_search (review_id, title_id, summary, review_text) VALUES (?, ?, ?, ?)",
                (
                    "rv0999",
                    "tt0133093",
                    "Legacy import",
                    "Legacy review remains searchable after merge.",
                ),
            )
            connection.commit()
            connection.close()

            merge_events = run_cli(
                "sync-reviews",
                "--title-id",
                "tt0133093",
                "--max-pages",
                "1",
                "--merge",
                db_path=db_path,
            )
            merge_completed = merge_events[-1]

            connection = sqlite3.connect(db_path)
            review_count = connection.execute(
                "SELECT COUNT(*) FROM reviews WHERE title_id = ?",
                ("tt0133093",),
            ).fetchone()[0]
            legacy_review = connection.execute(
                "SELECT review_id FROM review_search WHERE review_search MATCH 'legacy*'"
            ).fetchone()[0]
            connection.close()

            self.assertEqual("completed", merge_completed["event"])
            self.assertEqual(2, merge_completed["data"]["batch_review_count"])
            self.assertEqual(3, merge_completed["data"]["imported_review_count"])
            self.assertEqual(3, merge_completed["data"]["review_count"])
            self.assertEqual(3, merge_completed["data"]["count"])
            self.assertEqual(128, merge_completed["data"]["imdb_review_count"])
            self.assertEqual(3, merge_completed["data"]["importable_review_count"])
            self.assertTrue(merge_completed["data"]["review_feed_exhausted"])
            self.assertFalse(merge_completed["data"]["has_more"])
            self.assertEqual(3, review_count)
            self.assertEqual("rv0999", legacy_review)


if __name__ == "__main__":
    unittest.main()
