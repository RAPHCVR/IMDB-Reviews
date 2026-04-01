from __future__ import annotations

import json
import sqlite3
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Iterable


class WorkerDatabase:
    def __init__(self, db_path: Path) -> None:
        self.db_path = db_path
        self.db_path.parent.mkdir(parents=True, exist_ok=True)
        self.connection = sqlite3.connect(self.db_path)
        self.connection.row_factory = sqlite3.Row
        self.connection.execute("PRAGMA foreign_keys = ON")
        self.connection.execute("PRAGMA journal_mode = WAL")
        self.connection.execute("PRAGMA synchronous = NORMAL")
        self.connection.execute("PRAGMA busy_timeout = 5000")
        self.connection.execute("PRAGMA temp_store = MEMORY")

    def ensure_schema(self) -> None:
        self.connection.executescript(
            """
            CREATE TABLE IF NOT EXISTS titles (
                id TEXT PRIMARY KEY,
                title TEXT NOT NULL,
                original_title TEXT,
                title_type TEXT,
                year INTEGER,
                end_year INTEGER,
                release_date TEXT,
                runtime_minutes INTEGER,
                rating REAL,
                vote_count INTEGER,
                imdb_review_count INTEGER,
                importable_review_count INTEGER,
                importable_review_count_source_total INTEGER,
                certificate TEXT,
                genres_json TEXT NOT NULL DEFAULT '[]',
                plot TEXT,
                image_url TEXT,
                image_width INTEGER,
                image_height INTEGER,
                image_caption TEXT,
                latest_trailer_id TEXT,
                production_stage TEXT,
                production_stage_id TEXT,
                languages_json TEXT NOT NULL DEFAULT '[]',
                countries_json TEXT NOT NULL DEFAULT '[]',
                raw_json TEXT,
                source_updated_at TEXT NOT NULL,
                details_last_synced_at TEXT,
                reviews_last_synced_at TEXT
            );

            CREATE TABLE IF NOT EXISTS reviews (
                id TEXT PRIMARY KEY,
                title_id TEXT NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
                author_nickname TEXT,
                author_rating REAL,
                helpful_up_votes INTEGER,
                helpful_down_votes INTEGER,
                submission_date TEXT,
                summary TEXT,
                review_text TEXT NOT NULL,
                raw_json TEXT,
                fetched_at TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_reviews_title_id ON reviews(title_id);

            CREATE TABLE IF NOT EXISTS charts (
                chart_name TEXT NOT NULL,
                title_id TEXT NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
                rank INTEGER NOT NULL,
                fetched_at TEXT NOT NULL,
                PRIMARY KEY (chart_name, title_id)
            );

            CREATE TABLE IF NOT EXISTS lists (
                list_id TEXT PRIMARY KEY,
                name TEXT,
                description TEXT,
                author_username TEXT,
                item_total INTEGER,
                metadata_json TEXT,
                fetched_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS list_items (
                list_id TEXT NOT NULL REFERENCES lists(list_id) ON DELETE CASCADE,
                title_id TEXT NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
                item_id TEXT,
                absolute_position INTEGER,
                added_at TEXT,
                item_description TEXT,
                fetched_at TEXT NOT NULL,
                PRIMARY KEY (list_id, title_id)
            );

            CREATE TABLE IF NOT EXISTS sync_state (
                key TEXT PRIMARY KEY,
                value TEXT,
                updated_at TEXT NOT NULL
            );

            CREATE VIRTUAL TABLE IF NOT EXISTS title_search USING fts5(title_id UNINDEXED, title, original_title, genres, plot);
            CREATE VIRTUAL TABLE IF NOT EXISTS review_search USING fts5(review_id UNINDEXED, title_id UNINDEXED, summary, review_text);
            """
        )
        self._ensure_column("titles", "imdb_review_count", "INTEGER")
        self._ensure_column("titles", "importable_review_count", "INTEGER")
        self._ensure_column("titles", "importable_review_count_source_total", "INTEGER")
        self.connection.commit()

    def close(self) -> None:
        self.connection.close()

    def upsert_title(self, title: dict[str, Any]) -> None:
        with self.connection:
            self._upsert_title(title)

    def _upsert_title(self, title: dict[str, Any]) -> None:
        now = _now()
        self.connection.execute(
            """
            INSERT INTO titles (
                id, title, original_title, title_type, year, end_year, release_date, runtime_minutes, rating, vote_count,
                imdb_review_count, certificate, genres_json, plot, image_url, image_width, image_height, image_caption, latest_trailer_id,
                production_stage, production_stage_id, languages_json, countries_json, raw_json, source_updated_at,
                details_last_synced_at, reviews_last_synced_at
            )
            VALUES (
                :id, :title, :original_title, :title_type, :year, :end_year, :release_date, :runtime_minutes, :rating, :vote_count,
                :imdb_review_count, :certificate, :genres_json, :plot, :image_url, :image_width, :image_height, :image_caption, :latest_trailer_id,
                :production_stage, :production_stage_id, :languages_json, :countries_json, :raw_json, :source_updated_at,
                :details_last_synced_at, :reviews_last_synced_at
            )
            ON CONFLICT(id) DO UPDATE SET
                title = excluded.title,
                original_title = excluded.original_title,
                title_type = excluded.title_type,
                year = excluded.year,
                end_year = excluded.end_year,
                release_date = excluded.release_date,
                runtime_minutes = excluded.runtime_minutes,
                rating = excluded.rating,
                vote_count = excluded.vote_count,
                imdb_review_count = COALESCE(excluded.imdb_review_count, titles.imdb_review_count),
                certificate = excluded.certificate,
                genres_json = excluded.genres_json,
                plot = excluded.plot,
                image_url = excluded.image_url,
                image_width = excluded.image_width,
                image_height = excluded.image_height,
                image_caption = excluded.image_caption,
                latest_trailer_id = excluded.latest_trailer_id,
                production_stage = excluded.production_stage,
                production_stage_id = excluded.production_stage_id,
                languages_json = excluded.languages_json,
                countries_json = excluded.countries_json,
                raw_json = excluded.raw_json,
                source_updated_at = excluded.source_updated_at,
                details_last_synced_at = COALESCE(excluded.details_last_synced_at, titles.details_last_synced_at),
                reviews_last_synced_at = COALESCE(excluded.reviews_last_synced_at, titles.reviews_last_synced_at)
            """,
            {
                "id": title["id"],
                "title": title["title"],
                "original_title": title.get("original_title"),
                "title_type": title.get("title_type"),
                "year": title.get("year"),
                "end_year": title.get("end_year"),
                "release_date": title.get("release_date"),
                "runtime_minutes": title.get("runtime_minutes"),
                "rating": title.get("rating"),
                "vote_count": title.get("vote_count"),
                "imdb_review_count": title.get("imdb_review_count"),
                "certificate": title.get("certificate"),
                "genres_json": json.dumps(title.get("genres", []), ensure_ascii=False),
                "plot": title.get("plot"),
                "image_url": title.get("image_url"),
                "image_width": title.get("image_width"),
                "image_height": title.get("image_height"),
                "image_caption": title.get("image_caption"),
                "latest_trailer_id": title.get("latest_trailer_id"),
                "production_stage": title.get("production_stage"),
                "production_stage_id": title.get("production_stage_id"),
                "languages_json": json.dumps(title.get("languages", []), ensure_ascii=False),
                "countries_json": json.dumps(title.get("countries", []), ensure_ascii=False),
                "raw_json": json.dumps(title, ensure_ascii=False),
                "source_updated_at": now,
                "details_last_synced_at": title.get("details_last_synced_at"),
                "reviews_last_synced_at": title.get("reviews_last_synced_at"),
            },
        )
        self.connection.execute("DELETE FROM title_search WHERE title_id = ?", (title["id"],))
        self.connection.execute(
            "INSERT INTO title_search (title_id, title, original_title, genres, plot) VALUES (?, ?, ?, ?, ?)",
            (
                title["id"],
                title["title"],
                title.get("original_title"),
                " ".join(title.get("genres", [])),
                title.get("plot"),
            ),
        )

    def replace_chart(self, chart_name: str, titles: Iterable[dict[str, Any]]) -> None:
        now = _now()
        with self.connection:
            self.connection.execute("DELETE FROM charts WHERE chart_name = ?", (chart_name,))
            for title in titles:
                self._upsert_title(title)
                self.connection.execute(
                    "INSERT INTO charts (chart_name, title_id, rank, fetched_at) VALUES (?, ?, ?, ?)",
                    (chart_name, title["id"], title["rank"], now),
                )

    def replace_list(self, metadata: dict[str, Any], titles: Iterable[dict[str, Any]]) -> None:
        now = _now()
        with self.connection:
            self.connection.execute(
                """
                INSERT INTO lists (list_id, name, description, author_username, item_total, metadata_json, fetched_at)
                VALUES (?, ?, ?, ?, ?, ?, ?)
                ON CONFLICT(list_id) DO UPDATE SET
                    name = excluded.name,
                    description = excluded.description,
                    author_username = excluded.author_username,
                    item_total = excluded.item_total,
                    metadata_json = excluded.metadata_json,
                    fetched_at = excluded.fetched_at
                """,
                (
                    metadata["id"],
                    metadata.get("name"),
                    metadata.get("description"),
                    metadata.get("author_username"),
                    metadata.get("item_total"),
                    json.dumps(metadata, ensure_ascii=False),
                    now,
                ),
            )
            self.connection.execute("DELETE FROM list_items WHERE list_id = ?", (metadata["id"],))
            for title in titles:
                self._upsert_title(title)
                self.connection.execute(
                    """
                    INSERT INTO list_items (list_id, title_id, item_id, absolute_position, added_at, item_description, fetched_at)
                    VALUES (?, ?, ?, ?, ?, ?, ?)
                    """,
                    (
                        metadata["id"],
                        title["id"],
                        title.get("item_id"),
                        title.get("absolute_position"),
                        title.get("added_at"),
                        title.get("item_description"),
                        now,
                    ),
                )

    def replace_reviews(
        self,
        title_id: str,
        reviews: Iterable[dict[str, Any]],
        imdb_review_count: int | None = None,
    ) -> int:
        now = _now()
        with self.connection:
            self.connection.execute("DELETE FROM reviews WHERE title_id = ?", (title_id,))
            self.connection.execute("DELETE FROM review_search WHERE title_id = ?", (title_id,))
            for review in reviews:
                self._upsert_review(title_id, review, now)
            return self._update_reviews_sync_metadata(title_id, now, imdb_review_count)

    def upsert_reviews(
        self,
        title_id: str,
        reviews: Iterable[dict[str, Any]],
        imdb_review_count: int | None = None,
    ) -> int:
        now = _now()
        with self.connection:
            for review in reviews:
                self._upsert_review(title_id, review, now)
            return self._update_reviews_sync_metadata(title_id, now, imdb_review_count)

    def set_title_imdb_review_count(self, title_id: str, imdb_review_count: int | None) -> None:
        if imdb_review_count is None:
            return

        with self.connection:
            self.connection.execute(
                "UPDATE titles SET imdb_review_count = ? WHERE id = ?",
                (imdb_review_count, title_id),
            )

    def set_title_importable_review_count(
        self,
        title_id: str,
        importable_review_count: int | None,
        source_total: int | None,
    ) -> None:
        with self.connection:
            self.connection.execute(
                """
                UPDATE titles
                SET importable_review_count = ?, importable_review_count_source_total = ?
                WHERE id = ?
                """,
                (importable_review_count, source_total, title_id),
            )

    def set_sync_state(self, key: str, value: str) -> None:
        now = _now()
        with self.connection:
            self.connection.execute(
                "INSERT INTO sync_state (key, value, updated_at) VALUES (?, ?, ?) "
                "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
                (key, value, now),
            )

    def delete_sync_state(self, key: str) -> None:
        with self.connection:
            self.connection.execute("DELETE FROM sync_state WHERE key = ?", (key,))

    def get_sync_state(self, key: str) -> str | None:
        row = self.connection.execute("SELECT value FROM sync_state WHERE key = ?", (key,)).fetchone()
        return None if row is None else str(row["value"])

    def counts(self) -> dict[str, int]:
        row = self.connection.execute(
            """
            SELECT
                (SELECT COUNT(*) FROM titles) AS title_count,
                (SELECT COUNT(*) FROM reviews) AS review_count,
                (SELECT COUNT(*) FROM charts) AS chart_item_count,
                (SELECT COUNT(*) FROM lists) AS list_count
            """
        ).fetchone()
        assert row is not None
        return {
            "title_count": int(row["title_count"]),
            "review_count": int(row["review_count"]),
            "chart_item_count": int(row["chart_item_count"]),
            "list_count": int(row["list_count"]),
        }

    def _upsert_review(self, title_id: str, review: dict[str, Any], fetched_at: str) -> None:
        self.connection.execute(
            """
            INSERT INTO reviews (
                id, title_id, author_nickname, author_rating, helpful_up_votes, helpful_down_votes,
                submission_date, summary, review_text, raw_json, fetched_at
            )
            VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
            ON CONFLICT(id) DO UPDATE SET
                title_id = excluded.title_id,
                author_nickname = excluded.author_nickname,
                author_rating = excluded.author_rating,
                helpful_up_votes = excluded.helpful_up_votes,
                helpful_down_votes = excluded.helpful_down_votes,
                submission_date = excluded.submission_date,
                summary = excluded.summary,
                review_text = excluded.review_text,
                raw_json = excluded.raw_json,
                fetched_at = excluded.fetched_at
            """,
            (
                review["id"],
                title_id,
                review.get("author_nickname"),
                review.get("author_rating"),
                review.get("helpful_up_votes"),
                review.get("helpful_down_votes"),
                review.get("submission_date"),
                review.get("summary"),
                review.get("review_text") or "",
                json.dumps(review, ensure_ascii=False),
                fetched_at,
            ),
        )
        self.connection.execute("DELETE FROM review_search WHERE review_id = ?", (review["id"],))
        self.connection.execute(
            "INSERT INTO review_search (review_id, title_id, summary, review_text) VALUES (?, ?, ?, ?)",
            (
                review["id"],
                title_id,
                review.get("summary"),
                review.get("review_text") or "",
            ),
        )

    def _update_reviews_sync_metadata(
        self,
        title_id: str,
        now: str,
        imdb_review_count: int | None = None,
    ) -> int:
        inserted = self.connection.execute(
            "SELECT COUNT(*) FROM reviews WHERE title_id = ?",
            (title_id,),
        ).fetchone()[0]
        if imdb_review_count is None:
            self.connection.execute(
                "UPDATE titles SET reviews_last_synced_at = ? WHERE id = ?",
                (now, title_id),
            )
        else:
            self.connection.execute(
                "UPDATE titles SET reviews_last_synced_at = ?, imdb_review_count = ? WHERE id = ?",
                (now, imdb_review_count, title_id),
            )
        self.connection.execute(
            "INSERT INTO sync_state (key, value, updated_at) VALUES (?, ?, ?) "
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            (f"reviews:{title_id}:count", str(inserted), now),
        )
        return int(inserted)

    def _ensure_column(self, table_name: str, column_name: str, column_sql: str) -> None:
        existing_columns = {
            str(row["name"]).casefold()
            for row in self.connection.execute(f"PRAGMA table_info({table_name})")
        }
        if column_name.casefold() in existing_columns:
            return

        self.connection.execute(
            f"ALTER TABLE {table_name} ADD COLUMN {column_name} {column_sql}"
        )


def _now() -> str:
    return datetime.now(timezone.utc).isoformat()
