#!/usr/bin/env python3
"""Tests of scripts/installs_table.py: a whole run on a report, with each kind of line end."""

from __future__ import annotations

import json
import pathlib
import sys
import tempfile
import unittest
import unittest.mock

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent))

import installs_table  # noqa: E402

REPORT = ["# Unsupported resources", "", "Intro.", "", "## Summary", "", "Text.", ""]
PREVIOUS = [
    "# Unsupported resources",
    "",
    "## Installs checked",
    "",
    "| System | Game version | Scanned (UTC) | Packages | Failed to open | Resources | Problems |",
    "|---|---|---|---:|---:|---:|---:|",
    "| Linux | 1.0 | 2026-01-01 | 1 | 0 | 2 | 0 |",
    "| Windows | 1.0 | 2026-01-02 | 3 | 0 | 4 | 0 |",
    "",
    "## Summary",
    "",
]
SCAN = {"generatedUtc": "2026-12-26T10:00:00Z", "packagesScanned": 1234, "failedPackages": [], "resources": 5678901,
        "problemResources": 2}
EXPECTED = [
    "# Unsupported resources",
    "",
    "Intro.",
    "",
    "## Installs checked",
    "",
    "Each row is the latest run of this report on one system. A run replaces the row of its own system and",
    "keeps the others. The sections below come from the latest run: Linux, 2026-12-26.",
    "",
    "| System | Game version | Scanned (UTC) | Packages | Failed to open | Resources | Problems |",
    "|---|---|---|---:|---:|---:|---:|",
    "| Linux | unknown | 2026-12-26 | 1,234 | 0 | 5,678,901 | 2 |",
    "| Windows | 1.0 | 2026-01-02 | 3 | 0 | 4 | 0 |",
    "",
    "## Summary",
    "",
    "Text.",
    "",
]


class MainTests(unittest.TestCase):
    def run_main(self, line_end: str) -> bytes:
        with tempfile.TemporaryDirectory() as folder:
            root = pathlib.Path(folder)
            doc, previous, scan, game = root / "new.md", root / "old.md", root / "scan.json", root / "game"
            game.mkdir()
            doc.write_bytes(line_end.join(REPORT).encode("utf-8"))
            previous.write_bytes(line_end.join(PREVIOUS).encode("utf-8"))
            scan.write_text(json.dumps(SCAN), encoding="utf-8")
            argv = ["installs_table.py", "--doc", str(doc), "--json", str(scan), "--game-dir", str(game),
                    "--previous", str(previous)]
            with unittest.mock.patch.object(sys, "argv", argv), \
                    unittest.mock.patch.object(installs_table, "current_system", return_value="Linux"):
                installs_table.main()
            return doc.read_bytes()

    def test_a_report_with_unix_line_ends_keeps_them(self) -> None:
        self.assertEqual(self.run_main("\n"), "\n".join(EXPECTED).encode("utf-8"))

    def test_a_report_with_windows_line_ends_keeps_them(self) -> None:
        self.assertEqual(self.run_main("\r\n"), "\r\n".join(EXPECTED).encode("utf-8"))


if __name__ == "__main__":
    unittest.main()
