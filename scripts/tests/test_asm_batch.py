"""Tests for the command lines that scripts/asm_batch.py builds for `ts4tools asm`.

Run: python3 -m unittest discover -s scripts/tests

The tests put a recorder in the place of the tool, so they need no build of ts4tools and no lxml.
"""

from __future__ import annotations

import contextlib
import importlib.util
import io
import json
import os
import pathlib
import subprocess
import sys
import tempfile
import unittest
import unittest.mock

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent))

import asm_batch  # noqa: E402

MACHINE = b'<?xml version="1.0" encoding="utf-8"?>\n<ASM name="My_ASM">\n</ASM>\n'


class ToolEditTests(unittest.TestCase):
    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.work = pathlib.Path(folder.name)
        self.machine = self.work / "02D5DF13_00000000_0123456789ABCDEF.jazz"
        self.machine.write_bytes(MACHINE)
        self.calls: list[list[str]] = []
        self.envs: list[dict | None] = []
        self.stdout = "x.jazz: changed: something\n"
        self.returncode = 0
        original = asm_batch.run_tool
        asm_batch.run_tool = self.record
        self.addCleanup(setattr, asm_batch, "run_tool", original)

    def record(self, tool: list[str], *args: str, env: dict | None = None) -> subprocess.CompletedProcess:
        self.calls.append(list(args))
        self.envs.append(env)
        return subprocess.CompletedProcess(args, self.returncode, stdout=self.stdout, stderr="tool error")

    def apply(self, edit: dict) -> list[str]:
        asm_batch.apply_edit(0, edit, [self.machine], self.work, ["ts4tools"], [])
        self.assertEqual(len(self.calls), 1)
        return self.calls[0]

    def tail(self, *names: str) -> list[str]:
        """The end of each command line but a rename: no tuning check, the state machine, the end of the options,
        the folder and the names."""
        return ["--no-tuning", "--asm", self.machine.name, "--", str(self.work), *names]

    def test_an_older_tool_that_refuses_no_tuning_gets_a_hint(self) -> None:
        self.returncode = 2
        original = self.record

        def old_tool(tool: list[str], *args: str, env: dict | None = None) -> subprocess.CompletedProcess:
            result = original(tool, *args, env=env)
            result.stderr = "error: option --no-tuning is not used by 'asm remove-state'"
            return result

        asm_batch.run_tool = old_tool
        with self.assertRaisesRegex(asm_batch.BatchError, "ts4tools is older than this script"):
            asm_batch.apply_edit(0, {"op": "remove-state", "state": "Wave"}, [self.machine], self.work, ["ts4tools"], [])

    def test_apply_edit_gives_its_env_to_the_tool(self) -> None:
        env = {"TS4TOOLS_CACHE_DIR": "/somewhere/cache"}
        asm_batch.apply_edit(0, {"op": "remove-state", "state": "Wave"}, [self.machine], self.work, ["ts4tools"], [], env)
        self.assertEqual(self.envs, [env])

    def test_the_tuning_is_judged_by_the_batch_and_not_by_each_edit(self) -> None:
        # Each edit but a rename gets --no-tuning: the check at the end of the batch judges the tuning errors, and
        # --force applies there. A rename needs the tuning files, to change them.
        self.assertIn("--no-tuning", self.apply({"op": "remove-state", "state": "Wave"}))
        for op, old, new in (("rename-state", "Wave", "Greet"), ("rename-actor", "x", "y")):
            self.calls.clear()
            args = self.apply({"op": op, "old": old, "new": new})
            self.assertEqual(args, ["asm", op, "--asm", self.machine.name, "--", str(self.work), old, new])

    def test_names_come_after_the_end_of_the_options(self) -> None:
        args = self.apply({"op": "set-choice-clip", "state": "Wave", "choice": "-sit-FullBody", "clip": "a_sit_x",
                           "selector": "x:posture", "old-clip": "a_stand_x"})
        self.assertEqual(args, ["asm", "set-choice-clip", "--clip", "a_sit_x", "--selector", "x:posture",
                                "--old-clip", "a_stand_x", *self.tail("Wave", "-sit-FullBody")])

    def test_set_controller_clip(self) -> None:
        args = self.apply({"op": "set-controller-clip", "state": "Bow", "controller": "5", "clip": "new_x"})
        self.assertEqual(args, ["asm", "set-controller-clip", "--clip", "new_x", *self.tail("Bow", "5")])
        with self.assertRaisesRegex(asm_batch.BatchError, 'needs "state", "controller", "clip"'):
            self.apply({"op": "set-controller-clip", "state": "Bow", "controller": "#1"})

    def test_remove_state(self) -> None:
        self.assertEqual(self.apply({"op": "remove-state", "state": "Wave"}), ["asm", "remove-state", *self.tail("Wave")])
        with self.assertRaisesRegex(asm_batch.BatchError, 'needs "state"'):
            self.apply({"op": "remove-state"})

    def test_actor_and_parameter_edits(self) -> None:
        self.assertEqual(self.apply({"op": "add-actor", "name": "y", "type": "Sim"}), ["asm", "add-actor", *self.tail("y", "Sim")])
        self.calls.clear()
        self.assertEqual(self.apply({"op": "remove-actor", "name": "y"}), ["asm", "remove-actor", *self.tail("y")])
        self.calls.clear()
        self.assertEqual(self.apply({"op": "remove-parameter", "name": "y:mood"}), ["asm", "remove-parameter", *self.tail("y:mood")])
        self.calls.clear()
        args = self.apply({"op": "add-parameter", "name": "y:mood", "type": "enum", "labels": ["happy", "sad"], "default": "sad"})
        self.assertEqual(args, ["asm", "add-parameter", "--values", "happy,sad", "--default", "sad", *self.tail("y:mood", "enum")])
        self.calls.clear()
        self.assertEqual(self.apply({"op": "add-parameter", "name": "y:t", "type": "string"}), ["asm", "add-parameter", *self.tail("y:t", "string")])
        # "values" is another name for "labels"; both at once is refused.
        self.calls.clear()
        args = self.apply({"op": "add-parameter", "name": "y:mood", "type": "enum", "values": ["happy", "sad"]})
        self.assertEqual(args, ["asm", "add-parameter", "--values", "happy,sad", *self.tail("y:mood", "enum")])
        with self.assertRaisesRegex(asm_batch.BatchError, "not both"):
            self.apply({"op": "add-parameter", "name": "y:m", "type": "enum", "labels": ["a"], "values": ["b"]})
        with self.assertRaisesRegex(asm_batch.BatchError, 'in "values" has a comma'):
            self.apply({"op": "add-parameter", "name": "y:m", "type": "enum", "values": ["a,b"]})

    def test_add_parameter_refuses_a_label_with_a_comma_and_a_missing_type(self) -> None:
        with self.assertRaisesRegex(asm_batch.BatchError, "has a comma"):
            self.apply({"op": "add-parameter", "name": "y:m", "type": "enum", "labels": ["a,b"]})
        with self.assertRaisesRegex(asm_batch.BatchError, 'needs "name", "type"'):
            self.apply({"op": "add-parameter", "name": "y:m"})
        with self.assertRaisesRegex(asm_batch.BatchError, '"default" is a text'):
            self.apply({"op": "add-parameter", "name": "y:m", "type": "bool", "default": True})
        self.assertEqual(self.calls, [])

    def test_add_choice_takes_its_options_and_a_weight_as_a_number(self) -> None:
        args = self.apply({"op": "add-choice", "state": "Wave", "value": 5, "selector": "random", "like": "#1",
                           "clip": "new_x"})
        self.assertEqual(args, ["asm", "add-choice", "--selector", "random", "--like", "#1", "--clip", "new_x",
                                *self.tail("Wave", "5")])

    def test_remove_choice_and_unshare_choice(self) -> None:
        self.assertEqual(self.apply({"op": "remove-choice", "state": "Wave", "choice": "teen"}),
                         ["asm", "remove-choice", *self.tail("Wave", "teen")])
        self.calls.clear()
        self.assertEqual(self.apply({"op": "unshare-choice", "state": "Wave", "choice": "teen", "selector": "x:age"}),
                         ["asm", "unshare-choice", "--selector", "x:age", *self.tail("Wave", "teen")])

    def test_add_selector_joins_the_values(self) -> None:
        args = self.apply({"op": "add-selector", "state": "Bow", "parameter": "x:age", "values": ["child", "adult"]})
        self.assertEqual(args, ["asm", "add-selector", "--values", "child,adult", *self.tail("Bow", "x:age")])

    def test_add_selector_refuses_a_value_with_a_comma(self) -> None:
        with self.assertRaisesRegex(asm_batch.BatchError, "has a comma"):
            self.apply({"op": "add-selector", "state": "Bow", "parameter": "x:age", "values": ["child,teen", "adult"]})
        self.assertEqual(self.calls, [])

    def test_an_option_that_is_not_a_text_is_refused(self) -> None:
        with self.assertRaisesRegex(asm_batch.BatchError, '"like" is a text'):
            self.apply({"op": "add-choice", "state": "Wave", "value": "teen", "like": 2})
        with self.assertRaisesRegex(asm_batch.BatchError, '"selector" is a text'):
            self.apply({"op": "remove-choice", "state": "Wave", "choice": "teen", "selector": ["x:age"]})
        self.assertEqual(self.calls, [])

    def test_a_missing_name_is_refused(self) -> None:
        with self.assertRaisesRegex(asm_batch.BatchError, 'needs "state", "choice", "clip"'):
            self.apply({"op": "set-choice-clip", "state": "Wave", "choice": "teen"})

    def test_the_older_edits_keep_their_options(self) -> None:
        args = self.apply({"op": "add-state", "name": "Bow", "actor": "x", "clip": "a_bow_x", "from": ["Wave"], "to": "exit"})
        self.assertEqual(args, ["asm", "add-state", "--actor", "x", "--clip", "a_bow_x", "--from", "Wave", "--to", "exit",
                                *self.tail("Bow")])
        self.calls.clear()
        args = self.apply({"op": "clone-state", "source": "Wave", "new": "WaveFast", "connections": False,
                           "swap-clips": {"a_x": "b_x"}})
        self.assertEqual(args, ["asm", "clone-state", "--no-connections", "--swap-clip", "a_x=b_x",
                                *self.tail("Wave", "WaveFast")])

    def test_a_tool_error_and_an_edit_without_a_change_stop_the_batch(self) -> None:
        self.stdout = "x.jazz: no change: something\n"
        with self.assertRaisesRegex(asm_batch.BatchError, "changed nothing"):
            self.apply({"op": "unshare-choice", "state": "Wave", "choice": "teen"})
        self.returncode = 1
        with self.assertRaisesRegex(asm_batch.BatchError, "tool error"):
            self.apply({"op": "unshare-choice", "state": "Wave", "choice": "teen"})


