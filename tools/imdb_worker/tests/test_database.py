from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from test_support import SRC_ROOT

if str(SRC_ROOT) not in __import__("sys").path:
    __import__("sys").path.insert(0, str(SRC_ROOT))

from imdb_worker.database import WorkerDatabase


class WorkerDatabaseTests(unittest.TestCase):
    def test_upsert_title_and_replace_reviews_keep_fts_indexes_searchable(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            database = WorkerDatabase(Path(temp_dir) / "worker.db")
            database.ensure_schema()

            database.upsert_title(
                {
                    "id": "tt0133093",
                    "title": "The Matrix",
                    "original_title": "The Matrix",
                    "title_type": "movie",
                    "year": 1999,
                    "genres": ["Action", "Sci-Fi"],
                    "plot": "A hacker learns the truth about reality.",
                    "languages": ["English"],
                    "countries": ["United States"],
                }
            )
            imported_review_count = database.replace_reviews(
                "tt0133093",
                [
                    {
                        "id": "rv0001",
                        "summary": "The red pill still works",
                        "review_text": "A sharp sci-fi story about choice and reality.",
                        "helpful_up_votes": 10,
                    },
                    {
                        "id": "rv0002",
                        "summary": "Still groundbreaking",
                        "review_text": "Reality bending action with unforgettable ideas.",
                        "helpful_up_votes": 7,
                    },
                ],
                imdb_review_count=128,
            )

            title_match = database.connection.execute(
                "SELECT title_id FROM title_search WHERE title_search MATCH 'Matrix*'"
            ).fetchone()
            review_match = database.connection.execute(
                "SELECT review_id FROM review_search WHERE review_search MATCH 'reality*'"
            ).fetchone()
            title_row = database.connection.execute(
                "SELECT imdb_review_count FROM titles WHERE id = ?",
                ("tt0133093",),
            ).fetchone()

            self.assertIsNotNone(title_match)
            self.assertEqual("tt0133093", title_match["title_id"])
            self.assertIsNotNone(review_match)
            self.assertEqual("rv0001", review_match["review_id"])
            self.assertEqual(2, imported_review_count)
            self.assertIsNotNone(title_row)
            self.assertEqual(128, title_row["imdb_review_count"])
            self.assertEqual(
                {
                    "title_count": 1,
                    "review_count": 2,
                    "chart_item_count": 0,
                    "list_count": 0,
                },
                database.counts(),
            )
            self.assertEqual("2", database.get_sync_state("reviews:tt0133093:count"))

            database.close()

    def test_upsert_reviews_updates_existing_rows_without_deleting_other_reviews(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            database = WorkerDatabase(Path(temp_dir) / "worker.db")
            database.ensure_schema()

            database.upsert_title(
                {
                    "id": "tt0133093",
                    "title": "The Matrix",
                    "original_title": "The Matrix",
                    "title_type": "movie",
                    "year": 1999,
                    "genres": ["Action", "Sci-Fi"],
                    "plot": "A hacker learns the truth about reality.",
                    "languages": ["English"],
                    "countries": ["United States"],
                }
            )
            database.replace_reviews(
                "tt0133093",
                [
                    {
                        "id": "rv0001",
                        "summary": "Original summary",
                        "review_text": "Original review text",
                        "helpful_up_votes": 1,
                    },
                    {
                        "id": "rv0002",
                        "summary": "Second review",
                        "review_text": "Another review body",
                        "helpful_up_votes": 2,
                    },
                ],
                imdb_review_count=128,
            )

            imported_review_count = database.upsert_reviews(
                "tt0133093",
                [
                    {
                        "id": "rv0001",
                        "summary": "Updated summary",
                        "review_text": "Updated reality-bending review",
                        "helpful_up_votes": 10,
                    }
                ],
                imdb_review_count=130,
            )

            rows = database.connection.execute(
                "SELECT id, summary, helpful_up_votes FROM reviews WHERE title_id = ? ORDER BY id",
                ("tt0133093",),
            ).fetchall()
            review_match = database.connection.execute(
                "SELECT review_id FROM review_search WHERE review_search MATCH 'updated*'"
            ).fetchone()
            title_row = database.connection.execute(
                "SELECT imdb_review_count FROM titles WHERE id = ?",
                ("tt0133093",),
            ).fetchone()

            self.assertEqual(2, len(rows))
            self.assertEqual("Updated summary", rows[0]["summary"])
            self.assertEqual(10, rows[0]["helpful_up_votes"])
            self.assertEqual("rv0002", rows[1]["id"])
            self.assertIsNotNone(review_match)
            self.assertEqual("rv0001", review_match["review_id"])
            self.assertEqual(2, imported_review_count)
            self.assertIsNotNone(title_row)
            self.assertEqual(130, title_row["imdb_review_count"])
            self.assertEqual("2", database.get_sync_state("reviews:tt0133093:count"))

            database.close()

    def test_set_title_importable_review_count_persists_accessible_feed_metadata(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            database = WorkerDatabase(Path(temp_dir) / "worker.db")
            database.ensure_schema()

            database.upsert_title(
                {
                    "id": "tt38268282",
                    "title": "Steel Ball Run",
                    "original_title": "Steel Ball Run",
                    "title_type": "tvSeries",
                    "year": 2025,
                    "genres": ["Adventure"],
                    "plot": "Across America on horseback.",
                    "languages": ["Japanese"],
                    "countries": ["Japan"],
                }
            )

            database.set_title_importable_review_count("tt38268282", 627, 628)

            title_row = database.connection.execute(
                "SELECT importable_review_count, importable_review_count_source_total FROM titles WHERE id = ?",
                ("tt38268282",),
            ).fetchone()

            self.assertIsNotNone(title_row)
            self.assertEqual(627, title_row["importable_review_count"])
            self.assertEqual(628, title_row["importable_review_count_source_total"])

            database.close()


if __name__ == "__main__":
    unittest.main()
