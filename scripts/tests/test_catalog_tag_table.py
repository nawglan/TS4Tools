#!/usr/bin/env python3
"""Tests of scripts/catalog_tag_table.py: the table from a small SimData XML and a small existing table."""

from __future__ import annotations

import io
import pathlib
import sys
import tempfile
import unittest
import unittest.mock

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent))

import catalog_tag_table  # noqa: E402


def pair(name: str, value: int) -> str:
    return ('        <U type="Object" schema="EnumNameValuePair">\n          <T name="Name">{}</T>\n'
            '          <T name="Value">{}</T>\n        </U>\n').format(name, value)


def simdata(categories: list, tags: list) -> str:
    def instance(name: str, pairs: list) -> str:
        return ('    <I name="{}" schema="{}" type="Object">\n      <L name="_elements">\n      </L>\n'
                '      <L name="EnumNameValuePairs">\n{}      </L>\n    </I>\n').format(
                    name, name, "".join(pair(n, v) for n, v in pairs))
    return ('<?xml version="1.0" encoding="utf-8"?>\n<SimData version="0x00000101" u="0x00000000">\n  <Instances>\n'
            + instance("tag.TagCategory", [("INVALID", 0)] + (categories or [("Mood", 64)]))
            + instance("tag.Tag", [("INVALID", 0)] + tags) + "  </Instances>\n</SimData>\n")


EXISTING = """\
namespace X;

internal static class CatalogTagData
{
    internal static readonly (uint Index, string Value)[] Categories =
    [
        (0x40, "Mood"),
        (0x43, "Theme"),
    ];

    internal static readonly (uint Index, string Value)[] Tags =
    [
        (0x40, "Mood_Optimism"),
        (0x41, "Color_Red"),
        (0x301F, "Occult_Alien"),
    ];
}
"""

GAME = simdata(
    [("Mood", 64), ("Color", 65)],
    [("Mood_Optimism", 64), ("Color_Crimson", 65), ("Occult_Alien", 3005), ("Occult_Fairy", 3305), ("Func_Jacko'lantern", 9)])


class ReadPairsTests(unittest.TestCase):
    def test_reads_both_lists_and_leaves_out_invalid(self) -> None:
        result = catalog_tag_table.read_pairs(GAME)
        self.assertEqual(result["Categories"], [(64, "Mood"), (65, "Color")])
        self.assertEqual(result["Tags"][:3], [(64, "Mood_Optimism"), (65, "Color_Crimson"), (3005, "Occult_Alien")])
        self.assertEqual(len(result["Tags"]), 5)

    def test_two_names_for_one_value_are_an_error(self) -> None:
        with self.assertRaisesRegex(catalog_tag_table.TableError, "value 7 has two names, 'A_One' and 'A_Two'"):
            catalog_tag_table.read_pairs(simdata([], [("A_One", 7), ("A_Two", 7)]))

    def test_names_that_differ_only_in_case_are_an_error(self) -> None:
        with self.assertRaisesRegex(catalog_tag_table.TableError, "differ only in letter case"):
            catalog_tag_table.read_pairs(simdata([], [("A_One", 7), ("a_one", 8)]))

    def test_a_name_with_a_quote_is_an_error(self) -> None:
        with self.assertRaisesRegex(catalog_tag_table.TableError, "character that the table does not write"):
            catalog_tag_table.read_pairs(simdata([], [('A"B', 7)]))

    def test_a_name_that_ends_with_a_line_break_is_an_error(self) -> None:
        # The table writes a name between quotes with no escape, so a line break would give C# that does not compile.
        with self.assertRaisesRegex(catalog_tag_table.TableError, "character that the table does not write"):
            catalog_tag_table.read_pairs(simdata([], [("A_One&#10;", 7)]))

    def test_a_value_beyond_32_bits_is_an_error(self) -> None:
        with self.assertRaisesRegex(catalog_tag_table.TableError, "does not fit in 32 bits"):
            catalog_tag_table.read_pairs(simdata([], [("A_One", 0x100000000)]))

    def test_a_missing_instance_is_an_error(self) -> None:
        with self.assertRaisesRegex(catalog_tag_table.TableError, "no instance 'tag.Tag'"):
            catalog_tag_table.read_pairs('<SimData><Instances><I name="tag.TagCategory"><L name="EnumNameValuePairs">'
                                         '<U><T name="Name">Mood</T><T name="Value">64</T></U></L></I></Instances></SimData>')


