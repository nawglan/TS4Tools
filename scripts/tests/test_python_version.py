#!/usr/bin/env python3
"""Tests that each script of the scripts folder loads on the Python that runs the tests.

The scripts must run on the Python version of the game, 3.7 (DECISIONS.md D-0017). CI runs these tests on that
version. A script that uses newer syntax, or an annotation that Python 3.7 cannot evaluate, then fails to load here.
A call of a newer library function fails only in a test that runs the line, so the load is not the whole check.
"""

from __future__ import annotations

import importlib.util
import pathlib
import unittest

SCRIPTS = pathlib.Path(__file__).resolve().parent.parent


def script_files() -> list:
    return sorted(SCRIPTS.glob("*.py")) + sorted((SCRIPTS / "tests").glob("*.py"))


class LoadTests(unittest.TestCase):
    def test_the_folder_has_the_scripts(self) -> None:
        names = [path.name for path in script_files()]
        for name in ("asm_batch.py", "catalog_tag_table.py", "game_tuning_types.py", "installs_table.py", "third_party_notices.py"):
            self.assertIn(name, names)

    def test_each_script_loads(self) -> None:
        # Each script runs its work under `if __name__ == "__main__"`, so a load under another name runs no command.
        for path in script_files():
            with self.subTest(script=path.name):
                spec = importlib.util.spec_from_file_location("loaded_" + path.stem, path)
                module = importlib.util.module_from_spec(spec)
                spec.loader.exec_module(module)


if __name__ == "__main__":
    unittest.main()
