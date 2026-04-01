from __future__ import annotations

import sys
import unittest

from test_support import SRC_ROOT

if str(SRC_ROOT) not in sys.path:
    sys.path.insert(0, str(SRC_ROOT))

from imdb_worker.commands.charts import _normalize_chart_title
from imdb_worker.commands.title_details import _format_release_date, _normalize_title


class WorkerNormalizationTests(unittest.TestCase):
    def test_title_detail_normalization_formats_release_date_and_runtime(self) -> None:
        normalized = _normalize_title(
            {
                "id": "tt0133093",
                "titleText": {"text": "The Matrix"},
                "originalTitleText": {"text": "The Matrix"},
                "titleType": {"text": "movie"},
                "releaseYear": {"year": 1999, "endYear": None},
                "releaseDate": {"year": 1999, "month": 3, "day": 31},
                "runtime": {"seconds": 8160},
                "ratingsSummary": {"aggregateRating": 8.7, "voteCount": 2100000},
                "genres": {"genres": [{"text": "Action"}, {"text": "Sci-Fi"}]},
                "plot": {"plotText": {"plainText": "A hacker learns the truth about reality."}},
                "primaryImage": {"url": "https://example.test/matrix.jpg", "width": 1000, "height": 1500, "caption": {"plainText": "Poster"}},
                "certificate": {"rating": "R"},
                "spokenLanguages": {"spokenLanguages": [{"text": "English"}]},
                "countriesOfOrigin": {"countries": [{"text": "United States"}]},
                "productionStatus": {"currentProductionStage": {"text": "Released", "id": "released"}},
                "latestTrailer": {"id": "vi0001"},
            }
        )

        self.assertEqual("1999-03-31", normalized["release_date"])
        self.assertEqual(136, normalized["runtime_minutes"])
        self.assertEqual(["Action", "Sci-Fi"], normalized["genres"])
        self.assertEqual(["English"], normalized["languages"])
        self.assertEqual(["United States"], normalized["countries"])

    def test_chart_normalization_uses_chart_rank_and_defaults_missing_day_month(self) -> None:
        normalized = _normalize_chart_title(
            {
                "currentRank": 5,
                "node": {
                    "id": "tt0111161",
                    "titleText": {"text": "The Shawshank Redemption"},
                    "originalTitleText": {"text": "The Shawshank Redemption"},
                    "titleType": {"text": "movie"},
                    "primaryImage": {"url": "https://example.test/shawshank.jpg"},
                    "releaseYear": {"year": 1994, "endYear": None},
                    "releaseDate": {"year": 1994},
                    "ratingsSummary": {"aggregateRating": 9.3, "voteCount": 2800000},
                    "runtime": {"seconds": 8520},
                    "certificate": {"rating": "R"},
                    "titleGenres": {"genres": [{"genre": {"text": "Drama"}}]},
                    "plot": {"plotText": {"plainText": "Hope inside prison walls."}},
                    "latestTrailer": {"id": "vi0002"},
                    "productionStatus": {"currentProductionStage": {"id": "released", "text": "Released"}},
                },
            },
            "top",
        )

        self.assertEqual(5, normalized["rank"])
        self.assertEqual("1994-01-01", normalized["release_date"])
        self.assertEqual(142, normalized["runtime_minutes"])
        self.assertEqual(["Drama"], normalized["genres"])
        self.assertEqual("top", normalized["chart"])
        self.assertEqual("1994-01-01", _format_release_date({"year": 1994}))


if __name__ == "__main__":
    unittest.main()