class MergeTests(unittest.TestCase):
    def test_game_wins_and_legacy_only_values_stay(self) -> None:
        game = catalog_tag_table.read_pairs(GAME)
        existing = catalog_tag_table.read_table(EXISTING)
        merged, legacy_only, changed = catalog_tag_table.merge(game, existing)
        self.assertEqual(changed["Tags"], [(65, "Color_Red", "Color_Crimson")])
        self.assertEqual(legacy_only["Tags"], [(0x301F, "Occult_Alien")])
        self.assertEqual(legacy_only["Categories"], [(0x43, "Theme")])
        # The same name stays under the old value and the new one.
        self.assertIn((0x301F, "Occult_Alien", True), merged["Tags"])
        self.assertIn((3005, "Occult_Alien", False), merged["Tags"])
        self.assertEqual([v for v, _, _ in merged["Tags"]], sorted(v for v, _, _ in merged["Tags"]))


class RenderTests(unittest.TestCase):
    def test_output_is_stable_and_marks_legacy_only_lines(self) -> None:
        game = catalog_tag_table.read_pairs(GAME)
        merged = catalog_tag_table.merge(game, catalog_tag_table.read_table(EXISTING))[0]
        text = catalog_tag_table.render(merged, "9.9")
        self.assertIn("game version 9.9.", text)
        self.assertIn('        (0x301F, "Occult_Alien"), // legacy only\n', text)
        self.assertIn('        (0xBBD, "Occult_Alien"),\n', text)
        self.assertIn('        (0x9, "Func_Jacko\'lantern"),\n', text)
        self.assertTrue(text.endswith("    ];\n}\n"))
        # The output is a table that the script reads back: a second run gives the same file.
        again = catalog_tag_table.merge(game, catalog_tag_table.read_table(text))[0]
        self.assertEqual(catalog_tag_table.render(again, "9.9"), text)

    def test_missing_array_in_the_existing_table_is_an_error(self) -> None:
        with self.assertRaisesRegex(catalog_tag_table.TableError, "no array 'Categories'"):
            catalog_tag_table.read_table("class X { }")