class CheckTests(unittest.TestCase):
    def test_a_tuning_error_counts_once_for_each_state_machine_file(self) -> None:
        # Two state machine files can have one instance. `asm check` then reports the tuning error of each file,
        # with the file in "stateMachine". The batch must see the error that an edit adds to the second file when
        # the first file had the same error before.
        def issue(machine: str | None) -> dict:
            found = {"source": "/work/EE17C6AD_00000000_0000000000000011.xml", "rule": "ASM071", "severity": "error",
                     "message": "state 'Wave' is not a state of state machine 'My_ASM'", "line": 5, "column": 3}
            if machine:
                found["stateMachine"] = machine
            return found

        report = {"summary": {"xml": 2, "binary": 0},
                  "issues": [issue("/work/02D5DF13_00000000_0123456789ABCDEF.jazz"),
                             issue("/work/02D5DF13_00000000_0123456789ABCDEF.1.jazz"),
                             {"source": "/work/02D5DF13_00000000_0123456789ABCDEF.jazz", "rule": "ASM010",
                              "severity": "error", "message": "connection ends at 'X', which is not a state",
                              "line": 4, "column": 3}]}
        original = asm_batch.run_tool
        asm_batch.run_tool = lambda tool, *args, env=None: subprocess.CompletedProcess(args, 1, stdout=json.dumps(report), stderr="")
        self.addCleanup(setattr, asm_batch, "run_tool", original)

        issues, summary = asm_batch.check(["ts4tools"], pathlib.Path("/work"), None)

        tuning = "EE17C6AD_00000000_0000000000000011.xml"
        message = "state 'Wave' is not a state of state machine 'My_ASM'"
        self.assertEqual(issues, {
            (tuning, "ASM071", message, "02D5DF13_00000000_0123456789ABCDEF.jazz"),
            (tuning, "ASM071", message, "02D5DF13_00000000_0123456789ABCDEF.1.jazz"),
            ("02D5DF13_00000000_0123456789ABCDEF.jazz", "ASM010", "connection ends at 'X', which is not a state", ""),
        })
        self.assertEqual(summary["xml"], 2)


