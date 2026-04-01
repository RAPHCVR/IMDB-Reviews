from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from test_support import SRC_ROOT

import sys

if str(SRC_ROOT) not in sys.path:
    sys.path.insert(0, str(SRC_ROOT))

from imdb_worker.http import ImdbClient
from imdb_worker.models import WorkerContext


class ImdbHttpHeaderTests(unittest.TestCase):
    def test_suggestion_headers_include_locale_and_country(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            context = WorkerContext(
                db_path=Path(temp_dir) / "worker.db",
                json_output=True,
                locale="fr-FR",
                country="FR",
                timeout=30,
                delay_ms=0,
                max_concurrent=1,
            )

            headers = ImdbClient(context)._suggestion_headers()

            self.assertEqual("fr-FR,en;q=0.9", headers["accept-language"])
            self.assertEqual("FR", headers["x-imdb-user-country"])
            self.assertEqual("fr-FR", headers["x-imdb-user-language"])


if __name__ == "__main__":
    unittest.main()