class MainTests(unittest.TestCase):
    def test_xml_option_writes_the_file(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            xml = pathlib.Path(folder) / "tag.xml"
            xml.write_text(GAME, encoding="utf-8")
            output = pathlib.Path(folder) / "CatalogTagData.cs"
            output.write_text(EXISTING, encoding="utf-8")
            stderr, sys.stderr = sys.stderr, io.StringIO()
            try:
                code = catalog_tag_table.main(["--xml", str(xml), "--output", str(output), "--game-version", "1.2"])
                messages = sys.stderr.getvalue()
            finally:
                sys.stderr = stderr
            self.assertEqual(code, 0)
            self.assertIn("1 names changed", messages)
            self.assertIn('(0x41, "Color_Crimson")', output.read_text(encoding="utf-8"))

    def run_main(self, arguments: list) -> tuple:
        stderr, sys.stderr = sys.stderr, io.StringIO()
        try:
            code = catalog_tag_table.main(arguments)
            return code, sys.stderr.getvalue()
        finally:
            sys.stderr = stderr

    def test_a_failed_write_keeps_the_old_table_and_gives_a_message(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            xml = pathlib.Path(folder) / "tag.xml"
            xml.write_text(GAME, encoding="utf-8")
            output = pathlib.Path(folder) / "CatalogTagData.cs"
            output.write_text(EXISTING, encoding="utf-8")
            with unittest.mock.patch("os.replace", side_effect=OSError("disk full")):
                code, messages = self.run_main(["--xml", str(xml), "--output", str(output), "--game-version", "1.2"])
            self.assertEqual(code, 1)
            self.assertEqual(messages, "error: cannot write the table {}: disk full\n".format(output))
            self.assertEqual(output.read_text(encoding="utf-8"), EXISTING)
            self.assertEqual(sorted(p.name for p in pathlib.Path(folder).iterdir()), ["CatalogTagData.cs", "tag.xml"])

    def test_an_output_folder_that_does_not_exist_gives_a_message(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            xml = pathlib.Path(folder) / "tag.xml"
            xml.write_text(GAME, encoding="utf-8")
            existing = pathlib.Path(folder) / "CatalogTagData.cs"
            existing.write_text(EXISTING, encoding="utf-8")
            output = pathlib.Path(folder) / "no" / "x.cs"
            code, messages = self.run_main(["--xml", str(xml), "--output", str(output), "--existing", str(existing),
                                            "--game-version", "1.2"])
            self.assertEqual(code, 1)
            self.assertTrue(messages.startswith("error: cannot write the table {}: ".format(output)), messages)

    def test_without_an_existing_table_it_stops_and_names_the_option(self) -> None:
        # A table that is made from the game alone loses the legacy-only entries, so a wrong --output is an error.
        with tempfile.TemporaryDirectory() as folder:
            xml = pathlib.Path(folder) / "tag.xml"
            xml.write_text(GAME, encoding="utf-8")
            output = pathlib.Path(folder) / "typo.cs"
            code, messages = self.run_main(["--xml", str(xml), "--output", str(output), "--game-version", "1.2"])
            self.assertEqual(code, 1)
            self.assertEqual(messages, "error: the existing table {} is not a file: the script keeps its legacy-only "
                             "entries, so give --existing <file> with the current CatalogTagData.cs\n".format(output))
            self.assertFalse(output.exists())

    def test_existing_option_keeps_the_legacy_only_entries_in_a_new_output(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            xml = pathlib.Path(folder) / "tag.xml"
            xml.write_text(GAME, encoding="utf-8")
            existing = pathlib.Path(folder) / "CatalogTagData.cs"
            existing.write_text(EXISTING, encoding="utf-8")
            output = pathlib.Path(folder) / "new.cs"
            code, messages = self.run_main(["--xml", str(xml), "--output", str(output), "--existing", str(existing),
                                            "--game-version", "1.2"])
            self.assertEqual(code, 0, messages)
            text = output.read_text(encoding="utf-8")
            self.assertIn('(0x301F, "Occult_Alien"), // legacy only', text)
            self.assertIn('(0x43, "Theme"), // legacy only', text)
            self.assertEqual(existing.read_text(encoding="utf-8"), EXISTING)

    def test_xml_without_a_game_version_stops_and_names_the_option(self) -> None:
        import os
        with tempfile.TemporaryDirectory() as folder:
            xml = pathlib.Path(folder) / "tag.xml"
            xml.write_text(GAME, encoding="utf-8")
            output = pathlib.Path(folder) / "CatalogTagData.cs"
            output.write_text(EXISTING, encoding="utf-8")
            with unittest.mock.patch.dict("os.environ", {}, clear=False):
                os.environ.pop("TS4TOOLS_GAME_DIR", None)
                code, messages = self.run_main(["--xml", str(xml), "--output", str(output)])
            self.assertEqual(code, 1)
            self.assertEqual(messages, "error: the game version is not known (--xml with no game folder): give "
                             "--game-version <text>\n")
            self.assertEqual(output.read_text(encoding="utf-8"), EXISTING)

    def test_xml_that_is_not_utf8_gives_a_message(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            xml = pathlib.Path(folder) / "tag.xml"
            xml.write_bytes(b"\xff\xfe\x00bad")
            code, messages = self.run_main(["--xml", str(xml), "--output", str(pathlib.Path(folder) / "x.cs")])
            self.assertEqual(code, 1)
            self.assertTrue(messages.startswith("error: the --xml file {} is not UTF-8 text: ".format(xml)), messages)

    def test_an_existing_table_that_is_not_utf8_gives_a_message_that_names_it(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            xml = pathlib.Path(folder) / "tag.xml"
            xml.write_text(GAME, encoding="utf-8")
            output = pathlib.Path(folder) / "CatalogTagData.cs"
            output.write_bytes(b"\xff\xfe\x00bad")
            code, messages = self.run_main(["--xml", str(xml), "--output", str(output), "--game-version", "1.2"])
            self.assertEqual(code, 1)
            self.assertTrue(
                messages.startswith("error: the existing table {} is not UTF-8 text: ".format(output)), messages)
            self.assertEqual(output.read_bytes(), b"\xff\xfe\x00bad")

    def test_a_ts4tools_path_that_is_no_file_is_an_error_and_no_other_build_is_taken(self) -> None:
        import os
        with unittest.mock.patch("shutil.which", return_value="/usr/bin/true"):
            with self.assertRaises(catalog_tag_table.TableError) as explicit:
                catalog_tag_table.find_ts4tools("/no/such/ts4tools")
            with unittest.mock.patch.dict("os.environ", {"TS4TOOLS": "/no/such/tool"}, clear=False):
                with self.assertRaises(catalog_tag_table.TableError) as variable:
                    catalog_tag_table.find_ts4tools(None)
        self.assertEqual(str(explicit.exception), "--ts4tools names /no/such/ts4tools, which is not a file")
        self.assertEqual(str(variable.exception), "the variable TS4TOOLS names /no/such/tool, which is not a file")

    def test_a_ts4tools_that_cannot_run_gives_a_message_that_names_it(self) -> None:
        import os
        with tempfile.TemporaryDirectory() as folder:
            package = pathlib.Path(folder) / catalog_tag_table.PACKAGE
            package.parent.mkdir(parents=True)
            package.write_bytes(b"")
            with unittest.mock.patch("subprocess.run", side_effect=PermissionError(13, "Permission denied")):
                with self.assertRaises(catalog_tag_table.TableError) as error:
                    catalog_tag_table.extract_xml(pathlib.Path(folder), "/x/ts4tools")
        self.assertEqual(str(error.exception),
                         "cannot run the ts4tools command /x/ts4tools: [Errno 13] Permission denied")

    def test_a_relative_game_folder_reaches_ts4tools_as_an_absolute_path(self) -> None:
        import os
        import subprocess
        with tempfile.TemporaryDirectory() as folder:
            package = pathlib.Path(folder) / "game" / catalog_tag_table.PACKAGE
            package.parent.mkdir(parents=True)
            package.write_bytes(b"")
            seen = []

            def fake_run(command, cwd, **options):
                # ts4tools writes UTF-8 on every system, so the script must not decode with the locale encoding.
                self.assertEqual((options.get("encoding"), options.get("errors")), ("utf-8", "replace"))
                self.assertNotIn("universal_newlines", options)
                seen.append(command[2])
                (pathlib.Path(cwd) / "x.SimData.xml").write_text(GAME, encoding="utf-8")
                return subprocess.CompletedProcess(command, 0, "", "")

            before = os.getcwd()
            os.chdir(folder)
            try:
                with unittest.mock.patch("subprocess.run", side_effect=fake_run):
                    text = catalog_tag_table.extract_xml(pathlib.Path("game"), "ts4tools")
            finally:
                os.chdir(before)
            self.assertEqual(text, GAME)
            self.assertTrue(os.path.isabs(seen[0]), seen[0])
            self.assertEqual(os.path.realpath(seen[0]), os.path.realpath(str(package)))

    def test_the_newest_build_of_the_checkout_comes_before_path(self) -> None:
        import os
        with tempfile.TemporaryDirectory() as folder:
            builds = pathlib.Path(folder) / "src" / "TS4Tools.Cli" / "bin"
            release = builds / "Release" / "net10.0" / "ts4tools"
            debug = builds / "Debug" / "net10.0" / "ts4tools"
            for build in (release, debug):
                build.parent.mkdir(parents=True)
                build.write_bytes(b"")
            os.utime(str(release), (1000, 1000))
            os.utime(str(debug), (2000, 2000))
            on_path = pathlib.Path(folder) / "old" / "ts4tools"
            on_path.parent.mkdir()
            on_path.write_bytes(b"")
            with unittest.mock.patch.object(catalog_tag_table, "REPO", pathlib.Path(folder)), \
                    unittest.mock.patch("shutil.which", return_value=str(on_path)), \
                    unittest.mock.patch.dict("os.environ", {}, clear=False):
                os.environ.pop("TS4TOOLS", None)
                self.assertEqual(catalog_tag_table.find_ts4tools(None), str(debug))
                os.utime(str(release), (3000, 3000))
                self.assertEqual(catalog_tag_table.find_ts4tools(None), str(release))
                # A build that changes only a library does not write the tool file again: the Release tool file is
                # older than the Debug one here, but the Release build is the newer build.
                os.utime(str(release), (1000, 1000))
                library = release.parent / "TS4Tools.Wrappers.dll"
                library.write_bytes(b"")
                os.utime(str(library), (4000, 4000))
                self.assertEqual(catalog_tag_table.find_ts4tools(None), str(release))
                library.unlink()
                release.unlink()
                debug.unlink()
                self.assertEqual(catalog_tag_table.find_ts4tools(None), str(on_path))

    def test_the_build_of_windows_is_found(self) -> None:
        import os
        with tempfile.TemporaryDirectory() as folder:
            exe = pathlib.Path(folder) / "src" / "TS4Tools.Cli" / "bin" / "Release" / "net10.0" / "ts4tools.exe"
            exe.parent.mkdir(parents=True)
            exe.write_bytes(b"")
            with unittest.mock.patch.object(catalog_tag_table, "REPO", pathlib.Path(folder)), \
                    unittest.mock.patch("shutil.which", return_value=None), \
                    unittest.mock.patch.dict("os.environ", {}, clear=False):
                os.environ.pop("TS4TOOLS", None)
                self.assertEqual(catalog_tag_table.find_ts4tools(None), str(exe))

    def test_without_a_source_it_fails_with_a_message(self) -> None:
        stderr, sys.stderr = sys.stderr, io.StringIO()
        try:
            with tempfile.TemporaryDirectory() as folder:
                with unittest.mock.patch.dict("os.environ", {}, clear=False):
                    import os
                    os.environ.pop("TS4TOOLS_GAME_DIR", None)
                    code = catalog_tag_table.main(["--output", str(pathlib.Path(folder) / "x.cs")])
            messages = sys.stderr.getvalue()
        finally:
            sys.stderr = stderr
        self.assertEqual(code, 1)
        self.assertIn("give --game-dir", messages)


if __name__ == "__main__":
    unittest.main()