class ToolEnvTests(unittest.TestCase):
    """The runs of one batch use a tuning cache folder inside the temporary folder of the batch."""

    PRINT_CACHE_DIR = "import os, sys; sys.stdout.write(os.environ.get('TS4TOOLS_CACHE_DIR', '<unset>'))"

    def test_tool_env_names_the_cache_folder_and_leaves_the_process_environment_alone(self) -> None:
        with unittest.mock.patch.dict(os.environ, clear=False):
            os.environ["TS4TOOLS_CACHE_DIR"] = "/user/cache"
            os.environ["TS4TOOLS_OTHER"] = "kept"
            with tempfile.TemporaryDirectory() as temp:
                env = asm_batch.tool_env(pathlib.Path(temp))
                self.assertEqual(env["TS4TOOLS_CACHE_DIR"], str((pathlib.Path(temp) / "cache").resolve()))
                self.assertEqual(env["TS4TOOLS_OTHER"], "kept", "the rest of the environment is copied")
            self.assertEqual(os.environ["TS4TOOLS_CACHE_DIR"], "/user/cache")
            self.assertIsNot(env, os.environ)

    def test_run_tool_gives_its_env_to_the_child_process_and_none_means_the_process_environment(self) -> None:
        with unittest.mock.patch.dict(os.environ, clear=False):
            os.environ.pop("TS4TOOLS_CACHE_DIR", None)
            with tempfile.TemporaryDirectory() as temp:
                env = asm_batch.tool_env(pathlib.Path(temp))
                inside = asm_batch.run_tool([sys.executable, "-c", self.PRINT_CACHE_DIR], env=env)
                self.assertEqual(inside.stdout, str((pathlib.Path(temp) / "cache").resolve()))
            plain = asm_batch.run_tool([sys.executable, "-c", self.PRINT_CACHE_DIR])
            self.assertEqual(plain.stdout, "<unset>")

    def test_check_gives_its_env_to_the_tool(self) -> None:
        seen: list[dict | None] = []

        def record(tool: list[str], *args: str, env: dict | None = None) -> subprocess.CompletedProcess:
            seen.append(env)
            return subprocess.CompletedProcess(args, 0, stdout=json.dumps({"summary": {}, "issues": []}), stderr="")

        original = asm_batch.run_tool
        asm_batch.run_tool = record
        self.addCleanup(setattr, asm_batch, "run_tool", original)
        env = {"TS4TOOLS_CACHE_DIR": "/somewhere/cache"}
        asm_batch.check(["ts4tools"], pathlib.Path("/work"), None, env)
        self.assertEqual(seen, [env])

    @unittest.skipUnless(importlib.util.find_spec("lxml"), "main needs lxml")
    def test_main_gives_the_same_env_to_both_checks_and_to_each_edit(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            resources = pathlib.Path(folder) / "resources"
            resources.mkdir()
            (resources / "02D5DF13_00000000_0123456789ABCDEF.jazz").write_bytes(MACHINE)
            edits = pathlib.Path(folder) / "edits.json"
            edits.write_text(json.dumps([{"op": "remove-state", "state": "A"}, {"op": "remove-state", "state": "B"}]),
                             encoding="utf-8")
            seen: list[tuple[str, dict | None]] = []

            def record(tool: list[str], *args: str, env: dict | None = None) -> subprocess.CompletedProcess:
                seen.append((args[1], env))
                if args[1] == "check":
                    out = json.dumps({"summary": {"xml": 1, "binary": 0}, "issues": []})
                else:
                    out = "x.jazz: changed: something\n"
                return subprocess.CompletedProcess(args, 0, stdout=out, stderr="")

            original = asm_batch.run_tool
            asm_batch.run_tool = record
            self.addCleanup(setattr, asm_batch, "run_tool", original)
            with contextlib.redirect_stdout(io.StringIO()):
                code = asm_batch.main([folder, str(edits), "--dry-run", "--ts4tools", sys.executable])

        self.assertEqual(code, 0)
        self.assertEqual([name for name, _ in seen], ["check", "remove-state", "remove-state", "check"])
        first = seen[0][1]
        self.assertIsNotNone(first)
        for _, env in seen:
            self.assertIs(env, first, "one environment for the whole batch")
        cache = pathlib.Path(first["TS4TOOLS_CACHE_DIR"])
        self.assertEqual(cache.name, "cache")
        self.assertFalse(cache.is_relative_to(pathlib.Path(folder)), "the cache is not in the checked folder")


class StageTests(unittest.TestCase):
    # The script needs Python 3.9 or later (bytes.removeprefix), as docs/agent-guide.md says.
    @unittest.skipIf(sys.version_info < (3, 9), "asm_batch.py needs Python 3.9 or later")
    def test_stage_keeps_the_write_time_of_each_staged_file(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root = pathlib.Path(folder)
            resources, work = root / "resources", root / "work"
            resources.mkdir()
            work.mkdir()
            machine = resources / "02D5DF13_00000000_0123456789ABCDEF.jazz"
            machine.write_bytes(MACHINE)
            tuning = resources / "03B33DDF_00000000_0000000000000001.xml"
            tuning.write_bytes(b'<?xml version="1.0"?>\n<I><T n="asm_key">02D5DF13:00000000:0123456789ABCDEF</T></I>\n')
            other = resources / "220557DA_00000000_0000000000000002.xml"
            other.write_bytes(b'<?xml version="1.0"?>\n<I><T n="x">1</T></I>\n')
            old = 1_600_000_000  # September 2020: far older than the time of the copy
            for path, seconds in ((machine, old), (tuning, old + 5)):
                os.utime(path, (seconds, seconds))
            expected = {path.name: path.stat().st_mtime_ns for path in (machine, tuning)}

            machines, names = asm_batch.stage(resources, work)

            self.assertEqual([m.name for m in machines], [machine.name])
            self.assertEqual(sorted(names), sorted(expected))
            self.assertFalse((work / other.name).exists(), "a file that is not tuning is not staged")
            for name, mtime_ns in expected.items():
                self.assertEqual((work / name).stat().st_mtime_ns, mtime_ns, name)
                self.assertEqual((work / name).read_bytes(), (resources / name).read_bytes())


if __name__ == "__main__":
    unittest.main()
